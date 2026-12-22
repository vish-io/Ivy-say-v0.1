using System.IO;
using System.Windows;
using System.Windows.Input;
using NAudio.Wave;

namespace IvySay;
public partial class ReviewWindow : Window
{
    private readonly Func<string, CancellationToken, Task<string?>>? insert;
    private readonly CancellationTokenSource closing = new();
    private byte[]? audio;
    private WaveOutEvent? player;
    private WaveFileReader? reader;
    private bool inserting;
    private readonly FrameworkElement? anchor;
    public ReviewWindow(string draft, string transcript, string explanation, byte[]? wav, Func<string, CancellationToken, Task<string?>>? insert, bool editBased = false, FrameworkElement? anchor = null)
    {
        InitializeComponent();
        this.anchor = anchor;
        PeekPlacement.Attach(this, anchor);
        // Escape closes, the way it closes every other window here. Review is a decision, and
        // dismissing a decision without acting on it is a valid choice: nothing is inserted.
        PreviewKeyDown += (_, key) => { if (key.Key == Key.Escape && !Draft.IsKeyboardFocusWithin) { key.Handled = true; Close(); } };
        Draft.Text = draft; Transcript.Text = transcript; Explanation.Text = explanation;
        TextDirection.Apply(Draft, draft);
        TextDirection.Apply(Transcript, transcript);
        // Ctrl+Enter inserts, the way the design shows it: the keyboard route to the one action
        // this window exists for, without having to tab to it.
        PreviewKeyDown += (_, key) =>
        {
            if (key.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
            {
                key.Handled = true;
                Insert(this, new RoutedEventArgs());
            }
        };
        // A sentence whose meaning changed is why this window exists at all; say so at the top,
        // in words, and keep the draft readable underneath. The words come from the caller's
        // explanation, never invented here.
        if (!string.IsNullOrWhiteSpace(explanation) && explanation.Contains("meaning", StringComparison.OrdinalIgnoreCase))
        {
            RiskBanner.Visibility = Visibility.Visible;
            RiskHeadline.Text = "A word changed meaning";
            RiskDetail.Text = "Nothing is typed until you choose Insert.";
        }
        audio = wav; this.insert = insert;
        PlayButton.IsEnabled = wav != null;
        if (wav == null) AudioNote.Text = PlaybackPrivacy.UnavailableMessage;
        InsertButton.IsEnabled = insert != null;
        if (insert == null)
        {
            // A terminal or other copy-only target has no Insert decision. Make Copy the one
            // filled action and keep the rest of the card out of its way.
            InsertButton.Visibility = Visibility.Collapsed;
            InsertButton.IsDefault = false;
            CopyButton.Style = (Style)FindResource("PrimaryButton");
            CopyButton.IsDefault = true;
            ShortcutHint.Text = "Enter copies · Esc dismisses";
            Explanation.Text += " Insert is unavailable for this target; review and copy instead.";
        }
        Draft.TextChanged += (_, _) => { if (DiffExpander.IsExpanded) UpdateDiff(); };
        if (editBased)
        {
            // Edit mode exists so the user can see exactly what changed; lead with that.
            EditBadge.Text = "EDIT MODE";
            EditBadge.Visibility = Visibility.Visible;
            DiffExpander.IsExpanded = true;
            DiffExpander.Header = "Every change made to your words";
        }
        Loaded += (_, _) =>
        {
            // A peek should fit above the pill even on a short display, and its primary action
            // should already have focus so Enter is enough.
            MaxHeight = Math.Max(320, SystemParameters.WorkArea.Height - 48);
            if (editBased) ShowDetails(true);
            // Review is a peek, not a modal interruption: it rises into place on the same short
            // curve as the other dialogs while focus is already on the action.
            Lively.Dialog(ReviewSurface);
            if (insert != null) InsertButton.Focus(); else CopyButton.Focus();
        };
        Closed += (_, _) => { closing.Cancel(); StopPlayback(); audio = null; closing.Dispose(); };
    }
    private void RefreshDiff(object sender, RoutedEventArgs e) => UpdateDiff();

    private void ToggleDetails(object sender, RoutedEventArgs e) => ShowDetails(DetailsPanel.Visibility != Visibility.Visible);

    private void ShowDetails(bool show)
    {
        DetailsPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        DetailsButton.Content = show ? "Hide details" : "Details";
        DetailsButton.ToolTip = show ? "Hide audio, the words heard and changes" : "Show audio, the words heard and changes";
        UpdateLayout();
        PeekPlacement.Place(this, anchor);
    }

    // B9 in the design: when the cleanup changed what a sentence means, the two versions are the
    // choice, and "keep mine" is a real answer — it puts the words back exactly as they were heard,
    // so the user is never forced to accept a rewrite to escape a warning.
    private void KeepMine(object sender, RoutedEventArgs e)
    {
        if (Transcript.Text.Length == 0) return;
        Draft.Text = Transcript.Text;
        TextDirection.Apply(Draft, Draft.Text);
        Draft.SelectionStart = Draft.Text.Length;
        Explanation.Text = "Your own words are in the box. Insert types them unchanged.";
        HeardLabel.Text = "What was heard · this is what will be typed";
        RiskBanner.Visibility = Visibility.Collapsed;
    }

    private void UseCleaned(object sender, RoutedEventArgs e)
    {
        RiskBanner.Visibility = Visibility.Collapsed;
        RiskDetail.Text = "The cleaned version is in the box. Insert types it.";
        HeardLabel.Text = "What was heard";
    }
    private void UpdateDiff()
    {
        var (removed, added) = ReviewDifference.Compare(Transcript.Text, Draft.Text);
        Removed.Text = removed.Length == 0 ? "(none)" : removed;
        Added.Text = added.Length == 0 ? "(none)" : added;
    }
    private async void Insert(object sender, RoutedEventArgs e)
    {
        if (inserting || insert == null || string.IsNullOrWhiteSpace(Draft.Text)) return;
        if (InsertionGuard.HasUnsafeCharacters(Draft.Text)) { Explanation.Text = "Remove unsafe control characters before inserting."; return; }
        inserting = true; InsertButton.IsEnabled = false; Draft.IsReadOnly = true;
        CancellationToken token = closing.Token;
        Explanation.Text = "Click the original text field within 15 seconds. Ivy Say will only send once to that field; close this window to cancel.";
        try
        {
            string? error = await insert(Draft.Text, token);
            if (token.IsCancellationRequested) return;
            if (error == null) { Close(); return; }
            Explanation.Text = error;
            // The caller may have partially sent text. Never allow a second automatic insertion.
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch { if (!token.IsCancellationRequested) Explanation.Text = "Insertion could not be confirmed. Check the target before copying; some text may already be present."; }
        finally { if (!token.IsCancellationRequested) { Draft.IsReadOnly = false; inserting = false; } }
    }
    private void CopyText(object sender, RoutedEventArgs e)
    {
        if (InsertionGuard.HasUnsafeCharacters(Draft.Text)) { Explanation.Text = "Remove unsafe control characters before copying."; return; }
        try { if (!string.IsNullOrEmpty(Draft.Text)) Clipboard.SetText(Draft.Text); }
        catch (System.Runtime.InteropServices.ExternalException) { Explanation.Text = "The clipboard is busy. Please try again."; }
    }
    private void PlayAudio(object sender, RoutedEventArgs e) { StopPlayback(); if (audio == null) return; try { reader = new WaveFileReader(new MemoryStream(audio, false)); player = new WaveOutEvent(); player.Init(reader); player.Play(); } catch { StopPlayback(); Explanation.Text = "Could not play the captured audio."; } }
    private void StopAudio(object sender, RoutedEventArgs e) => StopPlayback();
    private void StopPlayback() { player?.Stop(); player?.Dispose(); player = null; reader?.Dispose(); reader = null; }
    private void DragHeader(object sender, MouseButtonEventArgs e) { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); }
    private void CloseWindow(object sender, RoutedEventArgs e) => Close();
}
