using NAudio.Wave;

namespace IvySay;

// Keeps one recording endpoint open and running for the life of the app.
//
// Why this exists: a microphone that nobody has opened for a few minutes is powered down by
// Windows (USB selective suspend on battery, an idle dock, a driver that reclaims the
// endpoint). The next press then fails, because the handle Ivy Say opens on demand is created
// against an endpoint that is not live. Holding a stream open is what prevents it: the
// endpoint never idles long enough to suspend.
//
// What it costs, stated plainly: the device is opened and running the whole time Ivy Say is,
// so the microphone is genuinely live (Windows shows its in-use indicator). Those samples go
// nowhere — the keeper has no buffer, no disk path and no network path. It is a heartbeat.
//
// Every decision worth getting wrong lives in MicrophoneKeepPolicy, which has no WinMM
// dependency and is unit-tested; this class only opens and closes handles.
internal sealed class MicrophoneKeeper : IDisposable
{
    private readonly object sync = new();
    private WaveInEvent? input;
    private int openedDevice = int.MinValue;
    private DateTime lastData = DateTime.MinValue;
    private int faults;
    private DateTime nextAttemptUtc = DateTime.MinValue;
    private bool disposed;

    // What the keeper last managed to open, in the user's terms.
    public string Detail { get; private set; } = "";
    public bool IsRunning { get { lock (sync) return input != null; } }
    // Diagnostics only; dictation never consults this.
    public bool LooksAsleep { get { lock (sync) return input != null && MicrophoneKeepPolicy.LooksStalled(lastData, DateTime.UtcNow, TimeSpan.FromSeconds(10)); } }
    public int FaultCount { get { lock (sync) return faults; } }

    // Opens (or replaces) the warm handle. Returns false when nothing could be held; the caller
    // must treat that as "dictation will open its own handle on demand", never as fatal.
    public bool Start(string? microphone)
    {
        lock (sync)
        {
            if (disposed) return false;
            var devices = EnumerateDevices();
            var decision = MicrophoneKeepPolicy.Decide(devices, microphone, input == null ? int.MinValue : openedDevice);
            Detail = decision.Detail;
            // Already holding the right endpoint, or there is nothing to hold.
            if (!decision.ShouldOpen) return input != null;

            Stop();
            try
            {
                var device = new WaveInEvent { DeviceNumber = decision.DeviceNumber, WaveFormat = new WaveFormat(16000, 16, 1), BufferMilliseconds = 100 };
                device.DataAvailable += (_, _) => lastData = DateTime.UtcNow;
                device.StartRecording();
                input = device;
                openedDevice = decision.DeviceNumber;
                lastData = DateTime.UtcNow;
                faults = 0;
                nextAttemptUtc = DateTime.MinValue;
                return true;
            }
            catch (Exception error)
            {
                // A device that cannot be held is never shown to the user: dictation still opens
                // its own handle on demand, exactly as it did before this class existed.
                faults++;
                nextAttemptUtc = DateTime.UtcNow + MicrophoneKeepPolicy.RetryDelay(faults);
                Detail = AudioCapture.Classify(error, wasPinned: !string.IsNullOrWhiteSpace(microphone)).Explanation;
                Stop();
                return false;
            }
        }
    }

    // Cheap call from a timer: reopens only when the handle is gone or the endpoint changed,
    // and backs off while a broken device keeps refusing.
    public void EnsureRunning(string? microphone)
    {
        lock (sync)
        {
            if (disposed) return;
            if (faults > 0 && DateTime.UtcNow < nextAttemptUtc) return;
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
