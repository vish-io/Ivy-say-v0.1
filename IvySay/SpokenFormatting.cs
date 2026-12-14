using System.Text.RegularExpressions;

namespace IvySay;

// Local interpretation of explicit dictation controls. Never interprets numbers as list
// markers unless the speaker says "numbered list" and supplies a sequence starting at one.
// A punctuation boundary is required for ambiguous single words such as "comma".
internal static class SpokenFormatting
{
    internal sealed record Result(string Text, bool Applied);
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static readonly TimeSpan Timeout = TimeSpan.FromMilliseconds(100);
    private static readonly Regex ListPrefix = new(@"^\s*(?:make\s+a\s+)?numbered\s+(?:list|points)\b[\s,:;.-]*", Options, Timeout);
    private static readonly Regex ListMarkers = new(@"(?<![\p{L}\p{N}_])(?<n>one|two|three|four|five|six|seven|eight|nine|ten|first|second|third|fourth|fifth|sixth|seventh|eighth|ninth|tenth|[1-9]|10)(?![\p{L}\p{N}_])\s*[.)\]:,]?\s+", Options, Timeout);
    private static readonly Regex Controls = new(@"(?<![\p{L}\p{N}_])(?:new\s+paragraph|new\s+line|open\s+quotation\s+mark|close\s+quotation\s+mark|open\s+quote|close\s+quote|quotation\s+mark|quote|unquote|question\s+mark|exclamation\s+(?:mark|point)|full\s+stop|em\s+dash|en\s+dash|ellipsis|asterisk|ampersand|semicolon|colon|comma|period)(?![\p{L}\p{N}_])", Options, Timeout);
    private static readonly string[] Cardinal = { "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten" };
    private static readonly string[] Ordinal = { "first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth", "ninth", "tenth" };

