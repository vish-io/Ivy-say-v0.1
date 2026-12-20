using System.Text;

namespace IvySay;

// The preview is display-only. It is bounded, removes controls/bidi overrides and never feeds
// insertion or persistence. Final text still follows the existing safety and insertion path.
internal static class DraftPreview
{
    internal static string Tail(string text, int maxCharacters = 80)
    {
        var safe = new StringBuilder();
        foreach (var rune in text.EnumerateRunes())
        {
            int v = rune.Value;
            if (v is '\r' or '\n' or '\t') { safe.Append(' '); continue; }
            if (v < 32 || v is >= 0x7f and <= 0x9f || v is >= 0x202a and <= 0x202e || v is >= 0x2066 and <= 0x2069) continue;
            safe.Append(rune.ToString());
        }
        string result = safe.ToString();
        if (result.Length <= maxCharacters) return result;
        int start = result.Length - maxCharacters;
        if (char.IsLowSurrogate(result[start])) start++;
        return result[start..];
    }
}
