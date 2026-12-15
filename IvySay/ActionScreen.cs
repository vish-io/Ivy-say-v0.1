using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
namespace IvySay;

// Captures only an explicitly selected top-level window, in memory. Never scans other windows.
internal static class ActionScreen
{
    internal sealed record WindowChoice(IntPtr Handle, uint ProcessId, string Title) { public override string ToString() => Title; }
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    private delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int count);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] private static extern bool GetWindowDisplayAffinity(IntPtr hwnd, out uint affinity);
    [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    internal static List<WindowChoice> Choices()
    {
        var result = new List<WindowChoice>();
        EnumWindows((hwnd, _) => {
            if (!IsWindowVisible(hwnd) || IsIconic(hwnd) || GetWindowThreadProcessId(hwnd, out uint pid) == 0 || pid == (uint)Environment.ProcessId) return true;
            var title = new StringBuilder(256); GetWindowText(hwnd, title, title.Capacity);
            if (title.Length > 0) result.Add(new(hwnd, pid, title.ToString()));
            return true;
        }, IntPtr.Zero);
        return result;
    }
    // Called exactly when the user invokes Actions, before Ivy's Garden takes focus.
    // No pixels are captured here, and Ivy's own windows are never targets.
    internal static WindowChoice? ForegroundTarget()
    {
        IntPtr foreground = GetForegroundWindow();
        if (foreground == IntPtr.Zero) return null;
        var verdict = Native.AssessTarget(foreground);
        if (verdict.risky || verdict.unknown) return null;
        return Choices().FirstOrDefault(candidate => candidate.Handle == foreground);
    }
    internal static byte[] Capture(WindowChoice selected)
    {
        if (!IsWindowVisible(selected.Handle) || IsIconic(selected.Handle) || GetWindowThreadProcessId(selected.Handle, out uint pid) == 0 || pid != selected.ProcessId || pid == (uint)Environment.ProcessId) throw new InvalidOperationException("The selected window changed or closed.");
        var title = new StringBuilder(256); GetWindowText(selected.Handle, title, title.Capacity);
        if (!string.Equals(title.ToString(), selected.Title, StringComparison.Ordinal)) throw new InvalidOperationException("The selected window changed; choose it again.");
        if (!GetWindowDisplayAffinity(selected.Handle, out uint affinity) || affinity != 0) throw new InvalidOperationException("The selected window cannot be captured.");
        if (!GetWindowRect(selected.Handle, out RECT r)) throw new InvalidOperationException("Cannot read window bounds.");
        int width = r.Right - r.Left, height = r.Bottom - r.Top;
        if (width < 20 || height < 20 || width > 4096 || height > 4096) throw new InvalidOperationException("The selected window size is unsupported.");
        using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            IntPtr hdc = graphics.GetHdc();
            try { if (!PrintWindow(selected.Handle, hdc, 2)) throw new InvalidOperationException("Windows did not capture the selected window."); }
            finally { graphics.ReleaseHdc(hdc); }
        }
        title.Clear(); GetWindowText(selected.Handle, title, title.Capacity);
        if (GetWindowThreadProcessId(selected.Handle, out uint after) == 0 || after != pid || !string.Equals(title.ToString(), selected.Title, StringComparison.Ordinal)) throw new InvalidOperationException("The selected window changed during capture.");
        using var memory = new MemoryStream(); bitmap.Save(memory, ImageFormat.Png);
        if (memory.Length > 12_000_000) throw new InvalidOperationException("The image is too large.");
        return memory.ToArray();
    }
}
