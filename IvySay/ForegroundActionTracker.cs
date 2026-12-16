using System.Runtime.InteropServices;

namespace IvySay;

// Remember only the last eligible external foreground window while Ivy takes focus.
// Any other external foreground, including an ineligible one, replaces it with null.
internal sealed class ForegroundActionTracker : IDisposable
{
    private delegate void WinEventProc(IntPtr hook, uint evt, IntPtr hwnd, int objectId, int childId, uint thread, uint time);
    [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
    private readonly WinEventProc callback;
    private readonly IntPtr hook;
    private WindowActionTarget? last;
    private readonly ForegroundChangeSignal changed = new();
    internal long Version => changed.Version;
    internal Task<long> WaitForChangeAsync(long seen, CancellationToken token) => changed.WaitAsync(seen, token);

    internal ForegroundActionTracker()
    {
        callback = OnForeground;
        hook = SetWinEventHook(3, 3, IntPtr.Zero, callback, 0, 0, 0);
        if (hook != IntPtr.Zero) Observe();
    }
    private void OnForeground(IntPtr h, uint evt, IntPtr hwnd, int objectId, int childId, uint thread, uint time) { Observe(); changed.Pulse(); }
    private void Observe()
    {
        var current = Native.CaptureForeground();
        if (current.ProcessId == (uint)Environment.ProcessId) return;
        last = WindowActionTarget.CaptureForeground();
    }
    internal WindowActionTarget? ForGarden()
    {
        var current = Native.CaptureForeground();
        if (current.ProcessId != (uint)Environment.ProcessId) Observe();
        return last?.CanInteract() == true ? last : null;
    }
    internal void Clear() => last = null;
    public void Dispose() { if (hook != IntPtr.Zero) UnhookWinEvent(hook); GC.KeepAlive(callback); }
}
