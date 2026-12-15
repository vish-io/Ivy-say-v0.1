using System.Text.RegularExpressions;

namespace IvySay;

// Only exact, local allowlisted intentions are actionable. No instruction text becomes a path,
// URI, shell command or model-generated action.
internal enum IvyActionKind { OpenSettings, OpenCalculator, DarkMode, OpenSettingsAndDark }
internal static class IvyActionPolicy
{
    internal static IvyActionKind? Parse(string? instruction)
    {
        string text = Regex.Replace((instruction ?? "").Trim().ToLowerInvariant(), @"\s+", " ").TrimEnd('.', '!', '?');
        return text switch {
            "open settings" or "open windows settings" or "launch settings" or "launch windows settings" => IvyActionKind.OpenSettings,
            "open calculator" or "open the calculator" or "launch calculator" or "launch the calculator" => IvyActionKind.OpenCalculator,
            "turn on dark mode" or "enable dark mode" => IvyActionKind.DarkMode,
            "open settings and turn on dark mode" or "open windows settings and turn on dark mode" or "open settings and enable dark mode" or "open windows settings and enable dark mode" => IvyActionKind.OpenSettingsAndDark,
            _ => null
        };
    }
    internal static string? ScreenQuestion(string? instruction)
    {
        string text = (instruction ?? "").Trim();
        const string prefix = "check if ";
        if (!text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
        string question = text[prefix.Length..].Trim();
        return question.Length is >= 1 and <= 200 && !question.Any(char.IsControl) ? question : null;
    }
    internal static string Label(IvyActionKind kind) => kind switch {
        IvyActionKind.OpenSettings => "Open Windows Settings",
        IvyActionKind.OpenCalculator => "Open Windows Calculator",
        IvyActionKind.DarkMode => "Set Windows and app colour preferences to dark",
        IvyActionKind.OpenSettingsAndDark => "Open Windows Settings and set Windows and app colour preferences to dark",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };
}
