using System.Text.RegularExpressions;
namespace IvySay;

internal static class ActionVoiceControl
{
    internal enum Command { None, Cancel, Finish, DisableWake }
    internal static Command Parse(string? value)
    {
        string phrase = Regex.Replace((value ?? "").Trim().ToLowerInvariant(), @"\s+", " ").TrimEnd('.', '!', '?', ',');
        return phrase switch { "ivy stop" or "stop ivy" or "ivy cancel" or "cancel ivy" => Command.Cancel, "ivy done" or "ivy finish" => Command.Finish, "ivy go quiet" => Command.DisableWake, _ => Command.None };
    }
    internal static string? RemoveFinish(string transcript)
    {
        // Finishing is allowed only when the transcript confirms the exact suffix. If the
        // recognizers disagree, cancel rather than execute a partial or altered request.
        var match = Regex.Match(transcript.Trim(), @"^(.*?)\s+ivy\s+(?:done|finish)[.!?,]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (!match.Success || string.IsNullOrWhiteSpace(match.Groups[1].Value)) return null;
        return match.Groups[1].Value.Trim().TrimEnd(',', '.', '!', '?');
    }
    internal const double MaximumActionSeconds = 20;
    internal const double NoSpeechSeconds = 10;
    internal const int WakeCooldownSeconds = 60;
}
