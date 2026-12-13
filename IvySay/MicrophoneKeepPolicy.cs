namespace IvySay;

// The decisions the microphone keeper makes, separated from WinMM so they can be tested
// anywhere. The keeper itself only opens and closes handles; everything worth getting wrong
// (which device to hold, when to reopen, when to stop trying) is decided here.
internal static class MicrophoneKeepPolicy
{
    // How the keeper should behave right now.
    //   ShouldOpen - a handle must be opened or replaced.
    //   DeviceNumber - the resolved WinMM index, or -1 for WAVE_MAPPER.
    //   Detail - what to tell the user, phrased as the state of the device.
    internal readonly record struct Decision(bool ShouldOpen, int DeviceNumber, string Detail);

    // Opening a handle is not free and a failing device should not be hammered once a minute,
    // so repeated failures back off: 1 min, 2, 4, then every 5 minutes at most. A failure is
    // never fatal — dictation still opens its own handle on demand.
    internal static TimeSpan RetryDelay(int consecutiveFaults) => consecutiveFaults switch
    {
        <= 0 => TimeSpan.Zero,
        1 => TimeSpan.FromMinutes(1),
        2 => TimeSpan.FromMinutes(2),
        3 => TimeSpan.FromMinutes(4),
        _ => TimeSpan.FromMinutes(5),
    };

    // How long to pause after releasing a handle before opening another one. WinMM frees the
    // device asynchronously and there is no completion signal, so a new open issued in the same
    // millisecond can still be refused as busy. Only paid when a handle is actually replaced.
    public static readonly TimeSpan ReleaseDelay = TimeSpan.FromMilliseconds(250);

    // devices: what WinMM reports now. openedDevice: the index the live handle belongs to, or
    // int.MinValue when there is no handle.
    internal static Decision Decide(IReadOnlyList<MicrophoneDevice> devices, string? preferredName, int openedDevice)
    {
        bool running = openedDevice != int.MinValue;

        // Nothing at all to hold: do not open a handle that cannot produce audio, and do not
        // describe it as a failure the user must fix.
        if (devices.Count == 0)
            return new Decision(false, 0, "No recording device is available, so there is nothing to keep ready.");

        var selection = MicrophoneSelection.Resolve(devices, preferredName);

        // Already holding the right endpoint: the whole point of the keeper is that it does
        // nothing for as long as nothing changed.
        if (running && selection.DeviceNumber == openedDevice)
            return new Decision(false, selection.DeviceNumber, Describe(selection));

        // The endpoint changed (saved device unplugged, or a different one plugged in). Replace
        // the handle rather than holding a device the user is not asking for.
        return new Decision(true, selection.DeviceNumber, Describe(selection));
    }

    // Wording for the warm state. It says what is held, because a silent "ready" is exactly
    // what makes a failure after a few minutes look like the app forgot the microphone.
    internal static string Describe(MicrophoneSelection.Resolution selection) =>
        selection.DeviceNumber < 0
            ? "Holding the Windows default microphone open so it stays ready."
            : $"Holding {selection.DeviceName} open so it stays ready.";

    // True when the keeper has been holding a handle but the endpoint has produced no audio for
    // long enough that it has probably suspended anyway. Diagnostics only: dictation never
    // consults this and never fails because of it.
    internal static bool LooksStalled(DateTime lastDataUtc, DateTime nowUtc, TimeSpan threshold) =>
        nowUtc - lastDataUtc > threshold;
}
