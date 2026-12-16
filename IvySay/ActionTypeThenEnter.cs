using System.Text.RegularExpressions;

namespace IvySay;

// Only this explicit two-step grammar is decomposed. A quoted/negated or otherwise
// compound request is left untouched; it must never cause a partial action.
internal static class ActionTypeThenEnter
{
    private static readonly Regex Pattern = new(@"^(?<typing>type\s+.+?)\s+(?:and\s+)?then\s+(?:press|hit)\s+(?:the\s+)?(?:enter|return)(?:\s+key)?[.!?]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline, TimeSpan.FromMilliseconds(100));
    internal static string? TypingPart(string request)
    {
        if (request.IndexOfAny(new[] { '"', '\'', '“', '”', '‘', '’' }) >= 0 ||
            Regex.IsMatch(request, @"\b(?:not|never|don't|dont|without|avoid)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return null;
        var match = Pattern.Match(request.Trim());
        if (!match.Success) return null;
        string typing = match.Groups["typing"].Value.Trim();
        return ActionPlanner.HasCompoundRequest(typing) || SpokenTextCandidates.HasSubmitRequest(typing) ? null : typing;
    }
}
