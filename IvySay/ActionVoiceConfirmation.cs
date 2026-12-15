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
    internal enum StepControl { Unknown, Continue, Pause, Stop }
    internal static StepControl ParseStepControl(string? transcript)
    {
        var value = Regex.Replace((transcript ?? "").Trim().ToLowerInvariant(), @"\s+", " ").TrimEnd('.', '!', '?', ',');
        return value switch { "continue" or "resume" => StepControl.Continue, "pause" => StepControl.Pause, "stop" or "cancel" => StepControl.Stop, _ => StepControl.Unknown };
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
