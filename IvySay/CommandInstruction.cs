using System.Text.RegularExpressions;

namespace IvySay;

// Parse only the special Enter gesture locally. Everything else remains the user's instruction;
// an incidental mention of Enter must never submit a form or send a message.
internal static class CommandInstruction
{
    internal sealed record Parsed(string Instruction, bool PressEnter);
    private static readonly Regex EnterOnly = new(@"^\s*(?:press|hit)\s+(?:the\s+)?(?:enter|return)(?:\s+key)?[.!?]*\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
    private static readonly Regex EnterSuffix = new(@"(?:[,;]\s*|\s+and\s+then\s+)(?:press|hit)\s+(?:the\s+)?(?:enter|return)(?:\s+key)?[.!?]*\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    internal static Parsed Parse(string? text)
    {
        string input = (text ?? "").Trim();
        if (EnterOnly.IsMatch(input)) return new("", true);
        var suffix = EnterSuffix.Match(input);
        return suffix.Success ? new(input[..suffix.Index].Trim(), true) : new(input, false);
    }
}
