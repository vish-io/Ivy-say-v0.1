namespace IvySay;

// A second copy of Ivy Say is not an error: clicking the executable again is how a user asks
// "where did it go?". The first copy keeps the single-instance mutex, so this message is the
// only way the second one can hand that request over before it exits.
internal static class AppLaunchSignal
{
    internal const string ShowGardenMessage = "IvySay.ShowGarden";
    private const string ReadyEventName = @"Local\IvySay.Ready";
    // Registered once per process. Windows returns the same id for the same name, which is what
    // lets the second copy address the first without sharing a window handle.
    private static readonly uint showGarden = Native.RegisterWindowMessage(ShowGardenMessage);
    private static System.Threading.EventWaitHandle? ready;
    internal static uint ShowGardenMessageId => showGarden;
    internal static bool IsShowGarden(int message) => showGarden != 0 && (uint)message == showGarden;

    // Set only after the first copy has a window. Without this, a stale mutex from an updater or
    // a crashed process would make a real launch disappear into a broadcast nobody receives.
    internal static void MarkReady()
    {
        ready ??= new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.ManualReset, ReadyEventName);
        ready.Set();
    }

    internal static bool ExistingIsReady()
    {
        try
        {
            using var existing = System.Threading.EventWaitHandle.OpenExisting(ReadyEventName);
            return existing.WaitOne(0);
        }
        catch (Exception exception) when (exception is System.Threading.WaitHandleCannotBeOpenedException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    internal static void DisposeReady()
    {
        ready?.Dispose();
        ready = null;
    }

    // Broadcast, not a direct PostMessage: the first copy may be hidden, minimized, or owned by a
    // different desktop thread, but its top-level window still receives a broadcast.
    internal static void RequestShowGarden()
    {
        if (showGarden != 0) Native.PostMessage(new IntPtr(Native.HWND_BROADCAST), showGarden, IntPtr.Zero, IntPtr.Zero);
    }
}
