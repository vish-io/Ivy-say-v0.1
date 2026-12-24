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
    // Only an explicit search request should require a tool call. The implicit answer-question
    // route may use a search, but a local-clock question can be answered without a tool call.
    private static readonly Regex ExplicitSearch = new(@"\b(?:search (?:the )?(?:web|internet)|look (?:it |this )?up|browse (?:the )?(?:web|internet))\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
    internal static bool RequiresWebSearch(string instruction) => !NoSearch.IsMatch(instruction) && ExplicitSearch.IsMatch(instruction);
    private static readonly Regex Question = new(@"^\s*(?:who|what|when|where|which|why|how|is|are|did|does|can|has|have)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
    // Answering a selected question may require current information. Unlike a rewrite, this
    // is a request for an answer; enable Groq's browser search so it can consult the web. The
    // selection and instruction can be sent to search providers; document this privacy boundary.
    private static readonly Regex AnswerSelectedQuestion = new(@"\b(?:answer|solve|respond\s+to)\s+(?:this|that|the|my|following|selected)\s+(?:question|query|problem)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
    private static readonly Regex NoSearch = new(@"\b(?:(?:do not|don't|dont|never)\s+(?:search|browse|look\s+(?:it\s+|this\s+)?up)|without\s+(?:(?:using|searching|browsing)\s+)?(?:the\s+)?(?:web|internet|search))\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
    internal static bool NeedsWebSearch(string instruction, bool hasSelection) =>
        !NoSearch.IsMatch(instruction) && (SearchRequest.IsMatch(instruction) ||
            (hasSelection && AnswerSelectedQuestion.IsMatch(instruction)) || (!hasSelection && Question.IsMatch(instruction)));

    internal static Parsed Parse(string? text)
    {
        string input = (text ?? "").Trim();
        if (EnterOnly.IsMatch(input)) return new("", true);
        var suffix = EnterSuffix.Match(input);
        return suffix.Success ? new(input[..suffix.Index].Trim(), true) : new(input, false);
    }
}
