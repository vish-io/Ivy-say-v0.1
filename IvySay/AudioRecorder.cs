using System.IO;
using NAudio.Wave;

namespace IvySay;
internal sealed class AudioRecorder : IDisposable
{
    private WaveInEvent input;
    private readonly MemoryStream pcm = new();
    private TaskCompletionSource<bool> firstBuffer = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private TaskCompletionSource<Exception?> stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly object sync = new();
    private bool limitReached;
    private volatile bool stopping;
    private volatile bool interrupted;
    // An unexpected stop can leave usable audio, but it may be incomplete.
    public bool CaptureInterrupted => borrowed?.CaptureInterrupted ?? interrupted;
    private volatile bool paused;
    private int level;
    // Latest microphone RMS only; not retained or sent as telemetry.
    public double Level => borrowed != null ? borrowed.Level : paused ? 0 : Math.Min(1.0, System.Threading.Volatile.Read(ref level) / 7000.0);
    // A bounded in-memory safety ceiling: over 32 minutes of 16 kHz mono PCM.
    // No audio is written to disk. The UI stops before the hard limit is reached.
    internal const int MaxBytes = 16000 * 2 * 32 * 60;
    // Which input the last recorder actually opened, and why it differs from the saved choice.
    // The pill reports this so a fallback is never silent.
    public static string LastSelectionDetail { get; private set; } = "";
    public static bool LastSelectionFellBack { get; private set; }
    // Per-instance copy: a fallback from a previous attempt must never describe this one.
    public string SelectionDetail { get; private set; } = "";
    public bool SelectionFellBack { get; private set; }

    // Public so Settings lists exactly the devices the recorder would consider.
    internal static IReadOnlyList<MicrophoneDevice> EnumerateDevices()
    {
        var devices = new List<MicrophoneDevice>();
        for (int i = 0; i < WaveIn.DeviceCount; i++)
        {
            try { devices.Add(new MicrophoneDevice(i, WaveIn.GetCapabilities(i).ProductName)); }
            catch { /* A device can disappear between DeviceCount and GetCapabilities. */ }
        }
        return devices;
    }

    // Outcome of the last device open, so the UI can explain a fallback or a failure in the
    // user's terms instead of a generic message.
    public static AudioCapture.Verdict? LastFault { get; private set; }
    private readonly bool pinnedDevice;
    // Shared handle, borrowed for this dictation when the keeper holds one. Using it means
    // there is only ever one open handle on the microphone, which is what the two-handle
    // attempt got wrong.
    private readonly MicrophoneKeeper? borrowed;
    // Which endpoint the handle in `input` actually belongs to. -1 means WAVE_MAPPER, and then a
    // "retry with the default" is pointless: it would retry the same device.
    private int openedDevice;

    public AudioRecorder(string? microphone) : this(microphone, null) { }

    public AudioRecorder(string? microphone, MicrophoneKeeper? keeper)
    {
        if (keeper != null && keeper.TryBeginCapture(microphone))
        {
            borrowed = keeper;
            pinnedDevice = false;
            SelectionDetail = keeper.SelectionDetail;
            SelectionFellBack = keeper.FellBack;
            LastSelectionDetail = keeper.SelectionDetail;
            LastSelectionFellBack = keeper.FellBack;
            LastFault = null;
            input = null!; // No handle of our own: the keeper's handle is in use.
            return;
        }
        // A saved device that has since been unplugged must not break dictation: fall back to
        // the Windows default input and say so, rather than throwing.
        var selection = MicrophoneSelection.Resolve(EnumerateDevices(), microphone);
        LastSelectionDetail = selection.Detail;
        LastSelectionFellBack = selection.FellBack;
        SelectionDetail = selection.Detail;
        SelectionFellBack = selection.FellBack;
        LastFault = null;
        pinnedDevice = !string.IsNullOrWhiteSpace(microphone);
        // No endpoint at all is not a device fault to retry: say so plainly instead of letting
        // the open fail with a driver code the user cannot act on.
        if (selection.DeviceNumber < 0 && WaveIn.DeviceCount == 0)
        {
            var none = AudioCapture.NoDevice();
            LastFault = none;
            throw new AudioCapture.AudioCaptureException(none);
        }
        input = Attach(Open(selection.DeviceNumber, pinnedDevice));
    }

    private static WaveInEvent CreateInput(int deviceNumber) =>
        new() { DeviceNumber = deviceNumber, WaveFormat = new WaveFormat(16000, 16, 1), BufferMilliseconds = 50 };

