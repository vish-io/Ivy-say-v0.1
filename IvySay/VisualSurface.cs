using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace IvySay;

// The desktop and taskbars are separate top-level Explorer windows. Pointer
// input may reach these visible shell surfaces as well as the original app;
// another ordinary app is not implicitly adopted as the target.
internal static class VisualSurface
{
    [StructLayout(LayoutKind.Sequential)] private struct POINT { internal int X, Y; internal POINT(int x, int y) { X = x; Y = y; } }
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(POINT point);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder text, int max);
    internal static bool ShellClass(string name) => name is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd";
    internal static bool IsAllowed(IntPtr root, WindowActionTarget target)
    {
        if (root == IntPtr.Zero) return false;
        if (root == target.Handle) return true;
        var name = new StringBuilder(256); GetClassName(root, name, name.Capacity);
        if (!ShellClass(name.ToString()) || GetWindowThreadProcessId(root, out var pid) == 0 || pid == 0) return false;
        try { using var process = Process.GetProcessById(checked((int)pid)); return !process.HasExited && string.Equals(process.ProcessName, "explorer", StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
    }
    internal static IntPtr Hit(int x, int y, WindowActionTarget target)
    {
        var hit = WindowFromPoint(new POINT(x, y));
        return hit != IntPtr.Zero && IsAllowed(GetAncestor(hit, 2), target) ? hit : IntPtr.Zero;
    }
}
