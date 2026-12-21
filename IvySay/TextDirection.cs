namespace IvySay;

// WPF's TextBox handles bidirectional runs itself; this only chooses the paragraph direction so a
// pure Arabic, Hebrew or Urdu dictation starts at the right edge instead of hugging the left one.
internal static partial class TextDirection
{
    public static bool IsRightToLeft(string? text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        foreach (char c in text)
        {
            if (!char.IsLetter(c)) continue;
            return IsRtlLetter(c);
        }
        return false;
    }

    private static bool IsRtlLetter(char c) => c is >= '\u0590' and <= '\u08FF'
        or >= '\uFB1D' and <= '\uFDFF'
        or >= '\uFE70' and <= '\uFEFF';
}
