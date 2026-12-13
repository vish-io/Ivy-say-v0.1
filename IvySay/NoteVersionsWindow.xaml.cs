using System.Windows;
using System.Windows.Controls;

namespace IvySay;

// Version history for one note. Read-mostly: the only action is restoring, and restoring is safe
// because the text being replaced is saved as a version first.
public partial class NoteVersionsWindow : Window
{
    private sealed record Row(NoteVersion Version, string Label);
    private readonly Action<string> restore;

    internal NoteVersionsWindow(Note note, IReadOnlyList<NoteVersion> versions, Action<string> restore)
    {
        InitializeComponent();

        // Escape closes every secondary window, the same way it closes a dialog. A window that
        // only closes from its own button is a window people try to dismiss with Escape and then
        // assume is stuck.
        PreviewKeyDown += EscapeCloses;
        this.restore = restore;
        VersionList.ItemsSource = versions.Select(v => new Row(v, v.SavedUtc.ToLocalTime().ToString("g"))).ToList();
        Hint.Text = $"\u201c{(note.Title.Length > 0 ? note.Title : "Untitled")}\u201d · {versions.Count} earlier version{(versions.Count == 1 ? "" : "s")}. One version is kept each time a note is saved over, so restoring loses nothing.";
    }

    private void VersionSelected(object sender, SelectionChangedEventArgs e)
    {
        var row = VersionList.SelectedItem as Row;
        Preview.Text = row?.Version.Body ?? "";
        RestoreButton.IsEnabled = row != null;
    }

    private void Restore(object sender, RoutedEventArgs e)
    {
        if (VersionList.SelectedItem is not Row row) return;
        if (IvyDialog.Show("Replace the note's current text with this version? The current text is kept as a version.", "Ivy Say · Notes", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        restore(row.Version.Body);
        DialogResult = true;
    }

    private void CloseWindow(object sender, RoutedEventArgs e) => Close();

    private void EscapeCloses(object sender, System.Windows.Input.KeyEventArgs e)
    {
        // Not while somebody is typing a shortcut or editing text with a real Escape meaning.
        if (e.Key != System.Windows.Input.Key.Escape) return;
        if (System.Windows.Input.Keyboard.FocusedElement is System.Windows.Controls.TextBox) return;
        e.Handled = true;
        Close();
    }
}
