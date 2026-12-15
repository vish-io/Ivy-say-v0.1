using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Forms = System.Windows.Forms;

namespace IvySay;

internal static class VisualClickExecutor
{
    [StructLayout(LayoutKind.Sequential)] private struct POINT { internal int X, Y; internal POINT(int x, int y) { X = x; Y = y; } }
    [StructLayout(LayoutKind.Sequential)] private struct INPUT { internal uint type; internal InputUnion data; }
    [StructLayout(LayoutKind.Explicit)] private struct InputUnion { [FieldOffset(0)] internal MOUSEINPUT mouse; }
    [StructLayout(LayoutKind.Sequential)] private struct MOUSEINPUT { internal int dx, dy; internal uint mouseData, flags, time; internal UIntPtr extra; }
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(POINT point);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window, uint flags);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, INPUT[] inputs, int size);
    private static bool OnOriginalWindow(WindowActionTarget target, int x, int y) => GetAncestor(WindowFromPoint(new POINT(x, y)), 2) == target.Handle;
    internal static void Click(WindowActionTarget target, VisualClick click, System.Drawing.Rectangle bounds, byte[] original, byte[] current, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (Forms.SystemInformation.VirtualScreen != bounds || !CryptographicOperations.FixedTimeEquals(SHA256.HashData(original), SHA256.HashData(current))) throw new InvalidOperationException("The desktop changed since the proposal. Nothing was clicked.");
        var (x, y) = VisualActionPolicy.Point(click, bounds.Left, bounds.Top, bounds.Width, bounds.Height);
        if (!target.CanInteract() || Native.GetForegroundWindow() != target.Handle || !OnOriginalWindow(target, x, y)) throw new InvalidOperationException("The proposed point is not on the original foreground window.");
        token.ThrowIfCancellationRequested();
        if (!SetCursorPos(x, y) || !OnOriginalWindow(target, x, y) || Native.GetForegroundWindow() != target.Handle) throw new InvalidOperationException("The target changed. Nothing was clicked.");
        token.ThrowIfCancellationRequested();
        var input = new[] { new INPUT { type = 0, data = new InputUnion { mouse = new MOUSEINPUT { flags = 0x0002 } } }, new INPUT { type = 0, data = new InputUnion { mouse = new MOUSEINPUT { flags = 0x0004 } } } };
        uint sent = SendInput((uint)input.Length, input, Marshal.SizeOf<INPUT>());
        if (sent == 1) SendInput(1, new[] { input[1] }, Marshal.SizeOf<INPUT>()); // Never intentionally leave the mouse held.
        if (sent != input.Length) throw new InvalidOperationException("Windows did not accept the complete click; check the app.");
    }
}
