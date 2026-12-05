namespace IvySay;

// Intentionally narrow grammar, not an AI safety classifier. Unrecognized speech is never executed.
internal static class VoiceCommand
{
    internal enum Kind { OpenYouTube, OpenNotepad, OpenCalculator, OpenSettings, Shell }
    internal sealed record Action(Kind Type, string Description, string? ShellText = null);
    internal static Action? Parse(string? transcript)
    {
        if (string.IsNullOrWhiteSpace(transcript) || transcript.Length > 1000 || transcript.Any(char.IsControl)) return null;
        var text = transcript.Trim();
        var simple = text.TrimEnd('.', '!', '?').Trim();
        if (simple.Equals("open youtube", StringComparison.OrdinalIgnoreCase) || simple.Equals("open you tube", StringComparison.OrdinalIgnoreCase)) return new(Kind.OpenYouTube, "Open YouTube in your default browser");
        if (simple.Equals("open notepad", StringComparison.OrdinalIgnoreCase)) return new(Kind.OpenNotepad, "Open Windows Notepad");
        if (simple.Equals("open calculator", StringComparison.OrdinalIgnoreCase)) return new(Kind.OpenCalculator, "Open Windows Calculator");
        if (simple.Equals("open ivy settings", StringComparison.OrdinalIgnoreCase)) return new(Kind.OpenSettings, "Open Ivy Say settings");
        const string prefix = "run command ";
        if (!text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
        string command = text[prefix.Length..].Trim();
        // Directional/format controls can disguise the command shown to the user.
        if (command.Length == 0 || command.Length > 160 || command.Any(c => char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format)) return null;
        return new(Kind.Shell, "Run in Windows Command Prompt", command);
    }
    internal static bool RequiresConfirmation(Action action, bool autoOpenSafe) => action.Type == Kind.Shell || !autoOpenSafe;
}
