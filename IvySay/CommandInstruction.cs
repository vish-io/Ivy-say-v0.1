using System.Text.RegularExpressions;

namespace IvySay;

// Parse only the special Enter gesture locally. Everything else remains the user's instruction;
// an incidental mention of Enter must never submit a form or send a message.
internal static class CommandInstruction
{
    internal sealed record Parsed(string Instruction, bool PressEnter);
    private static readonly Regex EnterOnly = new(@"^\s*(?:press|hit)\s+(?:the\s+)?(?:enter|return)(?:\s+key)?[.!?]*\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
    private static readonly Regex EnterSuffix = new(@"(?:[,;]\s*|\s+and\s+then\s+)(?:press|hit)\s+(?:the\s+)?(?:enter|return)(?:\s+key)?[.!?]*\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    private static readonly Regex SearchRequest = new(@"\b(?:search (?:the )?(?:web|internet)|look (?:it |this )?up|browse (?:the )?(?:web|internet)|latest|current|today|this weekend|this week|this year)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
    private static readonly Regex Question = new(@"^\s*(?:who|what|when|where|which|why|how|is|are|did|does|can|has|have)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
    internal static bool NeedsWebSearch(string instruction, bool hasSelection) => SearchRequest.IsMatch(instruction) || (!hasSelection && Question.IsMatch(instruction));

    internal static Parsed Parse(string? text)
    {
        string input = (text ?? "").Trim();
        if (EnterOnly.IsMatch(input)) return new("", true);
        var suffix = EnterSuffix.Match(input);
        return suffix.Success ? new(input[..suffix.Index].Trim(), true) : new(input, false);
    }
}
