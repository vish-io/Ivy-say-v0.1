using System.Text.RegularExpressions;

namespace IvySay;

// Generate candidate key chords from spoken tokens, not from an app/task allowlist.
// Only local parser-supported Windows virtual keys can be proposed. Ambiguity remains a
// model decision and always requires confirmation; exceeding the bound refuses the set.
internal static class SpokenKeyboardCandidates
{
    internal sealed record Candidate(string Source, string Encoded, string Label);
    internal static bool ExplicitEnter(string request) =>
        request.IndexOfAny(new[] { '"', '\'', '“', '”', '‘', '’' }) < 0 &&
        !Regex.IsMatch(request, @"\b(?:not|never|dont|don't|without|avoid)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) &&
        Regex.IsMatch(request,
            @"\b(?:press|hit|send)\s+(?:(?:the|a)\s+)?(?:(?:ctrl|control|alt|shift|windows|win|option|meta)\s*(?:\+|plus\s+|and\s+|\s+))*(?:enter|return)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static bool IsExplicitChordPhrase(string request) => Regex.IsMatch(request,
        @"^\s*(?:hold|press|hit)\s+(?:the\s+)?(?:(?:(?:left|right)\s+)?(?:ctrl|control|shift|alt|option|windows|win|meta)\s*(?:(?:\+|plus|and)\s+|\s+))*?(?:(?:left|right)\s+)?(?:ctrl|control|shift|alt|option|windows|win|meta)\s+and\s+(?:press|hit)\s+(?:the\s+)?[a-z0-9_]+(?:\s+[a-z0-9_]+)?(?:\s+key)?[.!?]*\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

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
                bool bridge = names.Count > 0 && end + 1 < tokens.Length && (part.Equals("press", StringComparison.OrdinalIgnoreCase) || part.Equals("hit", StringComparison.OrdinalIgnoreCase) || part.Equals("the", StringComparison.OrdinalIgnoreCase));
                if (separator || bridge) continue;
                // Windows names such as "page down", "left control" and "F 12" are
                // spoken as two words but encode one key. Do not synthesize new keys.
                if (end + 1 < tokens.Length)
                {
                    string combined = part + tokens[end + 1].Value;
                    if (KeyboardChord.Parse(new[] { combined }) != null &&
                        (part.Equals("page", StringComparison.OrdinalIgnoreCase) || part.Equals("arrow", StringComparison.OrdinalIgnoreCase) ||
                         part.Equals("left", StringComparison.OrdinalIgnoreCase) || part.Equals("right", StringComparison.OrdinalIgnoreCase) ||
                         part.Equals("caps", StringComparison.OrdinalIgnoreCase) || part.Equals("num", StringComparison.OrdinalIgnoreCase) ||
                         part.Equals("scroll", StringComparison.OrdinalIgnoreCase) || part.Equals("print", StringComparison.OrdinalIgnoreCase) ||
                         part.Equals("numpad", StringComparison.OrdinalIgnoreCase) || part.Equals("f", StringComparison.OrdinalIgnoreCase)))
                    { part = combined; end++; }
                }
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
