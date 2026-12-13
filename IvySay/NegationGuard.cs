using System.Text.RegularExpressions;

namespace IvySay;

// Checks the formatter's output against what the user actually said, on the one class of
// change that is never a legitimate edit: dropping or adding a negation.
//
// Why this exists. A formatter asked to "fix punctuation and grammar, never change meaning"
// will still occasionally flip "do not send it" into "send it", especially when the transcript
// is long and was assembled from several chunks — the model sees a wall of text with no cue
// that one small word carries the whole polarity. Nothing downstream can notice: the text is
// grammatical, plausible, and gets typed into the user's document. That is the worst failure
// this app can have short of running a command, so it is checked deterministically.
//
// The check is deliberately narrow. It only reports a change when the count of negation cues
// changes; it never rewrites text, never guesses which reading was intended, and any doubt
// resolves to "no problem found" so it cannot block a legitimate dictation.
internal static partial class NegationGuard
{
    // Words that carry polarity. Boundaries matter: "not" must not fire inside "note",
    // "nothing" or "another". Contractions are listed because transcriptions produce them
    // both as "don't" and as "do not".
    [GeneratedRegex(@"\b(?:not|no|never|none|nothing|nobody|nowhere|neither|nor|cannot|without|cant|dont|doesnt|didnt|isnt|arent|wasnt|werent|wont|wouldnt|couldnt|shouldnt|aint|hasnt|havent|hadnt)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 200)]
    private static partial Regex Negations();

    // Spoken correction markers. "no wait, move it to tuesday" is the user revising themselves,
    // which the formatter is allowed to collapse; the bare "no" there carries no polarity. These
    // are removed before counting so a legitimate correction is never mistaken for a flip.
    [GeneratedRegex(@"\bno[\s,]+(?=(?:wait|sorry|i mean|actually|hold on)\b)|\bor rather\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 100)]
    private static partial Regex CorrectionMarker();

    // "n't" as a suffix, including the curly apostrophe a model may emit.
    [GeneratedRegex(@"\w(?:n['’]t)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 200)]
    private static partial Regex ContractionNt();

    internal sealed record Check(bool LostNegation, bool GainedNegation, int Said, int Written)
    {
        // True when the output must not be inserted without the user seeing it first.
        internal bool NeedsReview => LostNegation || GainedNegation;

        // The sentence for the review window. Says what changed, not what to do about it.
        internal string Explanation => LostNegation
            ? $"Your dictation contained {Said} negation{(Said == 1 ? "" : "s")} and the formatted text contains {Written}. A \"not\" may have been dropped or flipped, which reverses the meaning."
            : $"Your dictation contained {Said} negation{(Said == 1 ? "" : "s")} and the formatted text contains {Written}. A negation may have been added, which changes the meaning.";
    }

    internal static int Count(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0;
        text = CorrectionMarker().Replace(text, " ");
        // Contraction and word forms can both match the same token ("can't" and "cant" are
        // different tokens, but "n't" inside "don't" also matches the word list only if the
        // list contains the contraction, which it does not) so bound the count to real tokens.
        return Negations().Matches(text).Count + ContractionNt().Matches(text).Count;
    }

    // said: the text handed to the formatter (the cleaned transcript).
    // written: what the formatter returned.
    internal static Check Compare(string? said, string? written)
    {
        int before = Count(said);
        int after = Count(written);
        return new Check(LostNegation: after < before, GainedNegation: after > before, Said: before, Written: after);
    }
}
