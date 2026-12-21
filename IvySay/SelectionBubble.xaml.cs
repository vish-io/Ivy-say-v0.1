using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

namespace IvySay;

// A deliberately non-activating window. Activating it would take focus from the text field the
// user just selected, which is exactly the state Ask Ivy needs to preserve.
public partial class SelectionBubble : Window
{
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const int WM_MOUSEACTIVATE = 0x0021;
    private const int MA_NOACTIVATE = 3;
    private const uint SWP_NOSIZE = 0x0001, SWP_NOACTIVATE = 0x0010, SWP_SHOWWINDOW = 0x0040;
    private static readonly IntPtr HWND_TOPMOST = new(-1);

    private readonly Action asked;
    private readonly Action? dismissed;
    private IntPtr handle;

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);

    internal SelectionBubble(Action asked, Action? dismissed = null)
    {
        InitializeComponent();
        this.asked = asked;
        this.dismissed = dismissed;
        Opacity = 0;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        handle = new WindowInteropHelper(this).Handle;
        int style = GetWindowLong(handle, GWL_EXSTYLE);
        SetWindowLong(handle, GWL_EXSTYLE, style | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
        HwndSource.FromHwnd(handle)?.AddHook(KeepFocus);
    }

    internal void ShowAt(CommandSelection.SelectionPreview selection, string shortcut)
    {
        ShortcutHint.Text = string.IsNullOrWhiteSpace(shortcut) ? "Rewrite or translate" : shortcut;
        AskButton.ToolTip = "Ask Ivy to rewrite the selected text (" + ShortcutHint.Text + ")";
        if (!IsVisible) { Opacity = 0; Show(); }
        UpdateLayout();
        if (handle == IntPtr.Zero) handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero) return;
        double scale = Math.Max(1d, GetDpiForWindow(handle)) / 96d;
        int width = (int)Math.Ceiling(ActualWidth * scale);
        int height = (int)Math.Ceiling(ActualHeight * scale);
        // A short selection has a useful midpoint; a long paragraph should not put the bubble in
        // the middle of the screen. Both are anchored to the bottom edge the user just selected.
        double anchorX = Math.Min(selection.Left + 90, (selection.Left + selection.Right) / 2);
        double anchorY = selection.Bottom + 8;
        var screen = Forms.Screen.FromPoint(new System.Drawing.Point((int)anchorX, (int)anchorY));
        var area = screen.WorkingArea;
        if (anchorX + width > area.Right - 8) anchorX = area.Right - width - 8;
        if (anchorX < area.Left + 8) anchorX = area.Left + 8;
        if (anchorY + height > area.Bottom - 8) anchorY = selection.Top - height - 8;
        if (anchorY < area.Top + 8) anchorY = area.Top + 8;
        SetWindowPos(handle, HWND_TOPMOST, (int)anchorX, (int)anchorY, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
        Opacity = 1;
    }

    private IntPtr KeepFocus(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message != WM_MOUSEACTIVATE) return IntPtr.Zero;
        handled = true;
        return new IntPtr(MA_NOACTIVATE);
    }

    private void Ask(object sender, RoutedEventArgs e)
    {
        Hide();
        asked();
    }

    private void Dismiss(object sender, RoutedEventArgs e)
    {
        dismissed?.Invoke();
        Hide();
    }
}