    // Wires a fresh handle's callbacks to *this* recorder. Kept separate from construction so a
    // dead handle can be replaced without rebuilding the buffers.
    private WaveInEvent Attach(WaveInEvent device)
    {
        device.RecordingStopped += (sender, e) => { if (!ReferenceEquals(sender, input)) return; if (!stopping) interrupted = true; stopped.TrySetResult(e.Exception); };
        device.DataAvailable += (_, e) => { long energy = 0; int count = e.BytesRecorded / 2; for (int i = 0; i + 1 < e.BytesRecorded; i += 2) { int sample = (short)(e.Buffer[i] | e.Buffer[i + 1] << 8); energy += (long)sample * sample; } System.Threading.Volatile.Write(ref level, count == 0 ? 0 : (int)Math.Sqrt((double)energy / count)); lock (sync) { if (!paused) { int remaining = MaxBytes - (int)pcm.Length; if (remaining > 0) pcm.Write(e.Buffer, 0, Math.Min(remaining, e.BytesRecorded)); if (e.BytesRecorded > remaining) limitReached = true; } } if (e.BytesRecorded > 0) firstBuffer.TrySetResult(true); };
        return device;
    }

    // Opens a device, retrying once through WAVE_MAPPER when a *pinned* device fails at open
    // time. A headset that is still enumerated but unusable (another app holding it, a driver
    // that refuses the format, a privacy block) used to fail every single dictation attempt.
    private WaveInEvent Open(int deviceNumber, bool pinned)
    {
        try
        {
            openedDevice = deviceNumber;
            return CreateInput(deviceNumber);
        }
        catch (Exception error)
        {
            var verdict = AudioCapture.Classify(error, wasPinned: pinned);
            LastFault = verdict;
            // Retrying with the default only makes sense when it is a different device. When the
            // open itself failed, the failure is the whole answer.
            if (deviceNumber < 0 || !verdict.CanRetryWithDefault) throw new AudioCapture.AudioCaptureException(verdict, error);
            try
            {
                LastSelectionDetail = "The selected input could not be opened, so the Windows default microphone is being used.";
                LastSelectionFellBack = true;
                SelectionDetail = LastSelectionDetail;
                SelectionFellBack = true;
                openedDevice = -1;
                return CreateInput(-1);
            }
            catch (Exception defaultError)
            {
                var defaultVerdict = AudioCapture.Classify(defaultError, wasPinned: false);
                LastFault = defaultVerdict;
                throw new AudioCapture.AudioCaptureException(defaultVerdict, defaultError);
            }
        }
    }

    // Rebuilds the handle on the Windows default input after the endpoint behind it died.
    // A microphone that has gone to sleep (USB selective suspend, a dock that idles, a driver
    // that invalidated the endpoint while Ivy Say sat unused) leaves the old handle permanently
    // unusable: only a brand-new handle can reach the device again. This is why the failure
    // showed up "after a few minutes" rather than on the first press.
    private void Reopen()
    {
        try { input.Dispose(); } catch { /* The handle is already dead. */ }
        firstBuffer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        stopped = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
        try { input = Attach(Open(-1, pinned: false)); interrupted = false; }
        catch (AudioCapture.AudioCaptureException) { throw; }
        catch (Exception error)
        {
            var verdict = AudioCapture.Classify(error, wasPinned: false);
            LastFault = verdict;
            throw new AudioCapture.AudioCaptureException(verdict, error);
        }
        // The old handle's callbacks are gone with it; the reopened one owns the new fields.
        if (LastSelectionDetail.Length == 0) LastSelectionDetail = "The Windows default microphone is being used.";
        // The reopened handle is always the Windows default, so a pinned device that died must
        // be reported as a fallback rather than silently swapped.
        if (pinnedDevice)
        {
            SelectionDetail = "Your selected input stopped responding, so the Windows default microphone is being used.";
            SelectionFellBack = true;
            LastSelectionDetail = SelectionDetail;
            LastSelectionFellBack = true;
        }
    }

    // Faults worth one fresh-handle retry: the endpoint went away or stopped responding.
    // A privacy block or a bad format fails identically on a new handle, so it is not retried.
    private static bool IsTransient(AudioCapture.Fault fault) =>
        fault is AudioCapture.Fault.DeviceRemoved or AudioCapture.Fault.Interrupted
            or AudioCapture.Fault.DeviceBusy or AudioCapture.Fault.Unknown;

    private bool TryStart()
    {
        try { input.StartRecording(); LastFault = null; return true; }
        catch (Exception error)
        {
            var verdict = AudioCapture.Classify(error, pinnedDevice);
            LastFault = verdict;
            // A pinned device that will not start: fall back to the Windows default and report it.
            // Only worth attempting when the handle is on a specific device, not already WAVE_MAPPER.
            if (openedDevice < 0 || !verdict.CanRetryWithDefault) throw new AudioCapture.AudioCaptureException(verdict, error);
            try
            {
                input.DeviceNumber = -1;
                input.StartRecording();
                openedDevice = -1;
                SelectionDetail = "The selected input would not start, so the Windows default microphone is being used.";
                SelectionFellBack = true;
                LastSelectionDetail = SelectionDetail;
                LastSelectionFellBack = true;
                LastFault = null;
                return true;
            }
            catch (Exception defaultError)
            {
                // This attempt used WAVE_MAPPER, so it is not a pinned device any more.
                var defaultVerdict = AudioCapture.Classify(defaultError, wasPinned: false);
                LastFault = defaultVerdict;
                throw new AudioCapture.AudioCaptureException(defaultVerdict, defaultError);
            }
        }
    }

