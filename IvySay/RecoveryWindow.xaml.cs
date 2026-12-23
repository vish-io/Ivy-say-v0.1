using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Input;
namespace IvySay;
public partial class RecoveryWindow : Window
{
    private readonly bool allowUnsafeCopy;
    public RecoveryWindow(string text, string explanation, bool allowUnsafeCopy = false, bool? mayHaveTyped = null)
    {
        this.allowUnsafeCopy = allowUnsafeCopy;
        InitializeComponent();

        // Escape closes every secondary window, the same way it closes a dialog. A window that
        // only closes from its own button is a window people try to dismiss with Escape and then
        // assume is stuck.
        PreviewKeyDown += EscapeCloses;
        ResultText.Text = text;
        TextDirection.Apply(ResultText, text);
        Explanation.Text = explanation;
        // "Nothing was typed" is only true when the failure happened before insertion started.
        // A partial insert is the other case, and claiming otherwise would make the app less
        // trustworthy at exactly the moment trust matters.
        bool typed = mayHaveTyped ?? explanation.Contains("already", StringComparison.OrdinalIgnoreCase);
        Promise.Text = typed
            ? "Some text may already be there. Check the app, then copy what is missing."
            : "Nothing was typed. Your words are here to copy.";
        CopyState.Text = "Not saved. This text stays in memory until replaced or Ivy Say exits.";
    }
    private void CopyText(object sender, RoutedEventArgs e)
    {
        if (!allowUnsafeCopy && InsertionGuard.HasUnsafeCharacters(ResultText.Text))
        {
            SetCopyState("This text contains unsafe control characters. Remove them before copying.");
            return;
        }
        if (string.IsNullOrEmpty(ResultText.Text)) { SetCopyState("There is nothing to copy."); return; }
        try
        {
            Clipboard.SetText(ResultText.Text);
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            SetCopyState("The clipboard is busy. Try Copy again, or select the text and press Ctrl+C.");
            return;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            SetCopyState("Couldn't copy. Your text is still here; try again or select it and press Ctrl+C.");
            return;
        }
        SetCopyState("Copied. Paste it where you need it.");
    }
    // WPF has no built-in live-region announcement: setting the text is not enough. Raising the
    // event on the TextBlock's own peer is what makes "Copied" reach a screen reader without
    // moving focus away from the window.
    private void SetCopyState(string message)
    {
        CopyState.Text = message;
        var peer = UIElementAutomationPeer.FromElement(CopyState) ?? UIElementAutomationPeer.CreatePeerForElement(CopyState);
        peer?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }
    private void DragHeader(object sender, MouseButtonEventArgs e) { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); }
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
