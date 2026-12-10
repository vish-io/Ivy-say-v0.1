using System.Text;
using System.Text.RegularExpressions;

namespace IvySay;

// Deterministic, conservative cleanup run before the formatter. Rules only remove
// hesitation sounds that cannot carry meaning and repair spacing. Ordinary words are
// never rewritten, so a rule cannot silently change what the user said.
internal sealed partial class SpeechCleanup
{
    [GeneratedRegex(@"(?<![\p{L}\p{M}\p{N}_])(?:um|umm|uh|uhh|erm|eh|hmm|mmm|mm|ah)(?![\p{L}\p{M}\p{N}_])[\s,]*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 100)]
    private static partial Regex Hesitation();

    [GeneratedRegex(@"[ \t]{2,}")]
    private static partial Regex RepeatedSpace();

    [GeneratedRegex(@",[ \t]*,([ \t]*)")]
    private static partial Regex CommaGap();

    [GeneratedRegex(@"\s+([.,;:!?])")]
    private static partial Regex SpaceBeforePunctuation();

    // Same character only: "..." and "!!!" collapse; ",;" and "o'clock" do not.
    [GeneratedRegex(@"([!?.,:;])\1+")]
    private static partial Regex RepeatedPunctuation();

    internal sealed record Result(string Text, int RemovedHesitations);

    public static Result Apply(string? text, bool removeHesitations)
    {
        if (string.IsNullOrEmpty(text)) return new(text ?? "", 0);
        if (text.Length > 4000) return new(text, 0); // Bound work on pathological input.
        int removed = 0;
        string result = text;
        if (removeHesitations)
        {
            result = Hesitation().Replace(result, _ => { removed++; return ""; });
            if (removed > 0)
            {
                result = RepeatedSpace().Replace(result, " ");
                // A removed hesitation between commas leaves ", ," behind.
                result = CommaGap().Replace(result, ", ");
                result = SpaceBeforePunctuation().Replace(result, "$1");
            }
        }
        result = RepeatedPunctuation().Replace(result, "$1");
        return new(result, removed);
    }

    // True when cleanup would leave nothing to insert.
    public static bool IsEmpty(string text) => string.IsNullOrWhiteSpace(text) || text.Trim(' ', '\t', '\r', '\n', ',', ';', ':', '-').Length == 0;
}
