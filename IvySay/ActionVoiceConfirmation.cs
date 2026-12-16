using System.Text.RegularExpressions;

namespace IvySay;

// Spoken approvals are deliberately exact; no substring or model-inferred consent.
internal static class ActionVoiceConfirmation
{
    internal static bool Approves(string? transcript)
    {
        var value = Regex.Replace((transcript ?? "").Trim().ToLowerInvariant(), @"\s+", " ").TrimEnd('.', '!', '?', ',');
        return value is "yes" or "yes do it" or "yes, do it" or "confirm";
    }
    // Do not speak an exact approval word from a label or dictated payload in the
    // question. Spell it out while keeping the exact text visible in Garden.
    internal static string SafePromptLabel(string label) => Regex.Replace(label, @"\b(?:yes|confirm)\b", match =>
        string.Join(", ", match.Value.ToLowerInvariant().Select(c => "letter " + c)),
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    internal enum StepControl { Unknown, Continue, Pause, Stop }
    internal static StepControl ParseStepControl(string? transcript)
    {
        var value = Regex.Replace((transcript ?? "").Trim().ToLowerInvariant(), @"\s+", " ").TrimEnd('.', '!', '?', ',');
        return value switch { "continue" or "resume" => StepControl.Continue, "pause" => StepControl.Pause, "stop" or "cancel" => StepControl.Stop, _ => StepControl.Unknown };
    }
    // Electrical activity only, not proof of speech or the speaker's identity. Work in 20 ms
    // PCM frames and wait for a full second of quiet after a usable reply, never a fixed window.
    internal sealed class ReplyActivity
    {
        internal const int FrameBytes = 640;
        internal const int QuietFrames = 50;
        private int offset;
        private int activeFrames;
        private int quietFrames;
        internal bool HasSignal => activeFrames >= 6;
        internal bool Finished => HasSignal && quietFrames >= QuietFrames;
        internal ReplyActivity(int initialOffset) { offset = Math.Max(0, initialOffset & ~1); }
        internal void Update(byte[] pcm)
        {
            while (offset + FrameBytes <= pcm.Length)
            {
                bool active = AudioSignal.Measure(pcm.AsSpan(offset, FrameBytes)).Rms >= 180;
                offset += FrameBytes;
                if (active) { activeFrames++; quietFrames = 0; }
                else if (activeFrames > 0) quietFrames++;
            }
        }
    }
    // An electrical-signal floor only. This is not speaker identification or voice activity detection.
    internal static bool HasUsableSignal(byte[] wav)
    {
        if (wav.Length < 44 + 3200) return false;
        int above = 0;
        for (int offset = 44; offset + 640 <= wav.Length; offset += 640)
            if (AudioSignal.Measure(wav.AsSpan(offset, 640)).Rms >= 180) above++;
        return above >= 6;
    }
}
