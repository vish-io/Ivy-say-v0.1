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
    [GeneratedRegex(@"\b(?:(?:no|nope)[\s,]+(?:wait[\s,]+)?(?:delete|remove|scratch|forget|discard|ignore|strike|cancel)(?:[\s]+(?:all|of|that|this|it)){0,3}|(?:delete|remove|scratch|forget|discard|strike|cancel|ignore)[\s]+(?:all[\s]+)?(?:of[\s]+)?(?:that|this|it)|never[\s]+mind)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 100)]
    private static partial Regex Marker();

    // These often revise only a word, not an entire sentence; use them for routing/review,
    // never as authority to delete a guessed span.
    [GeneratedRegex(@"\b(?:i\s+mean|or\s+rather|no[\s,]+(?:wait|sorry|actually|i\s+mean)|(?:actually|sorry|wait)[,;:]\s+|change\s+that)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 100)]
    private static partial Regex CorrectionCue();

    internal static bool HasCorrectionCue(string? text) => !string.IsNullOrWhiteSpace(text) && (Marker().IsMatch(text) || CorrectionCue().IsMatch(text));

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
            $"You retracted \"{Evidence}\", and that sentence still appears in the formatted text. It was not removed automatically.";
    }

    // reviewed: the text handed to the formatter (after cleanup).
    // output: what the formatter returned.
    internal static Check Compare(string? reviewed, string? output)
    {
        if (string.IsNullOrWhiteSpace(reviewed)) return new Check(false, 0, 0, "");
        // Check every explicit retraction, not just the first. The prefix ends immediately
        // after each marker so Find identifies the sentence preceding that marker.
        foreach (Match marker in Marker().Matches(reviewed))
        {
            int previous = 0;
            foreach (Match earlier in Marker().Matches(reviewed[..marker.Index])) previous = earlier.Index + earlier.Length;
            var check = CompareOne(reviewed[previous..(marker.Index + marker.Length)], output);
            if (check.NeedsReview) return check;
        }
        return new Check(false, 0, 0, "");
    }

    private static Check CompareOne(string reviewed, string? output)
    {
        var retraction = Find(reviewed);
        if (!retraction.Found) return new Check(false, 0, 0, "");
        var words = ContentWords(retraction.Revoked);
        if (words.Count == 0) return new Check(false, 0, 0, "");
        var kept = LongestSharedRun(words, output ?? "");
        // One shared phrase is not evidence: a corrected sentence legitimately repeats its own
        // nouns ("I then selected the Groq API for reasoning"). What distinguishes an ignored
        // retraction is a long verbatim stretch of the revoked sentence surviving, or nearly all
        // of its distinct words surviving in order.
        bool still = kept >= 4 || kept * 10 >= words.Count * 6;
        return new Check(still, kept, words.Count, Shorten(retraction.Revoked));
    }

    // Longest run of consecutive revoked content words that appears in the output in the same
    // order. Order matters: "for brain and reasoning" surviving is evidence; the same words
    // scattered through a rewritten sentence are not.
    private static int LongestSharedRun(IReadOnlyList<string> words, string output)
    {
        int best = 0;
        // Simple quadratic scan: find each starting word in the output, then extend while the
        // following revoked words appear after it, in order.
        for (int start = 0; start < words.Count; start++)
        {
            var m = Regex.Match(output, $@"\b{Regex.Escape(words[start])}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!m.Success) continue;
            int run = 1, cursor = m.Index + m.Length;
            for (int next = start + 1; next < words.Count; next++)
            {
                var n = Regex.Match(output[cursor..], $@"\b{Regex.Escape(words[next])}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                if (!n.Success) break;
                run++;
                cursor += n.Index + n.Length;
            }
            best = Math.Max(best, run);
        }
        return best;
    }

    private static string Shorten(string text) => text.Length <= 60 ? text : text[..57] + "…";
}
