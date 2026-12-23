using System.IO;
using NAudio.Wave;

namespace IvySay;

// The single handle Ivy Say holds on the microphone, for the life of the app.
//
// Two problems, one design:
//
// 1. A microphone nobody has opened for a few minutes is powered down by Windows (USB
//    selective suspend, an idle dock, a driver reclaiming the endpoint). The next press then
//    failed, because the handle Ivy Say opened on demand was created against an endpoint that
//    was not live.
// 2. The first attempt at fixing that kept a *warm* handle open and then opened a *second*
//    handle for the dictation. WinMM does not allow two clients on one input on every driver,
//    and Stop() returns before the device is actually released, so the dictation handle raced
//    the warm one and lost. That failure was reproducible on every single press.
//
// So there is exactly one handle now. It stays open and running the whole time, and a
// dictation borrows it: TryBeginCapture starts filling the buffer, EndCapture stops. While no
// dictation is active, samples are discarded unless the user opted into memory-only pre-roll.
//
// What it costs, stated plainly: the microphone is genuinely open while Ivy Say runs, and
// Windows shows its in-use indicator. Idle samples are retained only when pre-roll is enabled, and
// the buffer lives only in memory. Turning off "Keep the microphone ready" in Settings falls
// back to opening a handle per dictation, exactly as older builds did.
internal sealed class MicrophoneKeeper : IDisposable
{
    private readonly object sync = new();
    private readonly MemoryStream captured = new();
    private readonly PreRollState preRoll = new();
    private int prependedBytes;
    private WaveInEvent? input;
    private int openedDevice = int.MinValue;
    private bool capturing, paused;
    private bool captureInterrupted;
    public bool CaptureInterrupted { get { lock (sync) return captureInterrupted; } }
    private volatile bool running;
    private bool limitReached;
    private int level;
    private DateTime lastData = DateTime.MinValue;
    private int faults;
    private DateTime nextAttemptUtc = DateTime.MinValue;
    private bool disposed;
    private TaskCompletionSource<bool>? firstBuffer;
    private TaskCompletionSource<Exception?>? stopped;

    // The recorder and borrowed handle share the same bounded in-memory ceiling.
    private const int MaxBytes = AudioRecorder.MaxBytes;
    internal const int MinimumUsefulBytes = 3200;

    // Latest microphone RMS while a dictation is active; zero otherwise.
    public double Level { get { lock (sync) return capturing && !paused ? Math.Min(1.0, level / 7000.0) : 0; } }
    public string Detail { get; private set; } = "";
    public bool PreRollActive { get { lock (sync) return preRoll.Active && !disposed && input != null && running; } }
    public int PrependedBytes { get { lock (sync) return prependedBytes; } }
    public void SetPreRollEnabled(bool enabled) { lock (sync) preRoll.SetEnabled(enabled); }
    public void ClearPreRoll() { lock (sync) preRoll.Clear(); }
    public void SuspendPreRoll() { lock (sync) preRoll.Suspend(); }
    public void ResumePreRoll() { lock (sync) { if (!disposed) preRoll.Resume(); } }
    public bool IsRunning { get { lock (sync) return input != null; } }
    public bool LooksAsleep { get { lock (sync) return input != null && MicrophoneKeepPolicy.LooksStalled(lastData, DateTime.UtcNow, TimeSpan.FromSeconds(10)); } }
    public int FaultCount { get { lock (sync) return faults; } }
    // Which endpoint the live handle belongs to, so the pill can name what is actually recording.
    public string? OpenDeviceName { get; private set; }
    public bool FellBack { get; private set; }
    public string SelectionDetail { get; private set; } = "";
    // Outcome of the last open, for the failure dialog.
    public AudioCapture.Verdict? LastFault { get; private set; }

    internal static IReadOnlyList<MicrophoneDevice> EnumerateDevices()
    {
        var devices = new List<MicrophoneDevice>();
        for (int i = 0; i < WaveIn.DeviceCount; i++)
        {
            try { devices.Add(new MicrophoneDevice(i, WaveIn.GetCapabilities(i).ProductName)); }
            catch { /* A device can vanish between the count and the lookup. */ }
        }
        return devices;
    }

    // Opens (or re-opens) the handle for the saved device. Returns false when nothing could be
    // held; a dictation then opens its own handle instead of failing.
    public bool Start(string? microphone)
    {
        lock (sync)
        {
            if (disposed) return false;
            if (input != null && !running) CloseHandle();
            var devices = EnumerateDevices();
            var decision = MicrophoneKeepPolicy.Decide(devices, microphone, input == null ? int.MinValue : openedDevice);
            if (!decision.ShouldOpen) { Detail = decision.Detail; return input != null; }

            CloseHandle();
            var selection = MicrophoneSelection.Resolve(devices, microphone);
            try
            {
                var device = new WaveInEvent { DeviceNumber = decision.DeviceNumber, WaveFormat = new WaveFormat(16000, 16, 1), BufferMilliseconds = 50 };
                device.DataAvailable += OnData;
                device.RecordingStopped += (sender, e) => { lock (sync) { if (ReferenceEquals(sender, input)) { if (capturing) captureInterrupted = true; running = false; preRoll.DeviceClosed(); } } var source = stopped; if (source != null) source.TrySetResult(e.Exception); };
                device.StartRecording();
                input = device;
                running = true;
                preRoll.DeviceOpened();
                openedDevice = decision.DeviceNumber;
                OpenDeviceName = selection.DeviceName;
                FellBack = selection.FellBack;
                SelectionDetail = selection.Detail;
                LastFault = null;
                lastData = DateTime.UtcNow;
                faults = 0;
                nextAttemptUtc = DateTime.MinValue;
                Detail = decision.Detail;
                return true;
            }
            catch (Exception error)
            {
                faults++;
                nextAttemptUtc = DateTime.UtcNow + MicrophoneKeepPolicy.RetryDelay(faults);
                LastFault = AudioCapture.Classify(error, wasPinned: !string.IsNullOrWhiteSpace(microphone));
                Detail = LastFault.Value.Explanation;
                CloseHandle();
                return false;
            }
        }
    }

