using System.Text.RegularExpressions;

namespace IvySay;

// Only exact, local allowlisted intentions are actionable. No instruction text becomes a path,
// URI, shell command or model-generated action.
internal enum IvyActionKind { OpenSettings, OpenCalculator }
internal static class IvyActionPolicy
{
    internal static IvyActionKind? Parse(string? instruction)
    {
        string text = Regex.Replace((instruction ?? "").Trim().ToLowerInvariant(), @"\s+", " ").TrimEnd('.', '!', '?');
        return text switch {
            "open settings" or "open windows settings" or "launch settings" or "launch windows settings" => IvyActionKind.OpenSettings,
            "open calculator" or "open the calculator" or "launch calculator" or "launch the calculator" => IvyActionKind.OpenCalculator,
            _ => null
        };
    }
    internal static string Label(IvyActionKind kind) => kind switch {
        IvyActionKind.OpenSettings => "Open Windows Settings",
        IvyActionKind.OpenCalculator => "Open Windows Calculator",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };
}
