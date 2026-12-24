namespace IvySay;

// The formatter is allowed to change punctuation and small wording, but not the meaning of
// the dictation. These checks are deterministic and local. When one of them fires, the
// caller shows the user's locally repaired words instead of silently typing the model result.
internal sealed record FormattingFidelityIssue(string Draft, string Explanation);

internal static class FormattingFidelity
{
    public static FormattingFidelityIssue? Review(string? corrected, string? formatted, string? mode, bool exact = false, bool direct = false)
    {
        if (exact || direct || string.IsNullOrWhiteSpace(corrected) || string.IsNullOrWhiteSpace(formatted)) return null;
        if (string.Equals(corrected, formatted, StringComparison.Ordinal)) return null;

        var reasons = new List<string>();
        // Check every explicit retraction before judging ordinary wording. The cloud model is
        // told which span was revoked; this is the independent confirmation that it obeyed.
        var retraction = RetractionGuard.Compare(corrected, formatted);
        if (retraction.NeedsReview) reasons.Add(retraction.Explanation);

        // A polarity flip is never a legitimate punctuation edit.
        var negation = NegationGuard.Compare(corrected, formatted);
        if (negation.NeedsReview) reasons.Add(negation.Explanation);

        // Clean mode is the promise that the user's words are kept. Concise and Structured
        // deliberately rewrite, so the lexical check is only meaningful for Clean.
        // The lexical check is soft: a legitimate contraction expansion or a one-word reply can
        // look like a drop. Keep it for sentences long enough to make the ratio meaningful; the
        // negation and retraction checks still cover short, high-risk text.
        if (FormattingModes.Normalize(mode) == "clean" && WordCount.Count(corrected) >= 5 && !DictationGuard.IsConsistent(corrected, formatted))
            reasons.Add("The formatted text dropped too many of the words you said.");

        if (reasons.Count == 0) return null;
        string explanation = string.Join(" ", reasons) +
            " The formatter changed the meaning of your dictation, so nothing was typed automatically. Your original words are shown below; review or copy them.";
        return new FormattingFidelityIssue(corrected, explanation);
    }
}
