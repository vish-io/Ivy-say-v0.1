using System.Text.RegularExpressions;
namespace IvySay;

internal enum UiActionKind { Press, Select, Check, Uncheck }
internal sealed record UiActionRequest(UiActionKind Kind, string Name);

// These are user requests, not UI instructions or model output. Never execute a supported
// prefix of a compound request. Only exact, uniquely matched accessible names are used.
internal static class IvyUiCommands
{
    internal static UiActionRequest? Parse(string? input)
    {
        string value = Regex.Replace((input ?? "").Trim(), @"\s+", " ");
        var match = Regex.Match(value, @"^(click|press|select|check|uncheck) (.{1,80})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (!match.Success) return null;
        string name = match.Groups[2].Value.Trim().TrimEnd('.', '!', '?').Trim();
        string verb = match.Groups[1].Value.ToLowerInvariant();
        if (verb is "click" or "press") name = Regex.Replace(name, @" button$", "", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).Trim();
        if (name.Length is < 1 or > 60 || name.Any(char.IsControl) || !name.Any(char.IsLetterOrDigit)) return null;
        // Avoid mixed instructions and phrases that a spoken prompt could echo as approval.
        if (Regex.IsMatch(name, @"\b(?:and then|then|yes|confirm)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return null;
        var kind = verb switch { "click" or "press" => UiActionKind.Press, "select" => UiActionKind.Select, "check" => UiActionKind.Check, _ => UiActionKind.Uncheck };
        return new(kind, name);
    }
}
