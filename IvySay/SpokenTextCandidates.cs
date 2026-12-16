using System.Text.RegularExpressions;

namespace IvySay;

// Build contiguous exact spans from the transcript; never invent or rewrite content.
// Bounded single-step support only. Long requests are refused rather than truncated.
internal static class SpokenTextCandidates
{
    internal static bool HasSubmitRequest(string request) => Regex.IsMatch(request, @"\b(?:press|hit|send)\s+(?:(?:the|an?)\s+)?(?:enter|return)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    internal static string[] Build(string request)
    {
        if (request.Length is < 1 or > 200 || request.Any(char.IsControl) || HasSubmitRequest(request)) return Array.Empty<string>();
        var words = Regex.Matches(request, @"\S+", RegexOptions.CultureInvariant).Cast<Match>().ToArray();
        if (words.Length is < 1 or > 10) return Array.Empty<string>();
        var spans = new List<string>();
        for (int i = 0; i < words.Length; i++)
            for (int j = i; j < words.Length && j < i + 4; j++)
            {
                int start = words[i].Index, end = words[j].Index + words[j].Length;
                string value = request[start..end];
                // Spoken approval prompts must not echo an affirmative confirmation.
                if (value.Length > 160 || Regex.IsMatch(value, @"\b(yes|confirm)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) continue;
                if (!spans.Contains(value, StringComparer.Ordinal)) spans.Add(value);
            }
        return spans.Count is > 0 and <= 40 ? spans.ToArray() : Array.Empty<string>();
    }
}