    public void EnsureRunning(string? microphone)
    {
        lock (sync)
        {
            if (disposed || capturing) return;
            if (faults > 0 && DateTime.UtcNow < nextAttemptUtc) return;
        }
        Start(microphone);
    }

    // Hands the open handle to a dictation. Returns false when there is no handle to lend, in
    // which case the caller opens its own rather than failing: the opt-out path and a device
    // that cannot be held both land here.
    public bool TryBeginCapture(string? microphone)
    {
        lock (sync)
        {
            if (disposed) return false;
            Start(microphone);
            if (input == null) { preRoll.Clear(); return false; }
            captured.SetLength(0);
            captureInterrupted = false;
            prependedBytes = preRoll.BeginCapture(captured);
            limitReached = false;
            level = 0;
            capturing = true;
            paused = false;
            firstBuffer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            stopped = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
            return true;
        }
    }

    public void SetPaused(bool value) { lock (sync) { paused = value; preRoll.SetPaused(value); if (value) level = 0; } }

    public bool LimitReached { get { lock (sync) return limitReached; } }
    public bool HasAudio { get { lock (sync) return captured.Length > 0; } }
    public int CapturedBytes { get { lock (sync) return (int)captured.Length; } }
    public int NewCapturedBytes { get { lock (sync) return Math.Max(0, (int)captured.Length - prependedBytes); } }
    public byte[] SnapshotPcm() { lock (sync) return captured.ToArray(); }
    public byte[] SnapshotFrom(int offset)
    {
        lock (sync)
        {
            int start = Math.Clamp(offset, 0, (int)captured.Length);
            int length = (int)captured.Length - start;
            var data = new byte[length];
            Buffer.BlockCopy(captured.GetBuffer(), start, data, 0, length);
            return data;
        }
    }

    // A dictation finished: stop keeping samples and hand back the audio. The handle stays open.
    public byte[] EndCapture()
    {
        lock (sync)
        {
            capturing = false;
            paused = false;
            preRoll.EndCapture();
            if (!PreRollState.HasMinimumNewAudio((int)captured.Length, prependedBytes, MinimumUsefulBytes)) throw new InvalidOperationException("Recording was too short. Please try again.");
            return WavEncoder.Encode16KhzMono(captured.ToArray());
        }
    }

    // Abandon a borrowed capture without returning or retaining its samples.
    internal void DiscardCapture()
    {
        lock (sync) { capturing = false; paused = false; preRoll.EndCapture(); if (!disposed) { captured.SetLength(0); captured.Capacity = 0; } level = 0; }
    }

    // Waits for the first buffer, so "Listening" is only shown once audio is actually flowing.
    public async Task WaitForAudioAsync(CancellationToken token)
    {
        TaskCompletionSource<bool>? first;
        lock (sync) first = firstBuffer;
        if (first == null) return;
        await first.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
    }

    private void OnData(object? sender, WaveInEventArgs e)
    {
        lastData = DateTime.UtcNow;
        if (e.BytesRecorded == 0) return;
        long energy = 0;
        int count = e.BytesRecorded / 2;
        for (int i = 0; i + 1 < e.BytesRecorded; i += 2)
        {
            int sample = (short)(e.Buffer[i] | e.Buffer[i + 1] << 8);
            energy += (long)sample * sample;
        }
        lock (sync)
        {
            if (disposed || !running || !ReferenceEquals(sender, input)) return;
            if (!capturing || paused)
            {
                level = 0;
                if (!capturing && !paused) preRoll.AddIdleAudio(e.Buffer, e.BytesRecorded);
                return;
            }
            level = count == 0 ? 0 : (int)Math.Sqrt((double)energy / count);
            int remaining = MaxBytes - (int)captured.Length;
            if (remaining > 0) captured.Write(e.Buffer, 0, Math.Min(remaining, e.BytesRecorded));
            if (e.BytesRecorded > remaining) limitReached = true;
            firstBuffer?.TrySetResult(true);
        }
    }

    private void CloseHandle()
    {
        preRoll.DeviceClosed();
        var device = input;
        input = null;
        running = false;
        openedDevice = int.MinValue;
        capturing = false;
        if (device == null) return;
        try { device.StopRecording(); } catch { /* Already stopped. */ }
        try { device.Dispose(); } catch { /* Already released. */ }
        // WinMM releases the device asynchronously; a new open issued immediately afterwards can
        // still see it as busy. There is no reliable "closed" signal, so this is a fixed pause.
        Thread.Sleep(MicrophoneKeepPolicy.ReleaseDelay);
    }

    // Releases the handle. Never while a dictation is using it: saving Settings mid-dictation
    // must not pull the microphone out from under the recording.
    public void Stop()
    {
        lock (sync) { preRoll.Clear(); if (!capturing) CloseHandle(); }
    }

    public void Dispose()
    {
        lock (sync)
        {
            if (disposed) return;
            disposed = true;
            preRoll.Clear();
            CloseHandle();
            captured.Dispose();
        }
    }
}
