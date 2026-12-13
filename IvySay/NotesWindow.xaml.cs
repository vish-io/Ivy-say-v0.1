using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Threading;

namespace IvySay;

// Notes, with every step that used to need a decision removed.
//
// What a new user has to do: press the shortcut. That is the whole first-run. The folder exists
// already (NotesStore creates it), the note is titled for them, and the text saves itself.
public partial class NotesWindow : Window
{
    private sealed record Row(Note Note, string Title, string Preview, System.Windows.Visibility PinGlyph);

    private readonly DispatcherTimer autoSave = new() { Interval = TimeSpan.FromMilliseconds(1200) };
    private Note? current;
    private bool loading;
    private bool dirty;
    private IReadOnlyList<Note> all = Array.Empty<Note>();
    // Trash is a view of the same window, not a second window: deleted notes are notes, and
    // making somebody learn a new surface to get one back is how "Trash" stayed invisible.
    private bool showingTrash;

    // Session hooks the pill window wires in. Null in design-time or when the app cannot record.
    internal Func<Task>? StartDictation { get; set; }
    // The host decides where snippets are stored and what the limits mean; this window only
    // reports which notes the user asked for.
    internal Func<IReadOnlyList<Note>, Task>? SnippetDraftRequested { get; set; }

    public NotesWindow()
    {
        InitializeComponent();
        autoSave.Tick += async (_, _) => await SaveCurrentAsync();
        Loaded += async (_, _) => { await ReloadAsync(); FocusSearchOrFirst(); };
        PreviewKeyDown += OnKeyDown;
        Closed += (_, _) => { autoSave.Stop(); NoteList.ItemsSource = null; };
        try { FolderHint.Text = "Saved in " + NotesStore.DefaultFolder; } catch { FolderHint.Text = "Saved in your Documents folder"; }
    }

    // Opening Notes on an empty folder used to create a note immediately, which meant a first
    // visit started by putting the caret in a blank document with no explanation. It now opens on
    // the empty state, which tells you what this window is for, and creating a note is one click
    // or one keystroke away.
    private void FocusSearchOrFirst()
    {
        if (all.Count == 0)
        {
            EmptyTitle.Text = "No notes yet";
            EmptyHint.Text = "Press New note, or just start typing a title.";
            EmptyState.Visibility = Visibility.Visible;
            SearchBox.Focus();
            return;
        }
        NoteList.Focus();
        if (NoteList.SelectedItem == null) NoteList.SelectedIndex = 0;
    }

    private async Task ReloadAsync(Guid? select = null)
    {
        loading = true;
        try
        {
            all = showingTrash ? NotesStore.Trash(null) : NotesStore.List(null);
            ApplyFilter();
            var target = select ?? current?.Id ?? all.FirstOrDefault()?.Id;
            if (target is { } id)
            {
                var note = all.FirstOrDefault(n => n.Id == id);
                if (note != null) Show(note);
                else Show(_blank());
            }
            else Show(_blank());
            SaveState.Text = showingTrash
                ? all.Count == 0 ? "Nothing in Trash." : $"{all.Count} deleted note{(all.Count == 1 ? "" : "s")}"
                : all.Count == 0 ? "No notes yet." : $"{all.Count} note{(all.Count == 1 ? "" : "s")}";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            SaveState.Text = "Can't read the notes folder. Nothing is lost; check Documents.";
        }
        finally { loading = false; }
    }

