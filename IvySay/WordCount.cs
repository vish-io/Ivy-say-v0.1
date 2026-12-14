using System.Globalization;
using System.Text.RegularExpressions;

namespace IvySay;

// One word count for the whole app. The Garden, the statistics file and the sprout totals must
// agree, or a day can read 412 words in one place and 409 in another; the rules here (letters,
// marks, digits, with internal apostrophes and hyphens joining a word) are the ones the existing
// statistics file already used.
internal static class WordCount
{
    private static readonly Regex Words = new(@"[\p{L}\p{M}\p{N}]+(?:['’-][\p{L}\p{M}\p{N}]+)*",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    public static int Count(string text)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        try { return Words.Matches(text).Count; }
        // A pathological string must not cost a dictation anything: fall back to whitespace.
        catch (RegexMatchTimeoutException) { return text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length; }
    }

    // "3 min spoken", "40 sec spoken". Coarse on purpose: the number is an impression of effort,
    // not a stopwatch, and a Garden card should not flicker between 2:59 and 3:00.
    public static string Spoken(TimeSpan duration)
    {
        if (duration <= TimeSpan.Zero) return "0 min spoken";
        if (duration.TotalSeconds < 60) return $"{Math.Max(1, (int)Math.Round(duration.TotalSeconds))} sec spoken";
        int minutes = (int)Math.Round(duration.TotalMinutes);
        return minutes == 1 ? "1 min spoken" : $"{minutes} min spoken";
    }

    // Thousands separators in the invariant style the rest of the app uses.
    public static string Number(long value) => value.ToString("N0", CultureInfo.CurrentCulture);
}
