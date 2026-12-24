using System.Text;
using System.Text.RegularExpressions;

namespace IvySay;

// Explicit spoken formatting controls, matched only at the start or end of an
// utterance from a fixed phrase list. Nothing mid-sentence is rewritten, and an
// unrecognised or partial phrase is left in the text for the formatter to see.
internal static partial class SpeechCommands
{
    internal enum Shape { Plain, Bullets, Numbered }

    internal sealed record Command(string Remainder, Shape Shape, bool AllCaps, bool NewLine, bool SentenceEnd, string Applied);

    [GeneratedRegex(@"[\s,]*[.;!?,]*\s*$")]
    private static partial Regex TrailingPunctuation();

    [GeneratedRegex(@"^[\s,;:.-]+")]
    private static partial Regex LeadingJoiner();

    // Keep sentence-ending periods; only drop separators left by a removed command.
    [GeneratedRegex(@"[\s,;:]+$")]
    private static partial Regex TrailingJoiner();

    private sealed record Phrase(string Words, Action<Builder> Apply);

    private sealed class Builder
    {
        public Shape Shape { get; set; }
        public bool AllCaps { get; set; }
        public bool NewLine { get; set; }
        public bool SentenceEnd { get; set; }
        public List<string> Applied { get; } = new();
    }

    private static readonly Dictionary<string, Action<Builder>> Phrases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["bullet point"] = b => b.Shape = Shape.Bullets,
        ["bullet list"] = b => b.Shape = Shape.Bullets,
        ["bullet points"] = b => b.Shape = Shape.Bullets,
        ["make a bullet list"] = b => b.Shape = Shape.Bullets,
        ["numbered list"] = b => b.Shape = Shape.Numbered,
        ["numbered points"] = b => b.Shape = Shape.Numbered,
        ["make a numbered list"] = b => b.Shape = Shape.Numbered,
        ["new line"] = b => b.NewLine = true,
        ["new paragraph"] = b => b.NewLine = true,
        ["all caps"] = b => b.AllCaps = true,
        // Only applied when the sentence already looks complete; see Parse.
        ["period"] = b => { },
        ["full stop"] = b => { },
    };

    // Longest phrases first so "make a bullet list" wins over "bullet point".
    private static readonly string[] Ordered = Phrases.Keys.OrderByDescending(k => k.Length).ToArray();

    // Spoken layout is local language parsing, not an AI setting. It runs even when the
    // network is unavailable or the cloud formatter is skipped.
    public static Command? Parse(string? transcript)
    {
        if (string.IsNullOrWhiteSpace(transcript) || transcript.Length > 2000) return null;
        if (transcript.Any(char.IsControl)) return null;
        var builder = new Builder();
        string text = transcript.Trim();

        // At most two leading and two trailing commands; each must match a whole phrase.
        for (int i = 0; i < 2; i++)
        {
            if (!TryStrip(ref text, leading: true, builder)) break;
        }
        for (int i = 0; i < 2; i++)
        {
            if (!TryStrip(ref text, leading: false, builder)) break;
        }
        if (builder.Applied.Count == 0) return null;

        // Remove separators left by stripped commands before judging the sentence, so
        // "Send the invoice today, period." is not rejected for ending in a comma.
        text = TrailingJoiner().Replace(LeadingJoiner().Replace(text.Trim(), ""), "");
        if (SpeechCleanup.IsEmpty(text) || !text.Any(char.IsLetterOrDigit)) return null;

        // "period" is an ordinary English word ("the Victorian period", "in that period").
        // Treat it as a command only when the remaining text reads like a finished
        // sentence: it already ends a sentence, or it is long enough and does not end in
        // a determiner or a proper noun that "period" would belong to.
        if (builder.Applied.Any(p => p is "period" or "full stop"))
        {
            string candidate = text.TrimEnd();
            bool endsSentence = candidate.Length > 0 && candidate[^1] is '.' or '!' or '?';
            string[] words = candidate.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string last = words.Length > 0 ? words[^1].Trim(',', ';', ':') : "";
            bool nounPhrase = Determiners.Contains(last) || (last.Length > 0 && char.IsUpper(last[0]) && words.Length < 6);
            bool accept = endsSentence || (words.Length >= 3 && !nounPhrase);
            if (!accept) return null;
            builder.SentenceEnd = true;
        }
        return new Command(text, builder.Shape, builder.AllCaps, builder.NewLine, builder.SentenceEnd, string.Join(", ", builder.Applied));
    }

    private static bool TryStrip(ref string text, bool leading, Builder builder)
    {
        string trimmed = leading ? text.TrimStart() : TrailingPunctuation().Replace(text, "");
        foreach (string phrase in Ordered)
        {
            bool matched = leading
                ? trimmed.StartsWith(phrase, StringComparison.OrdinalIgnoreCase)
                : trimmed.EndsWith(phrase, StringComparison.OrdinalIgnoreCase);
            if (!matched) continue;
            // The boundary character must end the phrase, never continue another word.
            if (leading && trimmed.Length > phrase.Length && IsWordCharacter(trimmed[phrase.Length])) continue;
            if (!leading && trimmed.Length > phrase.Length && IsWordCharacter(trimmed[trimmed.Length - phrase.Length - 1])) continue;
            Phrases[phrase](builder);
            builder.Applied.Add(phrase);
            trimmed = leading ? trimmed[phrase.Length..].TrimStart() : trimmed[..(trimmed.Length - phrase.Length)].TrimEnd();
            text = trimmed;
            return true;
        }
        return false;
    }

    private static readonly HashSet<string> Determiners = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "a", "an", "this", "that", "these", "those", "my", "your", "our", "their",
        "its", "his", "her", "next", "last", "current", "same", "whole", "entire", "long",
        "short", "brief", "such", "another", "each", "every", "no", "any"
    };

    private static bool IsWordCharacter(char c) => char.IsLetterOrDigit(c) || c == '_' || c == '\'';

    // Structure is applied to the finished text, never invented by the formatter.
    public static string ApplyShape(string text, Command command)
    {
        string result = text.Trim();
        if (command.SentenceEnd && result.Length > 0 && !".!?".Contains(result[^1])) result += ".";
        if (command.AllCaps) result = result.ToUpperInvariant();
        if (command.NewLine) result = Environment.NewLine + result;
        switch (command.Shape)
        {
            case Shape.Bullets:
                return string.Join(Environment.NewLine, Sentences(result).Select(s => "• " + s));
            case Shape.Numbered:
                var parts = Sentences(result);
                var sb = new StringBuilder();
                for (int i = 0; i < parts.Count; i++) { if (i > 0) sb.Append(Environment.NewLine); sb.Append(i + 1).Append(". ").Append(parts[i]); }
                return sb.ToString();
            default:
                return result;
        }
    }

    private static List<string> Sentences(string text)
    {
        var parts = new List<string>();
        foreach (string line in text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int start = 0;
            for (int i = 0; i < line.Length; i++)
            {
                if (line[i] is not ('?' or '!' or '.' or ';')) continue;
                // Do not split decimals, abbreviations like "e.g." or trailing punctuation runs.
                if (line[i] == '.' && i > 0 && char.IsDigit(line[i - 1]) && i + 1 < line.Length && char.IsDigit(line[i + 1])) continue;
                string candidate = line[start..(i + 1)].Trim();
                if (candidate.Any(char.IsLetterOrDigit)) { parts.Add(candidate); start = i + 1; }
            }
            string rest = line[start..].Trim();
            if (rest.Length > 0) parts.Add(rest);
        }
        return parts;
    }
}
