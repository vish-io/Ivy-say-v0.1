using System.Text.RegularExpressions;

namespace IvySay;
// Holds the original audio in the recorder, and only ever emits text after all chunks complete.
internal sealed class ChunkedTranscription
{
    const int BytesPerSecond = 32000, Overlap = 8000;
    private readonly Func<byte[], bool, string, CancellationToken, Task<string>> send;
    private readonly int threshold, kbps;
    private readonly string hints;
    private readonly CancellationToken token;
    private readonly List<Task<string>> parts = new();
    private readonly List<(int Start, int End)> ranges = new();
    private volatile bool longMode;
    public bool NeedsReview { get; private set; }
    public int WindowStart => Math.Max(0, end - (longMode ? 2 * BytesPerSecond : Overlap));
    public void EnableLongMode() => longMode = true;
    private int end;
    private bool finished;
    public bool UsedFullRecordingFallback { get; private set; }
    public int ChunkCount => parts.Count;
    public ChunkedTranscription(int thresholdSeconds, int compressionKbps, string hints,
        Func<byte[], bool, string, CancellationToken, Task<string>> send, CancellationToken token)
    {
        threshold = Math.Clamp(thresholdSeconds, 14, 120) * BytesPerSecond;
        kbps = compressionKbps; this.hints = hints; this.send = send; this.token = token;
    }
    public void Update(byte[] pcm)
    {
        if (finished || pcm.Length < threshold) return;
        // Only start at a detected 350 ms quiet interval, never force a cut in speech.
        while (true)
        {
            int cut = FindPause(pcm, end + 7 * BytesPerSecond);
            // Do not manufacture a tiny final file from the last pause. Short, quiet
            // fragments are particularly prone to spurious Whisper output.
            if (cut <= end || pcm.Length - cut < 2 * BytesPerSecond) break;
            int start = end == 0 ? 0 : Math.Max(0, end - Overlap);
            Queue(pcm[start..cut], start, cut);
            end = cut;
        }
    }
    // Receives only the unprocessed tail. Long continuous speech is forced into bounded
    // segments; a quiet boundary is preferred but never required to keep a session moving.
    public void UpdateWindow(byte[] pcm, int origin)
    {
        if (finished || !longMode || pcm.Length == 0) return;
        while (true)
        {
            int localEnd = end - origin;
            int cut = FindPause(pcm, Math.Max(0, localEnd + 12 * BytesPerSecond));
            int max = Math.Max(0, localEnd + 25 * BytesPerSecond);
            if (cut < 0 || cut > max) cut = pcm.Length >= max + 2 * BytesPerSecond ? max : -1;
            if (cut <= localEnd || pcm.Length - cut < 2 * BytesPerSecond) break;
            int start = Math.Max(0, localEnd - 2 * BytesPerSecond);
            Queue(pcm[start..cut], origin + start, origin + cut);
            end = origin + cut;
        }
    }
    private void Queue(byte[] pcm, int start, int stop)
    {
        ranges.Add((start, stop));
        Task<string>? previous = parts.Count == 0 ? null : parts[^1];
        parts.Add(Task.Run(async () =>
        {
            if (previous != null)
            {
                try { await previous.ConfigureAwait(false); }
                catch when (longMode && !token.IsCancellationRequested) { /* Continue with later audio; failed chunks are retried at finish. */ }
            }
            // Previous output can bias a quiet tail into repeating invented words.
            // Use only the user's explicit vocabulary/spelling hints.
            string prompt = hints;
            token.ThrowIfCancellationRequested();
            if (longMode && AudioSignal.Measure(pcm).IsAlmostSilent) return "";
            AudioSignal.RequireSignal(pcm);
            byte[] payload;
            bool compressed = kbps != 0;
            try { payload = AudioPayload.Encode(pcm, kbps); }
            catch when (!token.IsCancellationRequested) { compressed = false; payload = WavEncoder.Encode16KhzMono(pcm); }
            string result = await send(payload, compressed, prompt, token).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(result)) throw new InvalidOperationException("A transcription chunk was empty.");
            return result.Trim();
        }, token));
    }
    public async Task<string> FinishAsync(byte[] wav)
    {
        finished = true;
        if (wav.Length < 44) throw new ArgumentException("Invalid WAV.");
        byte[] pcm = wav[44..];
        if (!longMode && parts.Count == 0) return await FullAsync(pcm, pcm.Length >= 8 * BytesPerSecond ? kbps : 0);
        if (longMode) return await FinishLongAsync(pcm).ConfigureAwait(false);
        if (end < pcm.Length) Queue(pcm[Math.Max(0, end - Overlap)..], Math.Max(0, end - Overlap), pcm.Length);
        try
        {
            string[] results = await Task.WhenAll(parts).ConfigureAwait(false);
            string joined = results[0];
            foreach (string part in results.Skip(1))
            {
                if (!TryJoin(joined, part, out joined)) throw new InvalidOperationException("Ambiguous chunk boundary.");
            }
            return joined;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch
        {
            token.ThrowIfCancellationRequested();
            UsedFullRecordingFallback = true;
            // The fallback is deliberately lossless and is the same selected Whisper model.
            return await FullAsync(pcm, 0).ConfigureAwait(false);
        }
    }
    private async Task<string> FinishLongAsync(byte[] pcm)
    {
        if (end < pcm.Length)
        {
            int start = Math.Max(0, end - 2 * BytesPerSecond);
            if (!AudioSignal.Measure(pcm.AsSpan(start)).IsAlmostSilent)
                Queue(pcm[start..], start, pcm.Length);
        }
        if (parts.Count == 0) throw new InvalidOperationException("No speech was captured.");
        var results = new List<string>();
        for (int i = 0; i < parts.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                string result = await parts[i].ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(result)) results.Add(result);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch
            {
                // A failed request must not poison later segments. Retry just this bounded
                // segment rather than uploading an entire half-hour recording again.
                var (start, stop) = ranges[i];
                if (AudioSignal.Measure(pcm.AsSpan(start, stop - start)).IsAlmostSilent) continue;
                try { results.Add(await FullAsync(pcm[start..stop], kbps).ConfigureAwait(false)); }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                catch { NeedsReview = true; results.Add($"[Audio segment {i + 1} could not be transcribed]"); }
            }
        }
        if (results.Count == 0) throw new InvalidOperationException("No speech was captured.");
        string joined = results[0];
        foreach (var part in results.Skip(1))
        {
            if (TryJoin(joined, part, out var merged)) joined = merged;
            else { NeedsReview = true; joined = joined.TrimEnd() + "\n\n[Review this join]\n" + part.TrimStart(); }
        }
        return joined;
    }
    private async Task<string> FullAsync(byte[] pcm, int bitrate)
    {
        token.ThrowIfCancellationRequested();
        AudioSignal.RequireSignal(pcm);
        byte[] payload;
        bool compressed = bitrate != 0;
        try { payload = await Task.Run(() => AudioPayload.Encode(pcm, bitrate), token).ConfigureAwait(false); }
        catch when (!token.IsCancellationRequested) { compressed = false; payload = WavEncoder.Encode16KhzMono(pcm); }
        return await send(payload, compressed, hints, token).ConfigureAwait(false);
    }
    internal static int FindPause(byte[] pcm, int from)
    {
        // Fixed RMS gate: conservative, not a VAD and not a guarantee of a word boundary.
        const int frame = 320, frames = 35;
        int quiet = 0;
        for (int i = Math.Max(0, from / frame * frame); i + frame <= pcm.Length; i += frame)
        {
            long energy = 0;
            for (int j = i; j < i + frame; j += 2) { int s = (short)(pcm[j] | pcm[j + 1] << 8); energy += (long)s * s; }
            quiet = energy / (frame / 2) < 250L * 250 ? quiet + 1 : 0;
            if (quiet >= frames) return i + frame - frames * frame / 2;
        }
        return -1;
    }
    internal static bool TryJoin(string left, string right, out string joined)
    {
        var a = Regex.Matches(left, @"\S+").Cast<Match>().ToArray();
        var b = Regex.Matches(right, @"\S+").Cast<Match>().ToArray();
        static string Normal(string word) => word.Trim(' ', '.', ',', '!', '?', ':', ';', '"', '\'', '(', ')').ToLowerInvariant();
        int match = 0;
        for (int n = Math.Min(12, Math.Min(a.Length, b.Length)); n > 0; n--)
        {
            if (Enumerable.Range(0, n).All(i => Normal(a[a.Length - n + i].Value) == Normal(b[i].Value) && Normal(b[i].Value).Length > 0)) { match = n; break; }
        }
        // A single repeated word or a repeated identical phrase can be intentional; retry full audio.
        if (match == 0 || match == 1 || (match > 1 && Enumerable.Range(1, match - 1).All(i => Normal(b[i].Value) == Normal(b[0].Value)))) { joined = ""; return false; }
        string suffix = match == 0 ? right : right[(b[match - 1].Index + b[match - 1].Length)..].TrimStart();
        joined = suffix.Length == 0 ? left : left.TrimEnd() + " " + suffix;
        return true;
    }
}
