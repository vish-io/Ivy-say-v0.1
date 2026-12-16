namespace IvySay;

// Start-menu inventory names are local Windows data. Never invent or accept an
// executable path from the model, and never choose between ambiguous matches.
internal static class InstalledAppSelection
{
    internal sealed record Candidate(string Name, string Identity);
    internal static Candidate? SelectFromRequest(string request, IReadOnlyList<Candidate> candidates)
    {
        if (string.IsNullOrWhiteSpace(request) || request.Length > 200 || request.Any(char.IsControl)) return null;
        var words = System.Text.RegularExpressions.Regex.Matches(request, @"[\p{L}\p{N}]+").Select(m => m.Value).ToArray();
        if (words.Length is < 1 or > 40) return null;
        var matches = new HashSet<Candidate>();
        for (int start = 0; start < words.Length; start++)
            for (int length = 1; length <= 8 && start + length <= words.Length; length++)
            {
                var span = string.Join(" ", words.Skip(start).Take(length));
                if (span.Length < 2) continue;
                foreach (var candidate in candidates)
                    if (candidate.Name.Length is > 0 and <= 200 && candidate.Identity.Length is > 0 and <= 2048 && !candidate.Name.Any(char.IsControl) && !candidate.Identity.Any(char.IsControl) && TaskbarNameMatcher.Matches(span, candidate.Name)) matches.Add(candidate);
            }
        return matches.Count == 1 ? matches.First() : null;
    }
    internal static Candidate? Select(string requested, IReadOnlyList<Candidate> candidates)
    {
        if (string.IsNullOrWhiteSpace(requested) || requested.Length > 80) return null;
        var matching = candidates.Where(c => c.Name.Length is > 0 and <= 200 && c.Identity.Length is > 0 and <= 2048 && !c.Name.Any(char.IsControl) && !c.Identity.Any(char.IsControl) && TaskbarNameMatcher.Matches(requested, c.Name)).Distinct().ToArray();
        var exact = matching.Where(c => string.Equals(c.Name.Trim(), requested.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
        return exact.Length == 1 ? exact[0] : exact.Length > 1 ? null : matching.Length == 1 ? matching[0] : null;
    }
}
