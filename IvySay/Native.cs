using System.Runtime.InteropServices;
using System.Diagnostics;

namespace IvySay;
internal static class Native
{
    public const int WM_HOTKEY = 0x0312;
    // Virtual keys used for editing the target's own text.
    public const int VK_BACK = 0x08;
    public const int VK_DELETE = 0x2E;
    public const int VK_CONTROL = 0x11;
    public const uint MOD_ALT = 0x0001, MOD_CONTROL = 0x0002, MOD_SHIFT = 0x0004, MOD_WIN = 0x0008, MOD_NOREPEAT = 0x4000, VK_SPACE = 0x20;
    [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern IntPtr SetFocus(IntPtr hWnd);
    [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint attach, uint attachTo, bool value);
    // Windows can refuse SetForegroundWindow from a process that is not currently foreground. The
    // preview has just hidden itself, so attach to the target's input queue for the one call and
    // verify the result instead of silently typing into the wrong place.
    public static bool ActivateWindow(IntPtr window, IntPtr control = default)
    {
        if (window == IntPtr.Zero) return false;
        // Attach before SetFocus even when the window is already foreground. Hiding the Ask Ivy
        // preview usually makes the target foreground again, and SetFocus is still a cross-thread
        // call then: without the attachment it silently leaves focus on the browser frame instead
        // of the text field, so Accept reports that the field changed.
        uint targetThread = GetWindowThreadProcessId(window, out _);
        uint currentThread = GetCurrentThreadId();
        bool attached = targetThread != 0 && targetThread != currentThread && AttachThreadInput(currentThread, targetThread, true);
        try
        {
            if (GetForegroundWindow() != window) SetForegroundWindow(window);
            if (control != IntPtr.Zero) SetFocus(control);
            else if (GetForegroundWindow() != window) SetFocus(window);
            return GetForegroundWindow() == window;
        }
        finally { if (attached) AttachThreadInput(currentThread, targetThread, false); }
    }
    // Pointer position in physical screen pixels. Kept here with the other user32 calls so the
    // window code never talks to Win32 directly.
    [StructLayout(LayoutKind.Sequential)] public struct Point { public int X; public int Y; }
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out Point point);
    // Shell broadcasts such as "TaskbarCreated" have no fixed message number; they are
    // registered by name so a restarted Explorer can be detected.
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessage(string message);
    // Used only to ask an already-running copy to show its Garden. Broadcast reaches every top-level
    // window, so the running app needs no handle or pipe endpoint that the second launch can look up.
    public const int HWND_BROADCAST = 0xFFFF;
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    public static bool KeyHeld(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;
    public static bool ShortcutHeld(ShortcutBinding shortcut, bool? hookTriggerHeld = null) => ShortcutReleasePolicy.IsHeld(
        shortcut.Hold, hookTriggerHeld, shortcut.Hold && hookTriggerHeld.HasValue ? false : KeyHeld(shortcut.Key),
        KeyHeld(0x11) || KeyHeld(0x10) || KeyHeld(0x12) || KeyHeld(0x5B) || KeyHeld(0x5C));
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int left, top, right, bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct GUITHREADINFO
    {
        public uint size, flags;
        public IntPtr active, focus, capture, menuOwner, moveSize, caret;
        public RECT caretRect;
    }
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint threadId, ref GUITHREADINFO info);
    public static (IntPtr Window, uint ProcessId) CaptureForeground()
    {
        IntPtr window = GetForegroundWindow();
        if (window == IntPtr.Zero || GetWindowThreadProcessId(window, out uint pid) == 0) return (window, 0);
        return (window, pid);
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? className, string? title);
    [DllImport("user32.dll")]
    private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);

    // Chromium keeps its accessibility tree off until an assistive client asks the renderer for
    // it. A UIA query can otherwise see only the browser frame and no text pattern, which made
    // every exact-selection route look unsupported in Chrome and Edge. This is the standard
    // WM_GETOBJECT(OBJID_CLIENT) probe; it is harmless in apps without a Chromium render child.
    private static readonly HashSet<IntPtr> accessibilityAsked = new();
    public static void EnableAccessibility(IntPtr window)
    {
        if (window == IntPtr.Zero) return;
        lock (accessibilityAsked) if (accessibilityAsked.Contains(window)) return;
        foreach (string className in new[] { "Chrome_RenderWidgetHostHWND", "Chrome_RenderWidgetHostHWND1" })
        {
            IntPtr renderer = FindWindowEx(window, IntPtr.Zero, className, null);
            if (renderer == IntPtr.Zero) continue;
            lock (accessibilityAsked) accessibilityAsked.Add(window);
            // 1 is what Chromium's own accessibility bootstrap looks for; OBJID_CLIENT (-4) is
            // the documented object id, so send both and let the renderer ignore the other.
            SendMessageTimeout(renderer, 0x003D /* WM_GETOBJECT */, IntPtr.Zero, (IntPtr)1, 0x0002 /* SMTO_ABORTIFHUNG */, 150, out _);
            SendMessageTimeout(renderer, 0x003D, IntPtr.Zero, (IntPtr)(-4), 0x0002, 150, out _);
            return;
        }
    }

    public static string? ResolveProcessName((IntPtr Window, uint ProcessId) snapshot)
    {
        if (snapshot.Window == IntPtr.Zero || snapshot.ProcessId == 0) return null;
        try
        {
            using var process = Process.GetProcessById(checked((int)snapshot.ProcessId));
            string name = process.ProcessName;
            if (process.HasExited || GetWindowThreadProcessId(snapshot.Window, out uint current) == 0 || current != snapshot.ProcessId) return null;
            return AppContextData.Normalize(name);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or OverflowException or NotSupportedException) { return null; }
    }
    public static IntPtr FocusedControl(IntPtr window)
    {
        uint thread = GetWindowThreadProcessId(window, out _);
        if (thread == 0) return IntPtr.Zero;
        var info = new GUITHREADINFO { size = (uint)Marshal.SizeOf<GUITHREADINFO>() };
        return GetGUIThreadInfo(thread, ref info) ? info.focus : IntPtr.Zero;
    }
    public static (bool risky, bool unknown) AssessTarget(IntPtr window)
    {
        if (window == IntPtr.Zero || GetWindowThreadProcessId(window, out uint pid) == 0 || pid == 0) return (false, true);
        try
        {
            using var process = Process.GetProcessById(checked((int)pid));
            string name = process.ProcessName;
            string[] consoles = { "WindowsTerminal", "WindowsTerminalPreview", "OpenConsole", "conhost", "cmd", "powershell", "pwsh", "wsl", "bash", "mintty", "putty", "wezterm-gui", "alacritty", "kitty", "ConEmu64", "ConEmu", "wt" };
            return (consoles.Any(item => string.Equals(item, name, StringComparison.OrdinalIgnoreCase)), false);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or OverflowException or NotSupportedException) { return (false, true); }
    }
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, INPUT[] inputs, int size);
    [StructLayout(LayoutKind.Sequential)] private struct INPUT { public uint type; public InputUnion data; }
    [StructLayout(LayoutKind.Explicit)] private struct InputUnion { [FieldOffset(0)] public KEYBDINPUT keyboard; [FieldOffset(0)] public MOUSEINPUT mouse; }
    [StructLayout(LayoutKind.Sequential)] private struct KEYBDINPUT { public ushort vk, scan; public uint flags, time; public UIntPtr extra; }
    [StructLayout(LayoutKind.Sequential)] private struct MOUSEINPUT { public int dx, dy; public uint mouseData, flags, time; public UIntPtr extra; }
    public static void TypeText(string text, IntPtr target, IntPtr focus, Action<char>? onAccepted = null, Action? validateTarget = null)
    {
        validateTarget?.Invoke();
        if (target == IntPtr.Zero || GetForegroundWindow() != target) throw new InvalidOperationException("The target window changed. Text was not inserted; try again in the intended app.");
        if (focus != IntPtr.Zero && FocusedControl(target) != focus) throw new InvalidOperationException("The focused control changed.");
        // Unicode input avoids clobbering the user's clipboard. Recheck focus for each character.
        foreach (char c in text)
        {
            validateTarget?.Invoke();
            if (GetForegroundWindow() != target || (focus != IntPtr.Zero && FocusedControl(target) != focus)) throw new InvalidOperationException("Focus changed during insertion. Some text may have been inserted.");
            var inputs = new INPUT[2];
            inputs[0].type = inputs[1].type = 1;
            inputs[0].data.keyboard = new KEYBDINPUT { scan = c, flags = 4 };
            inputs[1].data.keyboard = new KEYBDINPUT { scan = c, flags = 4 | 2 };
            if (SendInput(2, inputs, Marshal.SizeOf<INPUT>()) != 2) throw new InvalidOperationException("Windows blocked text insertion. Try an app running at the same privilege level.");
            onAccepted?.Invoke(c);
        }
    }
    // Completed output: submit all Unicode key events together, without using the clipboard.
    // Focus checks are best effort; focus can still change after events are queued.
    // ---- Quick undo's editing primitives -------------------------------------------------
    // Undo deletes what we typed from the end, one key at a time. These deliberately use the
    // target's own editing key rather than a selection: no clipboard, no assumption about where
    // the text starts, and nothing is touched that we did not put there.

    public static void SendKey(int virtualKey)
    {
        // Key down and key up in separate submissions with the key physically down in between.
        // A target that looks at the keyboard state while handling WM_KEYDOWN otherwise sees the
        // key already released and ignores the editing command.
        SendKeyState(virtualKey, up: false);
        Thread.Sleep(12);
        SendKeyState(virtualKey, up: true);
        Thread.Sleep(8);
    }

    private static void SendKeyState(int virtualKey, bool up)
    {
        var inputs = new[] { KeyInput(virtualKey, up) };
        if (SendInput(1, inputs, Marshal.SizeOf<INPUT>()) != 1)
            throw new InvalidOperationException("Windows did not accept the keystroke. Some text may already have been removed.");
    }

    public static void SendBackspace(int count, Action? validateTarget = null)
    {
        // Press the key in small runs with the key held down between the run's downs and ups.
        // One press at a time cost 20 ms per character, which made a paragraph crawl. The run
        // keeps the physical key down while the target handles each repeat, and verification
        // still runs afterwards.
        const int run = 6;
        int sent = 0;
        while (sent < count)
        {
            validateTarget?.Invoke();
            int n = Math.Min(run, count - sent);
            var downs = new INPUT[n];
            var ups = new INPUT[n];
            for (int i = 0; i < n; i++)
            {
                downs[i] = KeyInput(VK_BACK, up: false);
                ups[i] = KeyInput(VK_BACK, up: true);
            }
            if (SendInput((uint)n, downs, Marshal.SizeOf<INPUT>()) != n)
                throw new InvalidOperationException("Windows did not accept the keystroke. Some text may already have been removed.");
            Thread.Sleep(10);
            if (SendInput((uint)n, ups, Marshal.SizeOf<INPUT>()) != n)
                throw new InvalidOperationException("Windows did not accept the keystroke. Some text may already have been removed.");
            sent += n;
            if (sent < count) Thread.Sleep(10);
        }
    }

    // Chromium builds the browser's KeyboardEvent.code from the hardware scan code, and its
    // editing path can drop a Backspace that has no scan code. Windows ignores KEYBDINPUT.wScan
    // unless KEYEVENTF_SCANCODE is set, so this must be a scan-code event, not merely a virtual
    // key with a scan field filled in. The OS maps the scan code back to VK_BACK for the target.
    // Without this, undo was told it succeeded while the sentence stayed in the browser field.
    [DllImport("user32.dll")] private static extern uint MapVirtualKey(uint code, uint mapType);
    private static INPUT KeyInput(int virtualKey, bool up)
    {
        uint scan = MapVirtualKey((uint)virtualKey, 0); // MAPVK_VK_TO_VSC
        bool scanned = scan != 0;
        bool extended = virtualKey is VK_DELETE or 0x25 or 0x26 or 0x27 or 0x28 or 0x24 or 0x23 or 0x21 or 0x22;
        return new INPUT
        {
            type = 1,
            data = new InputUnion
            {
                keyboard = new KEYBDINPUT
                {
                    // A scan-code event must leave the virtual key empty; Windows fills it in
                    // from the scan code, exactly as a hardware keyboard does. Passing both made
                    // some targets drop the editing key entirely.
                    vk = scanned ? (ushort)0 : (ushort)virtualKey,
                    scan = (ushort)scan,
                    // Delete and the navigation keys are extended keys. Without the flag the
                    // target can receive the numeric-keypad meaning instead.
                    flags = (scanned ? 8u : 0u) | (up ? 2u : 0u) | (extended ? 1u : 0u)
                }
            }
        };
    }

    public static void SendUndo()
    {
        // A real chord, with Control held while Z is pressed and released. Sending all four
        // events in one batch let the target observe the modifiers already up.
        SendKeyState(VK_CONTROL, up: false);
        Thread.Sleep(10);
        SendKeyState(0x5A, up: false);
        Thread.Sleep(12);
        SendKeyState(0x5A, up: true);
        Thread.Sleep(10);
        SendKeyState(VK_CONTROL, up: true);
        Thread.Sleep(8);
    }

    public static void ClearSelection(IntPtr control)
    {
        // Standard edit command for deleting the current selection without touching the
        // clipboard. Chromium may route it through the same editing path as its own menu.
        if (control == IntPtr.Zero) return;
        SendMessageTimeout(control, 0x0303 /* WM_CLEAR */, IntPtr.Zero, IntPtr.Zero, 0x0002, 150, out _);
    }

    public static void PostBackspace(IntPtr control, int count)
    {
        // Last resort for a target that ignores SendInput editing keys. Posting WM_KEYDOWN to
        // the focused child is a different route into the same keyboard handler; verification
        // still decides whether the text actually left before anything is retyped.
        if (control == IntPtr.Zero) return;
        uint scan = MapVirtualKey(VK_BACK, 0);
        IntPtr down = (IntPtr)(1u | (scan << 16));
        IntPtr up = (IntPtr)(1u | (scan << 16) | (1u << 30) | (1u << 31));
        for (int i = 0; i < count; i++)
        {
            if (!PostMessage(control, 0x0100, (IntPtr)VK_BACK, down)) return;
            PostMessage(control, 0x0101, (IntPtr)VK_BACK, up);
        }
    }

    public static void TypeTextBatch(string text, IntPtr target, IntPtr focus, Action<char>? onAccepted = null, Action? validateTarget = null)
    {
        BatchInsertion.Send(text, () =>
        {
            validateTarget?.Invoke();
            if (target == IntPtr.Zero || GetForegroundWindow() != target || (focus != IntPtr.Zero && FocusedControl(target) != focus))
                throw new InvalidOperationException("The target or focused control changed. Text was not inserted.");
        }, value =>
        {
            var inputs = new INPUT[checked(value.Length * 2)];
            for (int i = 0; i < value.Length; i++)
            {
                inputs[i * 2].type = inputs[i * 2 + 1].type = 1;
                inputs[i * 2].data.keyboard = new KEYBDINPUT { scan = value[i], flags = 4 };
                inputs[i * 2 + 1].data.keyboard = new KEYBDINPUT { scan = value[i], flags = 4 | 2 };
            }
            return SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
        }, onAccepted);
    }

}
