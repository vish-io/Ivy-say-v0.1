using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows.Automation;
using Forms = System.Windows.Forms;

namespace IvySay;

internal static class VisualClickExecutor
{
    [StructLayout(LayoutKind.Sequential)] private struct POINT { internal int X, Y; internal POINT(int x, int y) { X = x; Y = y; } }
    [StructLayout(LayoutKind.Sequential)] private struct INPUT { internal uint type; internal InputUnion data; }
    [StructLayout(LayoutKind.Explicit)] private struct InputUnion { [FieldOffset(0)] internal MOUSEINPUT mouse; [FieldOffset(0)] internal KEYBDINPUT key; }
    [StructLayout(LayoutKind.Sequential)] private struct MOUSEINPUT { internal int dx, dy; internal uint mouseData, flags, time; internal UIntPtr extra; }
    [StructLayout(LayoutKind.Sequential)] private struct KEYBDINPUT { internal ushort vk, scan; internal uint flags, time; internal UIntPtr extra; }
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(POINT point);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window, uint flags);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, INPUT[] inputs, int size);
    private static bool OnOriginalWindow(WindowActionTarget target, int x, int y) => GetAncestor(WindowFromPoint(new POINT(x, y)), 2) == target.Handle;
    private static INPUT Mouse(uint flags, uint data = 0) => new() { type = 0, data = new InputUnion { mouse = new MOUSEINPUT { flags = flags, mouseData = data } } };
    private static INPUT Key(ushort key, bool up) => new() { type = 1, data = new InputUnion { key = new KEYBDINPUT { vk = key, flags = up ? 2u : 0u } } };
    private static void Batch(INPUT[] inputs, INPUT? release = null)
    {
        uint sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
        if (sent != inputs.Length)
        {
            if (release.HasValue) SendInput(1, new[] { release.Value }, Marshal.SizeOf<INPUT>());
            throw new InvalidOperationException("Windows did not accept all input. Check the app; part may have been sent.");
        }
    }
    private static void ValidateTarget(WindowActionTarget target, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!target.CanInteract() || Native.GetForegroundWindow() != target.Handle) throw new InvalidOperationException("The original foreground window changed.");
    }
    private static void ValidateTextTarget(WindowActionTarget target, IntPtr focus, bool requireEdit, CancellationToken token)
    {
        ValidateTarget(target, token);
        if (focus == IntPtr.Zero || Native.FocusedControl(target.Handle) != focus) throw new InvalidOperationException("The focused control changed.");
        var element = AutomationElement.FocusedElement ?? throw new InvalidOperationException("The focused control cannot be checked.");
        var current = element.Current;
        if (current.ProcessId != target.ProcessId || current.IsPassword || !current.IsEnabled || (requireEdit && current.ControlType != ControlType.Edit))
            throw new InvalidOperationException("The focused control is protected, unavailable, or not a text field.");
        ValidateTarget(target, token);
        if (Native.FocusedControl(target.Handle) != focus) throw new InvalidOperationException("The focused control changed.");
    }
    internal static void Execute(WindowActionTarget target, VisualClick action, System.Drawing.Rectangle bounds, byte[] original, byte[] current, IntPtr focus, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (Forms.SystemInformation.VirtualScreen != bounds || !CryptographicOperations.FixedTimeEquals(SHA256.HashData(original), SHA256.HashData(current))) throw new InvalidOperationException("The desktop changed since approval. No new input was sent.");
        ValidateTarget(target, token);
        if (action.Kind == "type")
        {
            ValidateTextTarget(target, focus, true, token);
            Native.TypeText(action.Text!, target.Handle, focus, validateTarget: () => { token.ThrowIfCancellationRequested(); if (!target.CanInteract()) throw new InvalidOperationException("Target changed during typing."); });
            return;
        }
        if (action.Kind == "hotkey")
        {
            ValidateTextTarget(target, focus, false, token);
            string[] parts = action.Key!.Split('+');
            if (parts.Length != 2) throw new InvalidOperationException("Invalid shortcut.");
            ushort modifier = parts[0] switch { "ctrl" => 0x11, "shift" => 0x10, _ => throw new InvalidOperationException("Unsupported modifier.") };
            ushort vk = parts[1] == "tab" ? (ushort)0x09 : parts[1].Length == 1 && parts[1][0] is >= 'a' and <= 'z' ? (ushort)char.ToUpperInvariant(parts[1][0]) : throw new InvalidOperationException("Unsupported key.");
            token.ThrowIfCancellationRequested();
            try { Batch(new[] { Key(modifier, false), Key(vk, false), Key(vk, true), Key(modifier, true) }); }
            finally { SendInput(2, new[] { Key(vk, true), Key(modifier, true) }, Marshal.SizeOf<INPUT>()); }
            return;
        }
        if (action.Kind == "press_key")
        {
            ValidateTextTarget(target, focus, false, token);
            ushort vk = action.Key switch { "tab" => 0x09, "escape" => 0x1B, "arrowup" => 0x26, "arrowdown" => 0x28, "arrowleft" => 0x25, "arrowright" => 0x27, "pageup" => 0x21, "pagedown" => 0x22, "home" => 0x24, "end" => 0x23, "backspace" => 0x08, "delete" => 0x2E, "space" => 0x20, "enter" => 0x0D, _ => throw new InvalidOperationException("Unsupported key.") };
            token.ThrowIfCancellationRequested(); Batch(new[] { Key(vk, false), Key(vk, true) }, Key(vk, true)); return;
        }
        var (x, y) = VisualActionPolicy.Point(action, bounds.Left, bounds.Top, bounds.Width, bounds.Height);
        if (!OnOriginalWindow(target, x, y)) throw new InvalidOperationException("The proposed point is outside the original window.");
        if (action.Kind == "drag_and_drop")
        {
            var end = VisualActionPolicy.Point(action with { X = action.EndX, Y = action.EndY }, bounds.Left, bounds.Top, bounds.Width, bounds.Height);
            if (!OnOriginalWindow(target, end.X, end.Y)) throw new InvalidOperationException("The drag endpoint is outside the original window.");
            if (!SetCursorPos(x, y)) throw new InvalidOperationException("Could not move the pointer.");
            ValidateTarget(target, token);
            if (!OnOriginalWindow(target, x, y)) throw new InvalidOperationException("The target changed.");
            bool down = false;
            try
            {
                Batch(new[] { Mouse(0x0002) }); down = true;
                for (int i = 1; i <= 10; i++)
                {
                    ValidateTarget(target, token);
                    int nextX = x + (end.X - x) * i / 10, nextY = y + (end.Y - y) * i / 10;
                    if (!OnOriginalWindow(target, nextX, nextY) || !SetCursorPos(nextX, nextY)) throw new InvalidOperationException("The drag target changed.");
                    Thread.Sleep(15);
                }
            }
            finally { if (down) SendInput(1, new[] { Mouse(0x0004) }, Marshal.SizeOf<INPUT>()); }
            return;
        }
        if (!SetCursorPos(x, y) || !OnOriginalWindow(target, x, y)) throw new InvalidOperationException("The target changed.");
        ValidateTarget(target, token);
        if (action.Kind == "scroll")
        {
            int units = Math.Clamp((action.Magnitude + 149) / 150, 1, 6) * 120;
            int delta = action.Direction is "down" or "left" ? -units : units;
            Batch(new[] { Mouse(action.Direction is "left" or "right" ? 0x1000u : 0x0800u, unchecked((uint)delta)) }); return;
        }
        var (downFlag, upFlag) = action.Kind switch { "click" or "double_click" => (0x0002u, 0x0004u), "right_click" => (0x0008u, 0x0010u), "middle_click" => (0x0020u, 0x0040u), _ => throw new InvalidOperationException("Unsupported pointer action.") };
        var pair = new[] { Mouse(downFlag), Mouse(upFlag) };
        Batch(action.Kind == "double_click" ? pair.Concat(pair).ToArray() : pair, Mouse(upFlag));
    }
}
