using System.Text.RegularExpressions;

namespace IvySay;

// A spoken retraction is the edit Ivy Say gets wrong most often, and the only kind of failure
// where the wrong output is *the user's own words* — which is exactly why it passes every other
// check. Dictate "I chose the larger model for reasoning. No, delete all that. I chose the
// smaller model for reasoning." and a formatter that ignores the retraction returns the first
// sentence; nothing else in the pipeline can tell that from a successful edit.
//
// So the retraction is interpreted here, deterministically, and the formatter is told which
// span was revoked. What comes back must not still contain the revoked words.
internal static partial class RetractionGuard
{
    // Phrases that revoke what came immediately before. Deliberately narrow: "no" only counts
    // when it is used as a correction ("no, delete that"), not as an answer ("she said no"),
    // which is why most entries are explicit revocation verbs.
    [GeneratedRegex(@"\b(?:(?:no|nope)[\s,]+(?:wait[\s,]+)?(?:delete|remove|scratch|forget|discard|ignore|strike|cancel)\b[^.!?]*|(?:delete|remove|scratch|forget|discard|strike|cancel)[\s]+(?:all[\s]+)?(?:of[\s]+)?(?:that|this|it)\b[^.!?]*|(?:scratch|forget|ignore)[\s]+(?:that|this)\b[^.!?]*|never[\s]+mind\b[^.!?]*|i[\s]+mean(?:,)?\s+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 100)]
    private static partial Regex Marker();

    [GeneratedRegex(@"(?<=[.!?])\s+")]
    private static partial Regex SentenceBreak();

    [GeneratedRegex(@"[\p{L}\p{N}']+", RegexOptions.CultureInvariant, 100)]
    private static partial Regex Word();

    private static readonly HashSet<string> Ignored = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "an", "the", "is", "it", "to", "of", "and", "or", "in", "on", "for", "that", "this",
        "i", "we", "you", "he", "she", "they", "all", "so", "but", "as", "at", "by", "be", "was",
        "were", "are", "do", "did", "does", "no", "not", "then", "than", "with", "my", "our",
        "delete", "remove", "scratch", "forget", "ignore", "cancel", "mean", "wait", "sorry", "mind", "never"
    };

    internal sealed record Retraction(string Revoked, string Marker, bool Found);

    // The sentence or clause immediately before the first retraction marker.
    internal static Retraction Find(string? transcript)
    {
        if (string.IsNullOrWhiteSpace(transcript)) return new Retraction("", "", false);
        var match = Marker().Match(transcript);
        if (!match.Success) return new Retraction("", "", false);
        string before = transcript[..match.Index].TrimEnd(' ', ',', ';', ':', '-');
        // Prefer the last sentence; fall back to the last clause if there is only one sentence.
        var sentences = SentenceBreak().Split(before).Where(s => s.Trim().Length > 0).ToArray();
        string revoked = sentences.Length > 1 ? sentences[^1] : before;
        if (revoked.Trim().Length == 0) return new Retraction("", match.Value.Trim(), false);
        return new Retraction(revoked.Trim(), match.Value.Trim(), true);
    }

    // Words of the revoked text that carry meaning, so a token-level match is not defeated by
    // punctuation, capitalisation or a reworded "the".
    internal static IReadOnlyList<string> ContentWords(string text) =>
        Word().Matches(text).Select(m => m.Value).Where(w => w.Length > 1 && !Ignored.Contains(w)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    internal sealed record Check(bool StillPresent, int Kept, int Total, string Evidence)
    {
        internal bool NeedsReview => StillPresent;
        internal string Explanation =>
            $"You retracted \"{Evidence}\", and that wording still appears in the formatted text. It was not removed automatically.";
    }

    // reviewed: the text handed to the formatter (after cleanup).
    // output: what the formatter returned.
    internal static Check Compare(string? reviewed, string? output)
    {
        var retraction = Find(reviewed);
        if (!retraction.Found) return new Check(false, 0, 0, "");
        var words = ContentWords(retraction.Revoked);
        if (words.Count == 0) return new Check(false, 0, 0, "");
        string result = output ?? "";
        var present = words.Where(w => Word().IsMatch(result) && Regex.IsMatch(result, $@"\b{Regex.Escape(w)}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)).ToArray();
        // A majority of the revoked sentence surviving means the retraction was ignored. A single
        // shared word is not evidence: the corrected sentence often repeats the same nouns.
        bool still = present.Length * 2 > words.Count;
        return new Check(still, present.Length, words.Count, Shorten(retraction.Revoked));
    }

    private static string Shorten(string text) => text.Length <= 60 ? text : text[..57] + "…";
}
