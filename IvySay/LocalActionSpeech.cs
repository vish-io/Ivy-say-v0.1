using System.Speech.AudioFormat;
using System.Speech.Recognition;

namespace IvySay;

// In-process Windows SAPI dictation fed incrementally from Ivy's existing recorder.
// It does not open another microphone or fall back to a remote provider.
internal sealed class LocalActionSpeech : IDisposable
{
    private readonly StreamingPcmBuffer stream = new();
    private readonly SpeechRecognitionEngine engine;
    private readonly List<string> recognized = new();
    private readonly object sync = new();
    private readonly TaskCompletionSource<bool> completed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int end;
    private bool finished;
    internal LocalActionSpeech(int startOffset = 0)
    {
        end = startOffset & ~1;
        var recognizer = SpeechRecognitionEngine.InstalledRecognizers().FirstOrDefault(r => r.Culture.TwoLetterISOLanguageName == "en")
            ?? throw new InvalidOperationException("Install an English Windows speech recognizer for local Actions speech.");
        engine = new SpeechRecognitionEngine(recognizer);
        try
        {
            engine.LoadGrammar(new DictationGrammar());
            engine.SpeechRecognized += (_, e) => { if (e.Result.Confidence >= .45f && !string.IsNullOrWhiteSpace(e.Result.Text)) lock (sync) recognized.Add(e.Result.Text.Trim()); };
            engine.RecognizeCompleted += (_, e) => { if (e.Error != null) completed.TrySetException(e.Error); else if (e.Cancelled) completed.TrySetCanceled(); else completed.TrySetResult(true); };
            engine.SetInputToAudioStream(stream, new SpeechAudioFormatInfo(16000, AudioBitsPerSample.Sixteen, AudioChannel.Mono));
            engine.RecognizeAsync(RecognizeMode.Multiple);
        }
        catch { engine.Dispose(); stream.Dispose(); throw; }
    }
    internal void BeginAt(int startOffset) { if (finished || end != 0 || startOffset < 0) throw new InvalidOperationException("Recognition has already started."); end = startOffset & ~1; }
    internal void Feed(byte[] pcm)
    {
        if (finished) return;
        int available = pcm.Length & ~1;
        if (available < end) throw new InvalidOperationException("The audio buffer changed during local recognition.");
        if (available > end) { stream.Append(pcm[end..available]); end = available; }
    }
    internal async Task<string> FinishAsync(byte[] pcm, CancellationToken token)
    {
        Feed(pcm);
        finished = true;
        stream.Append(new byte[16000]); // Give the recognizer half a second to finalize the last phrase.
        stream.Complete();
        await completed.Task.WaitAsync(TimeSpan.FromSeconds(10), token).ConfigureAwait(false);
        lock (sync) return string.Join(" ", recognized).Trim();
    }
    public void Dispose()
    {
        stream.Complete();
        try { engine.RecognizeAsyncCancel(); } catch { }
        engine.Dispose(); stream.Dispose();
    }
}
