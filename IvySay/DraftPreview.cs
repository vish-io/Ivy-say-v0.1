using System.Text;

namespace IvySay;

// The preview is display-only. It is bounded, removes controls and bidi overrides, and never
// feeds insertion, history, the clipboard, diagnostics or persistence. The final text still
// follows the existing safety and insertion path.
internal static class DraftPreview
{
    internal static string Tail(string text, int maxCharacters = 80)
    {
        if (string.IsNullOrEmpty(text) || maxCharacters <= 0) return "";
        var safe = new StringBuilder();
        foreach (var rune in text.EnumerateRunes())
        {
            int value = rune.Value;
            if (value is '\r' or '\n' or '\t' or 0x2028 or 0x2029) { safe.Append(' '); continue; }
            if (value < 32 || value is >= 0x7f and <= 0x9f || value is >= 0x202a and <= 0x202e || value is >= 0x2066 and <= 0x2069) continue;
            safe.Append(rune.ToString());
        }
        string result = safe.ToString();
        if (result.Length <= maxCharacters) return result;
        int start = result.Length - maxCharacters;
        // Never begin the visible tail in the middle of a surrogate pair.
        if (char.IsLowSurrogate(result[start])) start++;
        return result[start..];
    }
}
