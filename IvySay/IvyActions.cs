using System.Text.RegularExpressions;

namespace IvySay;

// Only exact, local allowlisted intentions are actionable. No instruction text becomes a path,
// URI, shell command or model-generated action.
internal enum IvyActionKind { OpenSettings, OpenCalculator, DarkMode, OpenSettingsAndDark, LightMode, OpenDisplaySettings, OpenSoundSettings, OpenNetworkSettings }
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
            "turn on light mode" or "enable light mode" => IvyActionKind.LightMode,
            "open display settings" => IvyActionKind.OpenDisplaySettings,
            "open sound settings" => IvyActionKind.OpenSoundSettings,
            "open network settings" => IvyActionKind.OpenNetworkSettings,
            _ => null
        };
    }
    // A plan is accepted only when every segment exactly matches the local policy. Never
    // execute a supported prefix of an unsupported or ambiguous request.
    internal static IReadOnlyList<IvyActionKind>? Plan(string? instruction)
    {
        var single = Parse(instruction);
        if (single.HasValue) return new[] { single.Value };
        var parts = Regex.Split((instruction ?? "").Trim(), @"\s+(?:and then|then)\s+", RegexOptions.IgnoreCase);
        if (parts.Length is < 2 or > 5) return null;
        var steps = new List<IvyActionKind>();
        foreach (var part in parts)
        {
            var step = Parse(part.Trim().TrimEnd(','));
            if (!step.HasValue) return null;
            steps.Add(step.Value);
        }
        return steps;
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
        IvyActionKind.LightMode => "Set Windows and app colour preferences to light",
        IvyActionKind.OpenDisplaySettings => "Open Windows display settings",
        IvyActionKind.OpenSoundSettings => "Open Windows sound settings",
        IvyActionKind.OpenNetworkSettings => "Open Windows network settings",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };
}
