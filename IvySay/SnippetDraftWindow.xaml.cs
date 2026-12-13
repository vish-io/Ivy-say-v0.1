using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace IvySay;

// Turning notes into snippets, with the friction removed rather than explained.
//
// The old path was: find Settings → My words, scroll to Snippets, type "spoken phrase => text" by
// hand, save, tick a checkbox, save again. This dialog starts from notes the user already wrote,
// fills both halves in, shows what will happen in words ("say this, get that"), and saves in one
// press. Every field stays editable because an automatic phrase is a guess.
public partial class SnippetDraftWindow : Window
{
    // One editable row per note. Built in code because the row is a form, not a list item.
    private sealed class NoteRow
    {
        public required Note Note { get; init; }
        public required NoteSnippets.Draft Draft { get; init; }
        public required CheckBox Include { get; init; }
        public required TextBox Phrase { get; init; }
        public required TextBlock Summary { get; init; }
    }

    private readonly List<NoteRow> rows = new();
    // Returns the merged snippet text and how many were added; the host persists it.
    private readonly Func<IReadOnlyList<(string Phrase, string Expansion)>, (int Added, IReadOnlyList<string> Skipped)> commit;

    internal SnippetDraftWindow(IReadOnlyList<Note> notes, IReadOnlyList<KeyValuePair<string, string>> existing,
        Func<IReadOnlyList<(string Phrase, string Expansion)>, (int Added, IReadOnlyList<string> Skipped)> commit)
    {
        InitializeComponent();

        // Escape closes every secondary window, the same way it closes a dialog. A window that
        // only closes from its own button is a window people try to dismiss with Escape and then
        // assume is stuck.
        PreviewKeyDown += EscapeCloses;
        this.commit = commit;
        var drafts = NoteSnippets.Drafts(notes, existing);
        int usable = drafts.Count(d => d.Problem.Length == 0);
        ExistingHint.Text = existing.Count == 0
            ? "You have no snippets yet. These will be your first."
            : $"You already have {existing.Count} snippet{(existing.Count == 1 ? "" : "s")}. Existing ones are never changed; only new phrases are added.";
        if (drafts.Count > 0)
            ExampleText.Text = $"Example: say \u201c{drafts.FirstOrDefault(d => d.Problem.Length == 0)?.Phrase ?? drafts[0].Phrase}\u201d and the note's text is inserted instead.";
        foreach (var draft in drafts) Build(draft);
        StatusText.Text = usable == 0
            ? "None of these notes can become a snippet. Empty notes and notes longer than 300 characters are listed with the reason."
            : $"{usable} of {drafts.Count} can be added. Untick any you do not want.";
        AddButton.IsEnabled = usable > 0;
    }

    private void Build(NoteSnippets.Draft draft)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
        var card = new Border
        {
            Style = (Style)FindResource("Card"),
            Child = panel
        };
        var include = new CheckBox
        {
            IsChecked = draft.Problem.Length == 0,
            IsEnabled = draft.Problem.Length == 0,
            Content = draft.Note.Pinned ? "Include (pinned note)" : "Include",
            Margin = new Thickness(0, 0, 0, 6)
        };
        var phraseLabel = new TextBlock { Text = "Say this:", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 4) };
        var phrase = new TextBox
        {
            Text = draft.Phrase,
            MaxLength = NoteSnippets.MaxPhrase,
            IsEnabled = draft.Problem.Length == 0,
            ToolTip = "The words you will say. Keep it short and distinctive."
        };
        // An attached property, so it is set on the instance rather than in the initializer.
        AutomationProperties.SetName(phrase, "Spoken phrase for this snippet");
        var preview = new TextBlock
        {
            Text = string.IsNullOrEmpty(draft.Expansion) ? "" : "→ inserts: " + Truncate(draft.Expansion, 180),
            TextWrapping = TextWrapping.Wrap,
            Foreground = (Brush)FindResource("mutedForeground"),
            FontSize = 12,
            Margin = new Thickness(0, 6, 0, 0)
        };
        var count = new TextBlock
        {
            Foreground = draft.Problem.Length > 0 ? (Brush)FindResource("StatusWarning") : (Brush)FindResource("mutedForeground"),
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 0),
            Text = draft.Problem.Length > 0
                ? draft.Problem
                : $"{draft.Expansion.Length} of {NoteSnippets.MaxExpansion} characters · “{draft.Note.Title}”"
        };
        // Editing the phrase re-checks the length limit live, so the count is never a surprise.
        phrase.TextChanged += (_, _) =>
        {
            string text = phrase.Text.Trim();
            bool ok = text.Length is > 0 and <= NoteSnippets.MaxPhrase;
            count.Text = ok ? $"{draft.Expansion.Length} of {NoteSnippets.MaxExpansion} characters · “{draft.Note.Title}”"
                            : "Keep the phrase under 80 characters.";
            count.Foreground = (Brush)FindResource(ok ? "mutedForeground" : "StatusWarning");
        };
        panel.Children.Add(include);
        panel.Children.Add(phraseLabel);
        panel.Children.Add(phrase);
        panel.Children.Add(preview);
        panel.Children.Add(count);
        DraftList.Children.Add(card);
        rows.Add(new NoteRow { Note = draft.Note, Draft = draft, Include = include, Phrase = phrase, Summary = count });
    }

    private static string Truncate(string text, int max) => text.Length <= max ? text : text[..max].TrimEnd() + "…";

    private void SelectAll(object sender, RoutedEventArgs e)
    {
        foreach (var row in rows.Where(r => r.Draft.Problem.Length == 0)) row.Include.IsChecked = true;
    }

    private void SelectNone(object sender, RoutedEventArgs e)
    {
        foreach (var row in rows) row.Include.IsChecked = false;
    }

    private void Add(object sender, RoutedEventArgs e)
    {
        var chosen = rows
            .Where(r => r.Include.IsChecked == true && r.Draft.Problem.Length == 0)
            .Select(r => (Phrase: NoteSnippets.Normalize(r.Phrase.Text), Expansion: r.Draft.Expansion))
            .Where(r => r.Phrase.Length > 0)
            .ToList();
        if (chosen.Count == 0) { StatusText.Text = "Tick at least one note first."; return; }
        var (added, skipped) = commit(chosen);
        if (added == 0)
        {
            StatusText.Text = skipped.Count > 0
                ? "Nothing was added: " + string.Join(", ", skipped.Select(s => $"\u201c{s}\u201d already exists or was too long")) + "."
                : "Nothing was added.";
            return;
        }
        string message = $"{added} snippet{(added == 1 ? "" : "s")} added";
        if (skipped.Count > 0) message += $"; {skipped.Count} skipped because the phrase already exists";
        IvyDialog.Show(message + ". Say the phrase in any app to insert the note's text. Snippet expansion is " +
            (EnableExpansion.IsChecked == true ? "on." : "off — turn it on in Settings → My words."), "Ivy Say · Snippets");
        DialogResult = true;
    }

    private void Cancel(object sender, RoutedEventArgs e) => DialogResult = false;

    private void EscapeCloses(object sender, System.Windows.Input.KeyEventArgs e)
    {
        // Not while somebody is typing a shortcut or editing text with a real Escape meaning.
        if (e.Key != System.Windows.Input.Key.Escape) return;
        if (System.Windows.Input.Keyboard.FocusedElement is System.Windows.Controls.TextBox) return;
        e.Handled = true;
        Close();
    }
}
