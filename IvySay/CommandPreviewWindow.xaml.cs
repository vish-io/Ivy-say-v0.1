using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace IvySay;

public sealed record CommandAcceptResult(bool Inserted, string? Message, bool KeepForRecovery = false);

// The decision surface for Ask Ivy. The model never gets to type into the user's document on its
// own: it produces a candidate here, and only Accept sends it to the same target checks the rest
// of insertion uses.
public partial class CommandPreviewWindow : Window
{
    private readonly string original;
    private readonly Func<string, Task<string>> regenerate;
    private readonly Func<string, Task<CommandAcceptResult>> accept;
    private readonly CancellationTokenSource closing = new();
    private readonly TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private string result;
    private string lastInstruction;
    private bool busy;
    private bool closeAllowed;
    private bool forceClose;

    public bool Accepted { get; private set; }
    public bool Discarded { get; private set; }
    public bool KeepForRecovery { get; private set; }
    public string? AcceptanceMessage { get; private set; }
    internal Task Completion => completion.Task;

    public CommandPreviewWindow(string original, string result, string instruction, string? appName, bool pressEnter,
        Func<string, Task<string>> regenerate, Func<string, Task<CommandAcceptResult>> accept)
    {
        InitializeComponent();
        this.original = original ?? "";
        this.result = result ?? "";
        this.regenerate = regenerate;
        this.accept = accept;
        lastInstruction = instruction;
        SubtitleText.Text = string.IsNullOrWhiteSpace(instruction)
            ? "Review the change before it touches your text."
            : "You asked: " + (instruction.Length > 80 ? instruction[..80] + "…" : instruction);
        TextDirection.Apply(SubtitleText, instruction);
        OriginalText.Text = this.original;
        TextDirection.Apply(OriginalText, this.original);
        string? appLabel = AppLabels.For(appName);
        AppLabel.Text = appLabel == null ? "" : "for " + appLabel;
        AppLabel.Visibility = AppLabel.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        EnterNote.Visibility = pressEnter ? Visibility.Visible : Visibility.Collapsed;
        TranslateLanguage.ItemsSource = CommandPresets.Languages;
        TranslateLanguage.SelectedIndex = 0;
        SetResult(this.result);
        PreviewKeyDown += (_, key) =>
        {
            if (key.Key == Key.Escape && !busy && Keyboard.FocusedElement is not ComboBox) { key.Handled = true; Discarded = true; Close(); }
            else if (key.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Control) != 0 && !busy) { key.Handled = true; Accept(this, new RoutedEventArgs()); }
        };
        Closed += (_, _) => { closing.Cancel(); completion.TrySetResult(); };
    }

    private void SetResult(string next)
    {
        result = next ?? "";
        UpdateDiff();
    }

    private void UpdateDiff()
    {
        DiffText.Inlines.Clear();
        bool highContrast = SystemParameters.HighContrast;
        var removed = highContrast ? SystemColors.WindowTextBrush : TryFindResource("StatusDanger") as Brush ?? Brushes.IndianRed;
        var added = highContrast ? SystemColors.WindowTextBrush : TryFindResource("leaf") as Brush ?? Brushes.ForestGreen;
        var normal = highContrast ? SystemColors.WindowTextBrush : TryFindResource("foreground") as Brush ?? Brushes.Black;
        foreach (var segment in CommandDiff.Build(original, result))
        {
            var run = new Run(segment.Text)
            {
                Foreground = segment.Kind switch
                {
                    CommandDiffKind.Removed => removed,
                    CommandDiffKind.Added => added,
                    _ => normal
                },
                TextDecorations = segment.Kind == CommandDiffKind.Removed ? TextDecorations.Strikethrough : null,
                FontWeight = segment.Kind == CommandDiffKind.Added ? FontWeights.SemiBold : FontWeights.Normal
            };
            AddRun(DiffText.Inlines, run);
        }
        if (DiffText.Inlines.Count == 0)
            DiffText.Inlines.Add(new Run("No change.") { Foreground = normal });
        TextDirection.Apply(DiffText, result);
    }

    private static void AddRun(InlineCollection inlines, Run run)
    {
        string[] lines = run.Text.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            if (i > 0) inlines.Add(new LineBreak());
            if (lines[i].Length == 0) continue;
            inlines.Add(new Run(lines[i])
            {
                Foreground = run.Foreground,
                TextDecorations = run.TextDecorations,
                FontWeight = run.FontWeight
            });
        }
    }

    private async void UsePreset(object sender, RoutedEventArgs e)
    {
        if (busy || sender is not Button { Tag: string id }) return;
        string? instruction = id == CommandPresets.Translate
            ? CommandPresets.Translation(TranslateLanguage.SelectedItem as string ?? "Spanish")
            : CommandPresets.Instruction(id);
        if (instruction == null) return;
        await RegenerateAsync(instruction);
    }

    private async void TryAgain(object sender, RoutedEventArgs e)
    {
        if (busy || string.IsNullOrWhiteSpace(lastInstruction)) return;
        await RegenerateAsync(lastInstruction);
    }

    private async Task RegenerateAsync(string instruction)
    {
        if (busy) return;
        busy = true;
        lastInstruction = instruction;
        SetBusy(true);
        Say("Asking Ivy for another version…");
        try
        {
            string next = await regenerate(instruction);
            if (closing.IsCancellationRequested) return;
            if (string.IsNullOrWhiteSpace(next))
            {
                Say("Ivy returned an empty result. Try a different tone.", problem: true);
                return;
            }
            if (InsertionGuard.HasUnsafeCharacters(next))
            {
                Say("That version contains characters Ivy Say will not type. Try a different tone.", problem: true);
                return;
            }
            SetResult(next);
            Say("A new version is ready. Accept it, or try a different tone.");
        }
        catch (OperationCanceledException) when (closing.IsCancellationRequested) { }
        catch
        {
            if (!closing.IsCancellationRequested)
                Say("Ivy couldn't finish that change. Check your connection and try again.", problem: true);
        }
        finally
        {
            if (!closing.IsCancellationRequested)
            {
                busy = false;
                SetBusy(false);
            }
        }
    }

    private async void Accept(object sender, RoutedEventArgs e)
    {
        if (busy) return;
        busy = true;
        KeepForRecovery = false;
        SetBusy(true);
        Say("Putting it back into your text…");
        Hide();
        CommandAcceptResult outcome;
        try { outcome = await accept(result); }
        catch (OperationCanceledException)
        {
            busy = false;
            if (closing.IsCancellationRequested) return;
            SetBusy(false);
            Show();
            Activate();
            Say("Accept was cancelled. Check the original field and try again.", problem: true);
            return;
        }
        catch { outcome = new(false, "The change could not be inserted. Check the original field and try again.", true); }
        if (closing.IsCancellationRequested) return;
        if (outcome.Inserted)
        {
            Accepted = true;
            AcceptanceMessage = outcome.Message;
            busy = false;
            closeAllowed = true;
            Close();
            return;
        }
        busy = false;
        KeepForRecovery = outcome.KeepForRecovery;
        AcceptanceMessage = outcome.Message;
        SetBusy(false);
        Show();
        Activate();
        Say(outcome.Message ?? "The change could not be inserted. Check the original field and try again.", problem: true);
    }

    private void Say(string text, bool problem = false)
    {
        StatusText.Text = text;
        StatusText.Foreground = SystemParameters.HighContrast
            ? SystemColors.WindowTextBrush
            : (problem ? TryFindResource("StatusDanger") : TryFindResource("mutedForeground")) as Brush ?? Brushes.Black;
    }

    private void SetBusy(bool value)
    {
        AcceptButton.IsEnabled = !value;
        RetryButton.IsEnabled = !value;
        DiscardButton.IsEnabled = !value;
        CloseButton.IsEnabled = !value;
        PresetPanel.IsEnabled = !value;
        TranslateLanguage.IsEnabled = !value;
    }

    internal void ForceClose()
    {
        // A session token can be cancelled while Accept is mid-insert. Keep the candidate for
        // recovery rather than reporting a clean discard when text may already have landed.
        if (busy && !Accepted) KeepForRecovery = true;
        forceClose = true;
        closeAllowed = true;
        try { Close(); }
        catch (InvalidOperationException) { /* The window never reached Show; nothing to close. */ }
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (busy && !closeAllowed) { e.Cancel = true; return; }
        if (!Accepted && !forceClose) Discarded = true;
        base.OnClosing(e);
    }

    private void Discard(object sender, RoutedEventArgs e) { if (!busy) { Discarded = true; Close(); } }
    private void DragHeader(object sender, MouseButtonEventArgs e) { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); }
}