    internal static Result Apply(string? input)
    {
        if (string.IsNullOrWhiteSpace(input) || input.Length > 16000 || input.Any(c => char.IsControl(c) && c is not ('\r' or '\n' or '\t'))) return new(input ?? "", false);
        string text = input.Trim();
        bool applied = false;
        var prefix = ListPrefix.Match(text);
        // Without an explicit list command, require comma/colon-delimited ordinal markers.
        // This avoids interpreting ordinary prose such as "one day we met two people" as a list.
        bool implicitList = !prefix.Success && Regex.IsMatch(text, @"^\s*(?:one|first|1)[,):]\s+", Options, Timeout);
        if (prefix.Success || implicitList)
        {
            string body = prefix.Success ? text[prefix.Length..] : text;
            var matches = ListMarkers.Matches(body).Cast<Match>().ToArray();
            // Require the first marker at the beginning and at least two sequential items.
            var sequence = new List<Match>();
            if (matches.Length > 0 && matches[0].Index == 0 && Number(matches[0].Groups["n"].Value) == 1)
            {
                sequence.Add(matches[0]);
                foreach (var match in matches.Skip(1))
                {
                    int n = Number(match.Groups["n"].Value);
                    bool numeric = char.IsDigit(match.Groups["n"].Value[0]);
                    bool markedNumber = !numeric || match.Value.TrimEnd().EndsWith(".", StringComparison.Ordinal) || match.Value.TrimEnd().EndsWith(")", StringComparison.Ordinal) || match.Value.TrimEnd().EndsWith(",", StringComparison.Ordinal) || match.Value.TrimEnd().EndsWith(":", StringComparison.Ordinal);
                    bool delimited = prefix.Success || (match.Index > 0 && body[..match.Index].TrimEnd().EndsWith(",", StringComparison.Ordinal) && match.Value.TrimEnd().EndsWith(",", StringComparison.Ordinal));
                    if (markedNumber && delimited && n == sequence.Count + 1 && match.Index > sequence[^1].Index + sequence[^1].Length)
                        sequence.Add(match);
                }
            }
            if (sequence.Count >= 2 && sequence[^1].Index + sequence[^1].Length < body.Length)
            {
                var items = new List<string>();
                for (int i = 0; i < sequence.Count; i++)
                {
                    int start = sequence[i].Index + sequence[i].Length;
                    int end = i + 1 < sequence.Count ? sequence[i + 1].Index : body.Length;
                    string item = body[start..end].Trim(' ', '\t', '\r', '\n', ',', ';');
                    if (item.Length == 0) { items.Clear(); break; }
                    items.Add($"{i + 1}. {item}");
                }
                if (items.Count >= 2) { text = string.Join(Environment.NewLine, items); applied = true; }
            }
        }
        // Interpret phrases in a single pass; replacing from right to left avoids offset drift.
        var controls = Controls.Matches(text).Cast<Match>().ToArray();
        bool quoteOpen = false;
        var replacements = new List<(int Start, int Length, string Value)>();
        foreach (var match in controls)
        {
            string phrase = Regex.Replace(match.Value.ToLowerInvariant(), @"\s+", " ");
            int before = match.Index - 1, after = match.Index + match.Length;
            while (before >= 0 && text[before] is ' ' or '\t') before--;
            while (after < text.Length && text[after] is ' ' or '\t') after++;
            bool boundary = before < 0 || after >= text.Length || IsSeparator(text[before]) || IsSeparator(text[after]);
            // Whisper frequently inserts a comma before a command; interior ordinary words such
            // as "the new line of code" and "the Victorian period" should survive.
            if ((phrase is "new line" or "new paragraph" or "comma" or "period" or "colon" or "semicolon" or "quote") && !boundary) continue;
            if (phrase == "period" && !IsPunctuationCommand(text, match.Index)) continue;
            string value = phrase switch
            {
                "new line" => Environment.NewLine,
                "new paragraph" => Environment.NewLine + Environment.NewLine,
                "comma" => ",", "period" or "full stop" => ".", "question mark" => "?",
                "exclamation mark" or "exclamation point" => "!", "colon" => ":", "semicolon" => ";",
                "em dash" => "—", "en dash" => "–", "ellipsis" => "…", "asterisk" => "*", "ampersand" => "&",
                "open quote" or "open quotation mark" => "\"", "close quote" or "close quotation mark" or "unquote" => "\"",
                "quote" or "quotation mark" => "\"", _ => ""
            };
            bool opening = phrase.StartsWith("open ", StringComparison.Ordinal) || ((phrase is "quote" or "quotation mark") && !quoteOpen);
            if (phrase is "quote" or "quotation mark") quoteOpen = !quoteOpen;
            else if (phrase.StartsWith("open ", StringComparison.Ordinal)) quoteOpen = true;
            else if (phrase is "unquote" or "close quote" or "close quotation mark") quoteOpen = false;
            int start = match.Index, end = match.Index + match.Length;
            // Remove transcriber-inserted separators, without removing a preceding sentence end.
            while (start > 0 && text[start - 1] is ' ' or '\t') start--;
            if (start > 0 && text[start - 1] == ',') { start--; while (start > 0 && text[start - 1] == ' ') start--; }
            while (end < text.Length && text[end] is ' ' or '\t') end++;
            if (end < text.Length && text[end] is ',' or '.' && (end + 1 == text.Length || char.IsWhiteSpace(text[end + 1]))) end++;
            while (end < text.Length && text[end] is ' ' or '\t') end++;
            bool line = phrase is "new line" or "new paragraph";
            string left = opening && start > 0 && text[start - 1] is not ('\r' or '\n' or ' ') ? " " : "";
            string right = !line && !opening && end < text.Length && text[end] is not ('\r' or '\n' or '.' or ',' or '!' or '?' or ':' or ';') ? " " : "";
            replacements.Add((start, end - start, left + value + right));
        }
        for (int i = replacements.Count - 1; i >= 0; i--)
        {
            var r = replacements[i];
            // Adjacent commands can consume the same separator. Do not overlap replacements.
            int end = i + 1 < replacements.Count ? Math.Min(r.Start + r.Length, replacements[i + 1].Start) : r.Start + r.Length;
            text = text[..r.Start] + r.Value + text[end..];
            applied = true;
        }
        return new(text, applied);
    }

    private static bool IsSeparator(char c) => c is ',' or ';' or ':' or '.' or '!' or '?' or '\r' or '\n';
    private static bool IsPunctuationCommand(string text, int index)
    {
        string before = text[..index].TrimEnd();
        if (before.Length == 0 || before.EndsWith(',')) return true;
        var words = before.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Length >= 3 && words[^1].ToLowerInvariant() is not ("the" or "a" or "this" or "that" or "victorian");
    }
    private static int Number(string value)
    {
        int index = Array.FindIndex(Cardinal, x => x.Equals(value, StringComparison.OrdinalIgnoreCase));
        if (index < 0) index = Array.FindIndex(Ordinal, x => x.Equals(value, StringComparison.OrdinalIgnoreCase));
        return index >= 0 ? index + 1 : int.TryParse(value, out int n) ? n : 0;
    }
}
