using System.Text.RegularExpressions;

namespace IvySay;

// Generate candidate key chords from spoken tokens, not from an app/task allowlist.
// Only local parser-supported Windows virtual keys can be proposed. Ambiguity remains a
// model decision and always requires confirmation; exceeding the bound refuses the set.
internal static class SpokenKeyboardCandidates
{
    internal sealed record Candidate(string Source, string Encoded, string Label);
    internal static bool ExplicitEnter(string request) => Regex.IsMatch(request,
        @"\b(?:press|hit|send)\s+(?:(?:ctrl|control|alt|shift|windows|win)\s*(?:\+|plus\s+|and\s+|\s+))*(?:enter|return)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static Candidate[] Build(string request)
    {
        if (request.Length is < 1 or > 200 || request.Any(char.IsControl)) return Array.Empty<Candidate>();
        var tokens = Regex.Matches(request, @"[\p{L}\p{N}_]+|\+", RegexOptions.CultureInvariant).Cast<Match>().ToArray();
        if (tokens.Length is < 1 or > 32) return Array.Empty<Candidate>();
        var result = new List<Candidate>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int start = 0; start < tokens.Length; start++)
        {
            var names = new List<string>();
            for (int end = start; end < tokens.Length && end < start + 16; end++)
            {
                string part = tokens[end].Value;
                bool separator = names.Count > 0 && end + 1 < tokens.Length && (part.Equals("plus", StringComparison.OrdinalIgnoreCase) || part.Equals("and", StringComparison.OrdinalIgnoreCase) || part == "+");
                if (separator) continue;
                names.Add(part);
                var keys = KeyboardChord.Parse(names);
                if (keys == null) break;
                if (keys.Any(k => k.Vk == 0x0D) && !ExplicitEnter(request)) continue;
                string encoded = KeyboardChord.Encode(keys);
                if (!seen.Add(encoded)) continue;
                string source = request[tokens[start].Index..(tokens[end].Index + tokens[end].Length)];
                result.Add(new(source, encoded, KeyboardChord.Label(keys)));
                if (result.Count > 40) return Array.Empty<Candidate>();
            }
        }
        return result.ToArray();
    }
}
