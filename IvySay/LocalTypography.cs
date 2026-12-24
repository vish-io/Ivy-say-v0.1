using System.Text;

namespace IvySay;

// The final, local presentation pass. It runs after the cloud or local formatter and
// never changes a letter, digit, or word order: it only removes whitespace that cannot
// carry meaning and collapses runs of blank lines. Lines that look like code, URLs,
// paths, or email addresses are left byte-for-byte alone so a formatting pass can never
// damage technical text. Any unexpected input returns unchanged.
internal static class LocalTypography
{
    internal const int MaxCharacters = 16000;

    public static string Apply(string? text)
    {
        if (string.IsNullOrEmpty(text) || text.Length > MaxCharacters) return text ?? "";
        try { return ApplyCore(text); }
        catch { return text; }
    }

    private static string ApplyCore(string text)
    {
        string newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        string normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        string[] lines = normalized.Split('\n');
        var output = new List<string>(lines.Length);
        bool previousBlank = false;
        foreach (string raw in lines)
        {
            if (raw.Trim(' ', '\t').Length == 0)
            {
                if (previousBlank || output.Count == 0) continue;
                output.Add("");
                previousBlank = true;
                continue;
            }
            previousBlank = false;
            if (LooksCodeLike(raw))
            {
                output.Add(raw);
                continue;
            }
            output.Add(TidyLine(raw.TrimEnd(' ', '\t')));
        }
        while (output.Count > 0 && output[^1].Length == 0) output.RemoveAt(output.Count - 1);
        if (output.Count == 0) return text;
        return string.Join(newline, output);
    }

    // Keeps leading indentation exactly. Collapses repeated spaces/tabs to one space and
    // removes spaces before punctuation. It never inserts a space or a punctuation mark.
    private static string TidyLine(string line)
    {
        var sb = new StringBuilder(line.Length);
        bool leading = true;
        bool previousSpace = false;
        foreach (char c in line)
        {
            if (c is ' ' or '\t')
            {
                if (leading) { sb.Append(c); continue; }
                if (previousSpace) continue;
                sb.Append(' ');
                previousSpace = true;
                continue;
            }
            if (",.;:!?".Contains(c) && !leading)
            {
                while (sb.Length > 0 && sb[^1] == ' ') sb.Length--;
            }
            sb.Append(c);
            previousSpace = false;
            leading = false;
        }
        return sb.ToString();
    }

    // Conservative: a line that might be code or a machine-readable value is not touched at
    // all. This is intentionally broader than a code detector; skipping a prose line is
    // harmless, while rewriting code is not.
    private static bool LooksCodeLike(string line)
    {
        string trimmed = line.TrimStart();
        if (line.Length > trimmed.Length) return true;
        return trimmed.Contains("://", StringComparison.Ordinal)
            || trimmed.Contains("```", StringComparison.Ordinal)
            || trimmed.Contains("=>", StringComparison.Ordinal)
            || trimmed.Contains(" = ", StringComparison.Ordinal)
            || trimmed.Contains("==", StringComparison.Ordinal)
            || trimmed.Contains("</", StringComparison.Ordinal)
            || trimmed.Contains("#include", StringComparison.Ordinal)
            || trimmed.Contains("console.", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("$ ", StringComparison.Ordinal)
            || trimmed.StartsWith("> ", StringComparison.Ordinal)
            || trimmed.Contains("@", StringComparison.Ordinal)
            || trimmed.Contains("\\", StringComparison.Ordinal)
            || trimmed.Contains("{", StringComparison.Ordinal)
            || trimmed.Contains("}", StringComparison.Ordinal);
    }
}
