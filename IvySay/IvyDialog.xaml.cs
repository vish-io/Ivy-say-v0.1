using System.Windows;

namespace IvySay;

// Modal, conservative confirmations: closing, Escape and Enter on a Yes/No
// prompt all choose No unless the user explicitly chooses Yes.
public partial class IvyDialog : Window
{
    private MessageBoxResult result;
    private IvyDialog(string text, string caption, MessageBoxButton buttons, MessageBoxImage image)
    {
        InitializeComponent();
        Heading.Text = caption;
        Title = caption;
        Message.Text = text;
        bool confirm = buttons == MessageBoxButton.YesNo;
        result = confirm ? MessageBoxResult.No : MessageBoxResult.OK;
        NoButton.Visibility = YesButton.Visibility = confirm ? Visibility.Visible : Visibility.Collapsed;
        OkButton.Visibility = confirm ? Visibility.Collapsed : Visibility.Visible;
        NoButton.IsDefault = NoButton.IsCancel = confirm;
        OkButton.IsDefault = OkButton.IsCancel = !confirm;
        // Shape first: a failure is a knot even for someone who cannot tell lime from rose.
        if (image == MessageBoxImage.Warning || image == MessageBoxImage.Error)
        {
            Severity.Text = image == MessageBoxImage.Error ? "Please check" : "Important";
            Severity.Visibility = Visibility.Visible;
            Bud.State = IvyBudView.BudState.Knot;
            Bud.Growth = 1;
        }
        Loaded += (_, _) => { Lively.Dialog(Surface); if (confirm) NoButton.Focus(); else OkButton.Focus(); };
    }
    public static MessageBoxResult Show(string message, string caption, MessageBoxButton buttons = MessageBoxButton.OK, MessageBoxImage image = MessageBoxImage.None)
    {
        if (buttons != MessageBoxButton.OK && buttons != MessageBoxButton.YesNo) throw new ArgumentOutOfRangeException(nameof(buttons));
        var owner = Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsVisible && w.IsActive)
                    ?? (Application.Current?.MainWindow is { IsVisible: true } main ? main : null);
        var dialog = new IvyDialog(message, caption, buttons, image);
        if (owner != null) { dialog.Owner = owner; dialog.Topmost = owner.Topmost; dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner; }
        else dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        dialog.ShowDialog();
        return dialog.result;
    }
    public static MessageBoxResult ConfirmDiscardForNewRecording()
    {
        var dialog = new IvyDialog("Starting a new recording requires discarding the recording waiting to retry. If you discard it, return to your text box and press the shortcut again.",
            "Discard waiting recording?", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        dialog.YesButton.Content = "Discard recording";
        dialog.NoButton.Content = "Keep recording";
        var owner = Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsVisible && w.IsActive)
                    ?? (Application.Current?.MainWindow is { IsVisible: true } main ? main : null);
        if (owner != null) { dialog.Owner = owner; dialog.Topmost = owner.Topmost; dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner; }
        else dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        dialog.ShowDialog();
        return dialog.result;
    }

    public static MessageBoxResult ConfirmDiscardRecovery(bool quitting)
    {
        var dialog = new IvyDialog(quitting
            ? "Recoverable text or audio is held only in memory. Quitting discards it; you can keep working to review or copy it first."
            : "Recoverable text is still held in memory. Starting another attempt may replace it. Review or copy it first, or discard it explicitly.",
            quitting ? "Quit and discard recovery?" : "Discard recoverable text?", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        dialog.YesButton.Content = quitting ? "Quit and discard" : "Discard text";
        dialog.NoButton.Content = "Keep working";
        var owner = Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsVisible && w.IsActive)
                    ?? (Application.Current?.MainWindow is { IsVisible: true } main ? main : null);
        if (owner != null) { dialog.Owner = owner; dialog.Topmost = owner.Topmost; dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner; }
        else dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        dialog.ShowDialog();
        return dialog.result;
    }

    // Yes retries, No keeps editing, OK explicitly discards. Escape always keeps editing.
    public static MessageBoxResult ConfirmUnsavedNote()
    {
        var dialog = new IvyDialog("Your latest changes are not saved. Retry saving, keep editing, or discard those changes.",
            "Note not saved", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        dialog.YesButton.Content = "Retry save";
        dialog.NoButton.Content = "Keep editing";
        dialog.OkButton.Content = "Discard changes";
        dialog.OkButton.Visibility = Visibility.Visible;
        var owner = Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsVisible && w.IsActive);
        if (owner != null) { dialog.Owner = owner; dialog.Topmost = owner.Topmost; dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner; }
        else dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        dialog.ShowDialog();
        return dialog.result;
    }

    // This offer reuses the existing dialog and preserves its conservative close behavior.
    private static IvyDialog CreatePreRollOffer(bool keeperReady)
    {
        string text = "Ivy Say can hold the last half-second of microphone audio in memory, so the first sound is not clipped when you press the key. It is never saved, and it is only used when you dictate. The microphone is already kept ready for instant start.";
        if (!keeperReady) text += "\n\nKeep Microphone Ready is currently off. Pre-roll will be unavailable until you turn it on in Settings; Ivy Say will not turn it on for you.";
        text += "\n\nYou can turn pre-roll off in Settings.";
        var dialog = new IvyDialog(text, "Keep the first word?", MessageBoxButton.YesNo, MessageBoxImage.None);
        dialog.result = MessageBoxResult.No;
        dialog.YesButton.Content = "Turn on pre-roll";
        dialog.NoButton.Content = "Not now";
        dialog.OkButton.Content = "Don’t ask again";
        dialog.OkButton.Visibility = Visibility.Visible;
        dialog.Actions.Children.Remove(dialog.YesButton);
        dialog.Actions.Children.Insert(0, dialog.YesButton);
        dialog.YesButton.Margin = new Thickness(0, 0, 8, 0);
        return dialog;
    }
    public static MessageBoxResult ShowPreRollOffer(bool keeperReady)
    {
        var dialog = CreatePreRollOffer(keeperReady);
        var owner = Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsVisible && w.IsActive);
        if (owner != null) { dialog.Owner = owner; dialog.Topmost = owner.Topmost; dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner; }
        else dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        dialog.ShowDialog();
        return dialog.result;
    }
    private void CloseClicked(object sender, RoutedEventArgs e) => Close();
    private void NoClicked(object sender, RoutedEventArgs e) { result = MessageBoxResult.No; Close(); }
    private void YesClicked(object sender, RoutedEventArgs e) { result = MessageBoxResult.Yes; Close(); }
    private void OkClicked(object sender, RoutedEventArgs e) { result = MessageBoxResult.OK; Close(); }
}