    private void ApplyFilter()
    {
        string query = SearchBox.Text;
        var matches = NotesStore.Search(all, query);
        NoteList.ItemsSource = matches.Select(n => new Row(
            n,
            n.Title.Length > 0 ? n.Title : "Untitled",
            FirstLine(n.Body),
            n.Pinned ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed)).ToList();
        // New rows rise a few pixels as they arrive. It is 200 ms and it only runs on a real
        // change, never on every keystroke of a search, so typing stays instant.
        if (Lively.MotionAllowed && NoteList.Items.Count > 0)
        {
            NoteList.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0.55, 1, TimeSpan.FromMilliseconds(180)));
        }
        ListStatus.Text = query.Length == 0
            ? matches.Count == 0 ? "No notes yet — press New note." : ""
            : matches.Count == 0 ? (showingTrash ? "Nothing in Trash matches that." : $"No notes match \u201c{query}\u201d.") : $"{matches.Count} matching";
        NoteList.Visibility = matches.Count == 0 && query.Length > 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private static string FirstLine(string body)
    {
        string line = body.ReplaceLineEndings("\n").Split('\n').FirstOrDefault(l => l.Trim().Length > 0)?.Trim() ?? "";
        return line.Length > 70 ? line[..70] + "…" : line;
    }

    private static Note _blank() => new() { Id = Guid.NewGuid(), CreatedUtc = DateTimeOffset.UtcNow, ModifiedUtc = DateTimeOffset.UtcNow };

    private void Show(Note note)
    {
        current = note;
        loading = true;
        TitleBox.Text = note.Title;
        BodyBox.Text = note.Body;
        PinButton.Content = note.Pinned ? "Unpin" : "Pin";
        SaveState.Text = note.ModifiedUtc == default ? "New note" : "Saved " + note.ModifiedUtc.ToLocalTime().ToString("t");
        EmptyState.Visibility = Visibility.Collapsed;
        loading = false;
        dirty = false;
        // A different note fades in for a moment rather than appearing instantly. Done here, not
        // on every keystroke, so it never interferes with typing.
        if (Lively.MotionAllowed) BodyBox.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0.6, 1, TimeSpan.FromMilliseconds(160)));
        var match = (NoteList.ItemsSource as IEnumerable<Row>)?.FirstOrDefault(r => r.Note.Id == note.Id);
        if (match != null) NoteList.SelectedItem = match;
    }

    private void NewNote(object sender, RoutedEventArgs e)
    {
        var note = _blank();
        all = all.Append(note).ToList();
        Show(note);
        SearchBox.Text = "";
        ApplyFilter();
        TitleBox.Focus();
    }

    private void SearchChanged(object sender, TextChangedEventArgs e) => ApplyFilter();

    private void NoteSelected(object sender, SelectionChangedEventArgs e)
    {
        if (loading || NoteList.SelectedItem is not Row row) return;
        _ = SaveCurrentAsync();
        Show(row.Note);
    }

    // Typing pauses; the note saves. There is no Save button anywhere in this window on purpose.
    private void BodyChanged(object sender, TextChangedEventArgs e)
    {
        if (loading || current == null) return;
        dirty = true;
        SaveState.Text = "Saving…";
        autoSave.Stop();
        autoSave.Start();
        // An automatic title updates while the note is still unnamed, exactly as Wisp does, and
        // stops the moment the user types a title of their own.
        if (!current.TitleSetByUser)
        {
            string automatic = NotesStore.AutomaticTitle(BodyBox.Text);
            if (automatic.Length > 0 && automatic != current.Title && TitleBox.Text != automatic)
            {
                loading = true;
                TitleBox.Text = automatic;
                current.Title = automatic;
                loading = false;
            }
        }
    }

    private void TitleChanged(object sender, TextChangedEventArgs e)
    {
        if (loading || current == null) return;
        dirty = true;
        current.Title = TitleBox.Text;
        // Any edit to the title field is the user choosing a name, including clearing it.
        current.TitleSetByUser = true;
        SaveState.Text = "Saving…";
        autoSave.Stop();
        autoSave.Start();
    }

    private async Task SaveCurrentAsync()
    {
        autoSave.Stop();
        // A note being read in Trash must never be written back into the live folder.
        if (showingTrash) return;
        if (!dirty || current == null) return;
        try
        {
            current.Body = BodyBox.Text;
            var saved = await NotesStore.SaveAsync(null, current, CancellationToken.None);
            // Empty notes are not worth keeping, and an empty note in a list is a mystery later.
            if (string.IsNullOrWhiteSpace(saved.Body) && saved.Title.Length == 0)
            {
                await NotesStore.DeleteAsync(null, saved.Id, CancellationToken.None);
                SaveState.Text = "Empty note discarded";
                dirty = false;
                return;
            }
            current = saved;
            dirty = false;
            SaveState.Text = "Saved " + saved.ModifiedUtc.ToLocalTime().ToString("t");
            var existing = all.FirstOrDefault(n => n.Id == saved.Id);
            if (existing != null) { existing.Title = saved.Title; existing.Body = saved.Body; existing.ModifiedUtc = saved.ModifiedUtc; }
            ApplyFilter();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SaveState.Text = "Couldn't save. Your text is still here; use Copy to keep it.";
        }
    }

    private void TogglePin(object sender, RoutedEventArgs e)
    {
        if (current == null) return;
        current.Pinned = !current.Pinned;
        PinButton.Content = current.Pinned ? "Unpin" : "Pin";
        dirty = true;
        _ = SaveCurrentAsync();
    }

    private void CopyNote(object sender, RoutedEventArgs e)
    {
        string text = BodyBox.Text.Trim();
        if (text.Length == 0) { SaveState.Text = "There's nothing to copy yet."; return; }
        try { Clipboard.SetText(text); SaveState.Text = "Copied to clipboard"; }
        catch { SaveState.Text = "Couldn't copy. Select the text and press Ctrl+C."; }
    }

    private async void ToggleTrash(object sender, RoutedEventArgs e)
    {
        showingTrash = !showingTrash;
        if (showingTrash) await SaveCurrentAsync();
        TrashButton.Content = showingTrash ? "Back" : "Trash";
        AutomationProperties.SetName(TrashButton, showingTrash ? "Back to your notes" : "Show deleted notes");
        LiveActions.Visibility = showingTrash ? Visibility.Collapsed : Visibility.Visible;
        TrashActions.Visibility = showingTrash ? Visibility.Visible : Visibility.Collapsed;
        BodyBox.IsReadOnly = showingTrash;
        await ReloadAsync();
    }

    // Puts the note back where it was, keeping its id, so its pin and its earlier copies return
    // with it. If a live note already holds that id, the restore becomes a second note rather
    // than overwriting something the user has been reading.
    private async void RestoreNote(object sender, RoutedEventArgs e)
    {
        if (NoteList.SelectedItem is not Row row) return;
        var restored = await NotesStore.RestoreAsync(null, row.Note, CancellationToken.None);
        if (restored == null) { SaveState.Text = "That note couldn't be put back. It may already be gone."; return; }
        showingTrash = false;
        TrashButton.Content = "Trash";
        LiveActions.Visibility = Visibility.Visible;
        TrashActions.Visibility = Visibility.Collapsed;
        BodyBox.IsReadOnly = false;
        await ReloadAsync(restored.Id);
        SaveState.Text = "Put back.";
    }

    private async void EmptyTrash(object sender, RoutedEventArgs e)
    {
        int count = NotesStore.Trash(null).Count;
        if (count == 0) { SaveState.Text = "Trash is empty."; return; }
        if (IvyDialog.Show($"Delete {count} note{(count == 1 ? "" : "s")} for good? This can't be undone.", "Ivy Say · Trash", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        NotesStore.EmptyTrash(null);
        await ReloadAsync();
        SaveState.Text = "Trash is empty.";
    }

    private async void DeleteNote(object sender, RoutedEventArgs e)
    {
        if (current == null) return;
        if (IvyDialog.Show("Move this note to Trash? You can bring it back.", "Ivy Say · Notes", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        await NotesStore.DeleteAsync(null, current.Id, CancellationToken.None);
        dirty = false;
        current = null;
        await ReloadAsync();
        if (all.Count == 0)
        {
            EmptyTitle.Text = "No notes yet";
            EmptyHint.Text = "That was the last one. Press New note to start again.";
            EmptyState.Visibility = Visibility.Visible;
        }
    }

    private void ShowVersions(object sender, RoutedEventArgs e)
    {
        if (current == null) return;
        var versions = NotesStore.Versions(null, current.Id);
        if (versions.Count == 0) { IvyDialog.Show("No earlier versions yet. One is kept each time you edit it.", "Ivy Say · Notes"); return; }
        new NoteVersionsWindow(current, versions, restore: body =>
        {
            BodyBox.Text = body;
            dirty = true;
            _ = SaveCurrentAsync();
        }).ShowDialog();
    }

    // "Make snippets…" is the whole point of the snippet work: it is reachable from the notes the
    // user already wrote, instead of requiring them to learn a settings syntax first.
    private void MakeSnippets(object sender, RoutedEventArgs e)
    {
        // Selection is a preference, not a filter: the dialog shows every note so the user can
        // pick several at once, which is the whole point of doing this in bulk. The open note is
        // simply first and ticked.
        var selected = NoteList.SelectedItem as Row ?? (current != null ? new Row(current, current.Title, "", Visibility.Collapsed) : null);
        var ordered = all.OrderByDescending(n => n.Id == selected?.Note.Id).ToArray();
        var notes = ordered.Length > 0 ? ordered : all.ToArray();
        if (notes.Length == 0) { IvyDialog.Show("Write a note first, then you can turn it into a phrase.", "Ivy Say · Phrases"); return; }
        // The draft dialog is owned by the window that can save snippets; this window only asks.
        _ = OpenSnippetDialogAsync(notes);
    }

    private async void DictateNote(object sender, RoutedEventArgs e)
    {
        if (StartDictation == null) { SaveState.Text = "Dictation isn't available here."; return; }
        BodyBox.Focus();
        try { await StartDictation(); }
        catch { SaveState.Text = "Dictation didn't start. Check Settings."; }
    }

    private async Task OpenSnippetDialogAsync(IReadOnlyList<Note> notes)
    {
        if (SnippetDraftRequested == null) return;
        try { await SnippetDraftRequested(notes); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { SaveState.Text = "Couldn't open the phrase window."; }
    }

    private async void OnKeyDown(object sender, KeyEventArgs e)
    {
        bool control = Keyboard.Modifiers == ModifierKeys.Control;
        if (control && e.Key == Key.N) { NewNote(this, new RoutedEventArgs()); e.Handled = true; return; }
        if (control && e.Key == Key.F) { SearchBox.Focus(); SearchBox.SelectAll(); e.Handled = true; return; }
        if (control && e.Key == Key.S) { dirty = true; await SaveCurrentAsync(); e.Handled = true; return; }
        if (control && e.Key == Key.W) { Close(); e.Handled = true; return; }
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            // Escape backs out one step at a time: out of Trash first, then out of the window.
            if (showingTrash) { ToggleTrash(this, new RoutedEventArgs()); return; }
            if (!SearchBox.IsKeyboardFocusWithin) Close();
            else { SearchBox.Text = ""; BodyBox.Focus(); }
            return;
        }
        // The list is navigable the way Wisp's is: j/k or the arrows, Enter to open, c to create.
        if (NoteList.IsKeyboardFocusWithin)
        {
            if (e.Key == Key.J || e.Key == Key.Down) { Move(1); e.Handled = true; }
            else if (e.Key == Key.K || e.Key == Key.Up) { Move(-1); e.Handled = true; }
            else if (e.Key == Key.C) { NewNote(this, new RoutedEventArgs()); e.Handled = true; }
            else if (e.Key == Key.Enter) { BodyBox.Focus(); e.Handled = true; }
            else if (e.Key == Key.Delete) { DeleteNote(this, new RoutedEventArgs()); e.Handled = true; }
        }
    }

    private void Move(int delta)
    {
        if (NoteList.Items.Count == 0) return;
        int index = Math.Clamp(NoteList.SelectedIndex + delta, 0, NoteList.Items.Count - 1);
        NoteList.SelectedIndex = index;
        NoteList.ScrollIntoView(NoteList.SelectedItem);
    }

    // Dictation completion arrives here. The caret position is used, so a note can be dictated
    // into the middle of a sentence, and the note is saved immediately rather than waiting for
    // the autosave pause: losing a dictated paragraph to a crash would be the worst outcome here.
    internal void InsertDictation(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        int caret = BodyBox.CaretIndex;
        string body = BodyBox.Text;
        if (caret < 0 || caret > body.Length) caret = body.Length;
        // A space before the insertion unless we are at the start or after whitespace, so spoken
        // sentences do not run into existing words.
        string prefix = caret > 0 && !char.IsWhiteSpace(body[caret - 1]) ? " " : "";
        BodyBox.Text = body.Insert(caret, prefix + text);
        BodyBox.CaretIndex = caret + prefix.Length + text.Length;
        dirty = true;
        _ = SaveCurrentAsync();
        // Focus is deliberately not stolen here. The text arrives while the user may be looking at
        // whatever they were reading; pulling the window forward at that moment would interrupt
        // them. The note is already saved, and the window is there when they return to it.
    }

    internal void FocusNoteBody() => BodyBox.Focus();

    // Called when the user arrives from Settings → My words → "Make snippets from a note…":
    // they asked for snippets, so open that dialog rather than making them find the button.
    internal void PromptSnippets()
    {
        if (all.Count == 0) { NewNote(this, new RoutedEventArgs()); SaveState.Text = "Write or dictate a note, then press Make a phrase."; return; }
        MakeSnippets(this, new RoutedEventArgs());
    }

    private void CloseWindow(object sender, RoutedEventArgs e) => Close();
}
