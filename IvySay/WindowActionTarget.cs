using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace IvySay;

// A single invocation's foreground target, never a cached or model-selected window.
internal sealed record WindowActionTarget(IntPtr Handle, uint ProcessId, long ProcessStart, string ClassName, string Title, string AppName)
{
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr hwnd, int command);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder buffer, int count);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder buffer, int count);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    private const int StyleIndex = -16, MinimizeBox = 0x00020000, MaximizeBox = 0x00010000;
    private static string Text(IntPtr hwnd) { var value = new StringBuilder(512); GetWindowText(hwnd, value, value.Capacity); return value.ToString(); }
    private static string Class(IntPtr hwnd) { var value = new StringBuilder(256); GetClassName(hwnd, value, value.Capacity); return value.ToString(); }

    internal static WindowActionTarget? CaptureForeground()
    {
        var (window, pid) = Native.CaptureForeground();
        if (window == IntPtr.Zero || pid == 0 || pid == (uint)Environment.ProcessId || !IsWindowVisible(window)) return null;
        var risk = Native.AssessTarget(window);
        if (risk.risky || risk.unknown) return null;
        try
        {
            string cls = Class(window), title = Text(window);
            if (title.Length == 0 && !VisualSurface.ShellClass(cls)) return null;
            using var process = Process.GetProcessById(checked((int)pid));
            string name = process.ProcessName;
            if (VisualSurface.ShellClass(cls) && !string.Equals(name, "explorer", StringComparison.OrdinalIgnoreCase)) return null;
            if (name.Length is < 1 or > 48 || name.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not '-' and not '_')) return null;
            var target = new WindowActionTarget(window, pid, process.StartTime.ToUniversalTime().Ticks, cls, title, name);
            return target.Valid() && Native.GetForegroundWindow() == window ? target : null;
        }
        catch { return null; }
    }
    private bool Valid()
    {
        try
        {
            if (!IsWindow(Handle) || !IsWindowVisible(Handle) || GetWindowThreadProcessId(Handle, out uint pid) == 0 || pid != ProcessId || Class(Handle) != ClassName || Text(Handle) != Title) return false;
            using var process = Process.GetProcessById(checked((int)pid));
            var risk = Native.AssessTarget(Handle);
            return !risk.risky && !risk.unknown && !process.HasExited && process.StartTime.ToUniversalTime().Ticks == ProcessStart;
        }
        catch { return false; }
    }
    internal bool CanInteract()
    {
        var foreground = Native.CaptureForeground();
        return Valid() && !IsIconic(Handle) && (foreground.Window == Handle || foreground.ProcessId == (uint)Environment.ProcessId);
    }
    internal bool ActivateForAction()
    {
        if (!CanInteract()) return false;
        if (Native.GetForegroundWindow() != Handle) SetForegroundWindow(Handle);
        return Native.GetForegroundWindow() == Handle && Valid();
    }
    internal bool CanExecute(IvyActionKind action)
    {
        if (!Valid()) return false;
        int style = GetWindowLong(Handle, StyleIndex);
        return action switch {
            IvyActionKind.MinimizeWindow => (style & MinimizeBox) != 0,
            IvyActionKind.MaximizeWindow => (style & MaximizeBox) != 0,
            IvyActionKind.RestoreWindow => IsIconic(Handle) || IsZoomed(Handle),
            _ => false
        };
    }
    internal async Task<bool> ExecuteAsync(IvyActionKind action, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        // Ivy's own confirmation window may be foreground; a different external foreground
        // means the user changed targets and the old approval must not be redirected.
        var foreground = Native.CaptureForeground();
        if (!CanExecute(action) || (foreground.Window != Handle && foreground.ProcessId != (uint)Environment.ProcessId))
            throw new InvalidOperationException("The original window changed or no longer supports this action. Nothing was sent.");
        token.ThrowIfCancellationRequested();
        int command = action switch { IvyActionKind.MinimizeWindow => 6, IvyActionKind.MaximizeWindow => 3, IvyActionKind.RestoreWindow => 9, _ => throw new ArgumentOutOfRangeException(nameof(action)) };
        ShowWindowAsync(Handle, command); // A request sent to Windows cannot be recalled.
        for (int i = 0; i < 20; i++)
        {
            token.ThrowIfCancellationRequested();
            if (!Valid()) return false;
            if (action == IvyActionKind.MinimizeWindow ? IsIconic(Handle) : action == IvyActionKind.MaximizeWindow ? IsZoomed(Handle) : !IsIconic(Handle) && !IsZoomed(Handle)) return true;
            await Task.Delay(100, token);
        }
        return false;
    }
}