    public async Task StartAsync(CancellationToken token)
    {
        // Borrowed handle: already open and running, so this only waits for audio to flow.
        if (borrowed != null)
        {
            try { await borrowed.WaitForAudioAsync(token); }
            catch (TimeoutException)
            {
                // The handle is open but silent: muted input, a privacy block, or a device that
                // is enumerated yet producing nothing. Say that, rather than blaming a key.
                var verdict = AudioCapture.Classify(new TimeoutException(), pinnedDevice);
                LastFault = verdict;
                throw new AudioCapture.AudioCaptureException(verdict);
            }
            return;
        }
        // StartRecording raises MmException for a device that opened but will not run: the
        // device was just removed, another app grabbed it, or Windows privacy settings block it.
        // Anything unclassified here used to reach the dialog as "Could not complete".
        try { TryStart(); }
        catch (AudioCapture.AudioCaptureException error) when (IsTransient(error.Verdict.Fault) && CapturedBytes == 0)
        {
            // Give a sleeping or just-replugged endpoint a moment and one fresh handle.
            await Task.Delay(TimeSpan.FromMilliseconds(300), token);
            Reopen();
            LastFault = null;
            try { TryStart(); }
            catch (AudioCapture.AudioCaptureException retry) { LastFault = retry.Verdict; throw; }
            catch (Exception retry) { var verdict = AudioCapture.Classify(retry, pinnedDevice); LastFault = verdict; throw new AudioCapture.AudioCaptureException(verdict, retry); }
        }
        Task completed = await Task.WhenAny(firstBuffer.Task, stopped.Task).WaitAsync(TimeSpan.FromSeconds(5), token);
        if (completed == stopped.Task)
        {
            Exception? error = await stopped.Task;
            var verdict = AudioCapture.Classify(error ?? new TimeoutException(), pinnedDevice);
            LastFault = verdict;
            throw new AudioCapture.AudioCaptureException(verdict, error);
        }
    }
    // The microphone handle remains open while paused, but incoming buffers are discarded.
    public void SetPaused(bool value)
    {
        if (borrowed != null) { borrowed.SetPaused(value); return; }
        lock (sync) { paused = value; if (value) System.Threading.Volatile.Write(ref level, 0); }
    }
    public byte[] SnapshotPcm() => borrowed?.SnapshotPcm() ?? SnapshotOwn();
    public byte[] SnapshotFrom(int offset)
    {
        if (borrowed != null) return borrowed.SnapshotFrom(offset);
        lock (sync)
        {
            int start = Math.Clamp(offset, 0, (int)pcm.Length);
            int length = (int)pcm.Length - start;
            var data = new byte[length];
            Buffer.BlockCopy(pcm.GetBuffer(), start, data, 0, length);
            return data;
        }
    }
    private byte[] SnapshotOwn() { lock (sync) return pcm.ToArray(); }
    public bool LimitReached { get { if (borrowed != null) return borrowed.LimitReached; lock (sync) return limitReached; } }
    public bool PreRollUsed => borrowed?.PrependedBytes > 0;
    public int CapturedBytes => borrowed?.CapturedBytes ?? CapturedOwn();
    public int NewCapturedBytes => borrowed?.NewCapturedBytes ?? CapturedOwn();
    private int CapturedOwn() { lock (sync) return (int)pcm.Length; }
    public async Task<byte[]> StopAsync()
    {
        if (borrowed != null) return borrowed.EndCapture();
        Exception? error = null;
        stopping = true;
        try { input.StopRecording(); }
        catch (Exception stopError)
        {
            // A device removed mid-recording must still yield the audio captured so far; the
            // reason is kept for diagnostics but does not discard usable audio.
            error = stopError;
            interrupted = true;
            LastFault = AudioCapture.Classify(stopError, pinnedDevice);
        }
        try
        {
            Exception? reported = await stopped.Task.WaitAsync(TimeSpan.FromSeconds(5));
            if (reported != null) { error = reported; interrupted = true; LastFault = AudioCapture.Classify(reported, pinnedDevice); }
        }
        catch (TimeoutException) { /* Stop was acknowledged by the driver path above. */ }
        if (error != null && CapturedBytes < 3200)
        {
            var verdict = LastFault ?? AudioCapture.Classify(error, pinnedDevice);
            throw new AudioCapture.AudioCaptureException(verdict, error);
        }
        lock (sync)
        {
            if (pcm.Length < 3200) throw new InvalidOperationException("Recording was too short. Please try again.");
            return WavEncoder.Encode16KhzMono(pcm.ToArray());
        }
    }
    public void Dispose()
    {
        if (borrowed != null) { borrowed.DiscardCapture(); return; } // Keep the handle, discard samples.
        // The handle may already be gone after a failed reopen; disposal must not throw while
        // the failure path is unwinding.
        try { input.Dispose(); } catch { /* Already released. */ }
        pcm.Dispose();
    }
}
