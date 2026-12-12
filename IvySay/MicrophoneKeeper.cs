using NAudio.Wave;

namespace IvySay;

// Keeps one recording endpoint open and running for the life of the app.
//
// Why this exists: a microphone that nobody has opened for a few minutes is powered down by
// Windows (USB selective suspend on battery, an idle dock, a driver that reclaims the
// endpoint). The next press then fails — the handle Ivy Say opens is created against an
// endpoint that is not live, and the failure surfaces as a driver code that no amount of
// per-attempt retrying fixes reliably. Holding a stream open is what actually prevents it:
// the endpoint never idles long enough to be suspended, so there is nothing to wake.
//
// The cost is deliberate and bounded: the device is opened once, and the samples it produces
// while idle are discarded. Nothing is buffered, written, or sent anywhere — the keeper has
// no path to disk or to the network. It is a heartbeat, not a recording.
internal sealed class MicrophoneKeeper : IDisposable
{
    private readonly object sync = new();
    private WaveInEvent? input;
    private int openedDevice = int.MinValue;
    private DateTime lastData = DateTime.MinValue;
    private int faults;
    private bool disposed;

    // What the keeper last managed to open, so Settings and the pill can describe reality
    // rather than the saved preference.
    public string Detail { get; private set; } = "";
    public bool IsRunning { get { lock (sync) return input != null; } }
    // True when the endpoint has produced no audio for longer than any buffer would explain.
    // Used only for diagnostics in Settings; it never gates dictation.
    public bool LooksAsleep { get { lock (sync) return input != null && DateTime.UtcNow - lastData > TimeSpan.FromSeconds(10); } }
    public int FaultCount { get { lock (sync) return faults; } }

    // Resolves the device the same way a dictation would, so the warm handle is the one the
    // user actually asked for. Returns false when nothing could be opened; the caller must
    // treat that as "fall back to opening on demand", never as a fatal condition.
    public bool Start(string? microphone)
    {
        lock (sync)
        {
            if (disposed) return false;
            var devices = EnumerateDevices();
            var selection = MicrophoneSelection.Resolve(devices, microphone);
            // Nothing to keep warm when there is no endpoint at all.
            if (selection.DeviceNumber < 0 && devices.Count == 0) { Detail = "No recording device is available."; return false; }
            if (selection.DeviceNumber == openedDevice && input != null) return true;
            Stop();
            try
            {
                var device = new WaveInEvent { DeviceNumber = selection.DeviceNumber, WaveFormat = new WaveFormat(16000, 16, 1), BufferMilliseconds = 100 };
                device.DataAvailable += (_, _) => lastData = DateTime.UtcNow;
                device.StartRecording();
                input = device;
                openedDevice = selection.DeviceNumber;
                lastData = DateTime.UtcNow;
                Detail = selection.DeviceNumber < 0
                    ? "Holding the Windows default microphone open so it does not sleep."
                    : $"Holding {selection.DeviceName} open so it does not sleep.";
                return true;
            }
            catch (Exception error)
            {
                // A device that cannot be held is not an error to show the user: dictation still
                // opens its own handle on demand, exactly as before this class existed.
                faults++;
                Detail = AudioCapture.Classify(error, wasPinned: !string.IsNullOrWhiteSpace(microphone)).Explanation;
                Stop();
                return false;
            }
        }
    }

    // Cheap call from a timer: reopens only if the handle is gone or the endpoint changed.
    public void EnsureRunning(string? microphone)
    {
        lock (sync)
        {
            if (disposed) return;
            var devices = EnumerateDevices();
            var selection = MicrophoneSelection.Resolve(devices, microphone);
            if (input != null && selection.DeviceNumber == openedDevice) return;
        }
        Start(microphone);
    }

    public void Stop()
    {
        lock (sync)
        {
            var device = input;
            input = null;
            openedDevice = int.MinValue;
            if (device == null) return;
            try { device.StopRecording(); } catch { /* Already stopped. */ }
            try { device.Dispose(); } catch { /* Already released. */ }
        }
    }

    private static IReadOnlyList<MicrophoneDevice> EnumerateDevices()
    {
        var devices = new List<MicrophoneDevice>();
        for (int i = 0; i < WaveIn.DeviceCount; i++)
        {
            try { devices.Add(new MicrophoneDevice(i, WaveIn.GetCapabilities(i).ProductName)); }
            catch { /* A device can vanish between the count and the lookup. */ }
        }
        return devices;
    }

    public void Dispose()
    {
        lock (sync) { disposed = true; }
        Stop();
    }
}
