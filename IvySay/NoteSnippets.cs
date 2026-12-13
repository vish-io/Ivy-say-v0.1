using System.Text;
using System.Text.RegularExpressions;

namespace IvySay;

// Turning notes into snippets, in bulk.
//
// Snippets are the most useful feature here and the hardest to start using: Settings → My words asks
// for "spoken phrase => text" lines typed by hand, one at a time, and nothing explains when you would
// want one. The natural thing to do with a note you have written ("my sign off" with the paragraph
// you always paste) is to make it a snippet — but the two screens do not know about each other.
//
// This bridges them. It is the draft step only: nothing is saved until the user confirms, every
// phrase is editable, and a phrase that already exists is reported rather than overwritten.
internal static class NoteSnippets
{
    // The limits the editor enforces, in one place, so the dialog can count characters honestly.
    public const int MaxPhrase = 80;
    public const int MaxExpansion = 300;
    public const int MaxSnippets = 25;

    internal sealed record Draft(Note Note, string Phrase, string Expansion, string Problem);

    // Every note becomes a candidate. A note is a poor snippet when it has no body or when the
    // body cannot fit inside the expansion limit — that is reported, not silently truncated,
    // because a silently shortened expansion would insert the wrong words later.
    internal static IReadOnlyList<Draft> Drafts(IEnumerable<Note> notes, IEnumerable<KeyValuePair<string, string>> existing)
    {
        var taken = new HashSet<string>(existing.Select(e => Normalize(e.Key)), StringComparer.OrdinalIgnoreCase);
        var drafts = new List<Draft>();
        foreach (var note in notes)
        {
            // The note's title is what the user would say; failing that, its first few words.
            string phrase = Normalize(note.Title.Length > 0 ? note.Title : NotesStore.AutomaticTitle(note.Body));
            string expansion = Collapse(note.Body);
            string problem = "";
            if (expansion.Length == 0) problem = "This note is empty, so there is nothing to insert.";
            else if (expansion.Length > MaxExpansion) problem = $"Too long for a snippet ({expansion.Length} of {MaxExpansion} characters). Shorten the note, or add it in Settings instead.";
            else if (phrase.Length == 0) problem = "This note needs a title or some words to use as the phrase.";
            else if (phrase.Length > MaxPhrase) problem = $"The phrase is too long ({phrase.Length} of {MaxPhrase} characters).";
            else if (taken.Contains(phrase)) problem = "A snippet with this phrase already exists.";
            else if (drafts.Count(d => d.Problem.Length == 0) >= MaxSnippets) problem = $"Snippets are limited to {MaxSnippets}.";
            drafts.Add(new Draft(note, phrase, expansion, problem));
        }
        return drafts;
    }

    // Bodies are Markdown. A snippet inserts plain text into someone else's app, so the markers
    // that only mean something in a note editor are removed here rather than pasted as noise.
    internal static string Collapse(string body)
    {
        string text = (body ?? "").ReplaceLineEndings("\n").Trim();
        if (text.Length == 0) return "";
        // ^ with Multiline, not \A: \A anchors to the start of the whole string, so it would only
        // ever strip the first line and leave every later heading and bullet in place.
        text = Regex.Replace(text, @"^#{1,6}\s+", "", RegexOptions.Multiline, TimeSpan.FromMilliseconds(200)); // headings
        text = Regex.Replace(text, @"^\s*[-*+]\s+\[[ xX]\]\s*", "", RegexOptions.Multiline, TimeSpan.FromMilliseconds(200)); // checkboxes
        text = Regex.Replace(text, @"^\s*[-*+]\s+", "", RegexOptions.Multiline, TimeSpan.FromMilliseconds(200)); // bullets
        text = Regex.Replace(text, @"(\*\*|__|\*|_|`)", "", RegexOptions.None, TimeSpan.FromMilliseconds(200)); // emphasis and code marks
        // Paragraph breaks become single spaces: a snippet is one line in the settings format, and
        // a pasted double newline in the middle of a sentence reads as a mistake.
        text = Regex.Replace(text, @"\n{2,}", "\n", RegexOptions.None, TimeSpan.FromMilliseconds(200));
        text = Regex.Replace(text, @"[ \t]{2,}", " ", RegexOptions.None, TimeSpan.FromMilliseconds(200));
        return text.Trim();
    }

    internal static string Normalize(string phrase)
    {
        string text = (phrase ?? "").ReplaceLineEndings(" ").Trim();
        text = text.TrimEnd('.', ',', '!', '?', ':').Trim();
        // The format is one snippet per line, so a line break in a phrase would split it in two.
        return Regex.Replace(text, @"\s{2,}", " ", RegexOptions.None, TimeSpan.FromMilliseconds(100));
    }

    // Merge confirmed drafts into the existing settings text without touching anything else.
    // Returns the new text and how many were added; a draft whose phrase now collides is skipped
    // rather than replacing whatever is already there under that name.
    internal static (string Snippets, int Added, IReadOnlyList<string> Skipped) Merge(
        string existingSnippets,
        IEnumerable<(string Phrase, string Expansion)> chosen,
        Action<string> validate)
    {
        var lines = (existingSnippets ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string line in lines)
        {
            int at = line.IndexOf("=>", StringComparison.Ordinal);
            if (at > 0) taken.Add(Normalize(line[..at]));
        }
        var skipped = new List<string>();
        int added = 0;
        foreach (var (phrase, expansion) in chosen)
        {
            string clean = Normalize(phrase);
            string value = (expansion ?? "").ReplaceLineEndings(" ").Trim();
            if (clean.Length is 0 or > MaxPhrase || value.Length is 0 or > MaxExpansion || taken.Contains(clean)) { skipped.Add(clean); continue; }
            if (lines.Count >= MaxSnippets) { skipped.Add(clean); continue; }
            string candidate = string.Join("\n", lines.Append($"{clean} => {value}"));
            // Validate the whole set before accepting it, so one bad entry cannot corrupt a
            // settings file the app refuses to load afterwards.
            try { validate(candidate); }
            catch (ArgumentException) { skipped.Add(clean); continue; }
            lines.Add($"{clean} => {value}");
            taken.Add(clean);
            added++;
        }
        var sb = new StringBuilder();
        foreach (string line in lines) { if (sb.Length > 0) sb.Append('\n'); sb.Append(line); }
        return (sb.ToString(), added, skipped);
    }
}
