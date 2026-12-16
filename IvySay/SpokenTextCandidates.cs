using System.Text.RegularExpressions;

namespace IvySay;

// Word boundaries are offsets into the actual transcript, never generated text. Limits are
// explicit: don't silently truncate the request, whitespace or the selected text.
internal static class SpokenTextCandidates
{
    internal readonly record struct Boundary(int Start, int End, string Word);
    internal static bool HasSubmitRequest(string request) => Regex.IsMatch(request, @"\b(?:press|hit|send)\s+(?:(?:the|an?)\s+)?(?:enter|return)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    internal static Boundary[] Build(string request)
    {
        if (request.Length is < 1 or > 200 || request.Any(char.IsControl) || HasSubmitRequest(request)) return Array.Empty<Boundary>();
        var words = Regex.Matches(request, @"\S+", RegexOptions.CultureInvariant).Cast<Match>().ToArray();
        if (words.Length is < 1 or > 100) return Array.Empty<Boundary>();
        return words.Select(m => new Boundary(m.Index, m.Index + m.Length, m.Value)).ToArray();
    }
    internal static string? Extract(string request, Boundary[] words, int first, int last)
    {
        // Only accept the exact tokenization of this request, not caller-supplied offsets.
        if (!Build(request).SequenceEqual(words) || first < 0 || last < first || last >= words.Length) return null;
        string value = request[words[first].Start..words[last].End];
        // Approval speech must not echo words which can be misheard as consent.
        return string.IsNullOrWhiteSpace(value) || Regex.IsMatch(value, @"\b(yes|confirm)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) ? null : value;
    }
}
