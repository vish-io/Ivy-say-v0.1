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
        bool hasShortcut = !string.IsNullOrWhiteSpace(shortcut) && shortcut != "Click to use";
        ShortcutBadge.Visibility = hasShortcut ? Visibility.Visible : Visibility.Collapsed;
        ShortcutHint.Text = hasShortcut ? shortcut : "";
        AskButton.ToolTip = hasShortcut ? "Ask Ivy about the selected text (" + shortcut + ")" : "Ask Ivy about the selected text";
        bool appeared = !IsVisible;
        if (appeared) { Opacity = 0; Show(); }
        UpdateLayout();
        if (handle == IntPtr.Zero) handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero) return;
        double scale = Math.Max(1d, GetDpiForWindow(handle)) / 96d;
        int width = (int)Math.Ceiling(ActualWidth * scale);
        int height = (int)Math.Ceiling(ActualHeight * scale);
        double centerX = selection.Left + (selection.Right - selection.Left) / 2;
        var screen = Forms.Screen.FromPoint(new System.Drawing.Point((int)centerX, (int)selection.Bottom));
        var area = screen.WorkingArea;
        var position = SelectionBubblePlacement.Place(selection.Left, selection.Top, selection.Right, selection.Bottom,
            width, height, area.Left, area.Top, area.Right, area.Bottom, 8 * scale);
        SetWindowPos(handle, HWND_TOPMOST, (int)Math.Round(position.X), (int)Math.Round(position.Y), 0, 0, SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
        Opacity = 1;
        // The bubble used to pop into existence on the first poll. It now rises 6 px and fades in
        // on the same curve as every dialog; later polls reuse the visible window and do not
        // restart the entrance.
        if (appeared) Lively.Dialog(BubbleSurface);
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
