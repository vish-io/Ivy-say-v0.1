using System.IO;
using NAudio.Wave;

namespace IvySay;
internal sealed class AudioRecorder : IDisposable
{
    private readonly WaveInEvent input;
    private readonly MemoryStream pcm = new();
    private readonly TaskCompletionSource<bool> firstBuffer = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<Exception?> stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly object sync = new();
    private bool limitReached;
    private int level;
    // Latest microphone RMS only; not retained or sent as telemetry.
    public double Level => Math.Min(1.0, System.Threading.Volatile.Read(ref level) / 7000.0);
    // Bound memory usage and upload size to two minutes of 16 kHz mono PCM.
    private const int MaxBytes = 16000 * 2 * 120;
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

    public AudioRecorder(string? microphone)
    {
        // A saved device that has since been unplugged must not break dictation: fall back to
        // the Windows default input and say so, rather than throwing.
        var selection = MicrophoneSelection.Resolve(EnumerateDevices(), microphone);
        LastSelectionDetail = selection.Detail;
        LastSelectionFellBack = selection.FellBack;
        SelectionDetail = selection.Detail;
        SelectionFellBack = selection.FellBack;
        LastFault = null;
        pinnedDevice = !string.IsNullOrWhiteSpace(microphone);
        input = Open(selection.DeviceNumber, pinnedDevice);
        input.DataAvailable += (_, e) => { long energy = 0; int count = e.BytesRecorded / 2; for (int i = 0; i + 1 < e.BytesRecorded; i += 2) { int sample = (short)(e.Buffer[i] | e.Buffer[i + 1] << 8); energy += (long)sample * sample; } System.Threading.Volatile.Write(ref level, count == 0 ? 0 : (int)Math.Sqrt((double)energy / count)); lock (sync) { int remaining = MaxBytes - (int)pcm.Length; if (remaining > 0) pcm.Write(e.Buffer, 0, Math.Min(remaining, e.BytesRecorded)); if (e.BytesRecorded > remaining) limitReached = true; } if (e.BytesRecorded > 0) firstBuffer.TrySetResult(true); };
        input.RecordingStopped += (_, e) => stopped.TrySetResult(e.Exception);
    }

    // Opens a device, retrying once through WAVE_MAPPER when a *pinned* device fails at open
    // time. A headset that is still enumerated but unusable (another app holding it, a driver
    // that refuses the format, a privacy block) used to fail every single dictation attempt.
    private WaveInEvent Open(int deviceNumber, bool pinned)
    {
        try
        {
            return new WaveInEvent { DeviceNumber = deviceNumber, WaveFormat = new WaveFormat(16000, 16, 1), BufferMilliseconds = 50 };
        }
        catch (Exception error) when (deviceNumber >= 0)
        {
            var verdict = AudioCapture.Classify(error, wasPinned: pinned);
            // Retrying with the default only makes sense when it is a different device.
            LastFault = verdict;
            if (!verdict.CanRetryWithDefault) throw new InvalidOperationException(verdict.Explanation, error);
            try
            {
                var fallback = new WaveInEvent { DeviceNumber = -1, WaveFormat = new WaveFormat(16000, 16, 1), BufferMilliseconds = 50 };
                LastSelectionDetail = "The selected input could not be opened, so the Windows default microphone is being used.";
                LastSelectionFellBack = true;
                SelectionDetail = LastSelectionDetail;
                SelectionFellBack = true;
                return fallback;
            }
            catch (Exception defaultError)
            {
                var defaultVerdict = AudioCapture.Classify(defaultError, wasPinned: false);
                LastFault = defaultVerdict;
                throw new InvalidOperationException(defaultVerdict.Explanation, defaultError);
            }
        }
    }
    public async Task StartAsync(CancellationToken token)
    {
        // StartRecording raises MmException for a device that opened but will not run: the
        // device was just removed, another app grabbed it, or Windows privacy settings block
        // it. This was previously unhandled, so it fell through to the generic "Could not
        // complete. Check your microphone, key, and network connection" dialog on every retry.
        try { input.StartRecording(); }
        catch (Exception error)
        {
            var verdict = AudioCapture.Classify(error, pinnedDevice);
            LastFault = verdict;
            if (!verdict.CanRetryWithDefault) throw new InvalidOperationException(verdict.Explanation, error);
            // The user pinned a device that will not start; fall back to the Windows default and
            // report it, exactly as the open-time path does.
            try
            {
                input.DeviceNumber = -1;
                input.StartRecording();
                SelectionDetail = "The selected input would not start, so the Windows default microphone is being used.";
                SelectionFellBack = true;
                LastSelectionDetail = SelectionDetail;
                LastSelectionFellBack = true;
            }
            catch (Exception defaultError)
            {
                var defaultVerdict = AudioCapture.Classify(defaultError, pinnedDevice);
                LastFault = defaultVerdict;
                throw new InvalidOperationException(defaultVerdict.Explanation, defaultError);
            }
        }
        Task completed = await Task.WhenAny(firstBuffer.Task, stopped.Task).WaitAsync(TimeSpan.FromSeconds(5), token);
        if (completed == stopped.Task)
        {
            Exception? error = await stopped.Task;
            var verdict = AudioCapture.Classify(error ?? new TimeoutException(), pinnedDevice);
            LastFault = verdict;
            throw new InvalidOperationException(verdict.Explanation, error);
        }
    }
    public byte[] SnapshotPcm() { lock (sync) return pcm.ToArray(); }
    public int CapturedBytes { get { lock (sync) return (int)pcm.Length; } }
    public async Task<byte[]> StopAsync()
    {
        Exception? error = null;
        try { input.StopRecording(); }
        catch (Exception stopError)
        {
            // A device removed mid-recording must still yield the audio captured so far; the
            // reason is kept for diagnostics but does not discard usable audio.
            error = stopError;
            LastFault = AudioCapture.Classify(stopError, pinnedDevice);
        }
        try
        {
            Exception? reported = await stopped.Task.WaitAsync(TimeSpan.FromSeconds(5));
            if (reported != null) { error = reported; LastFault = AudioCapture.Classify(reported, pinnedDevice); }
        }
        catch (TimeoutException) { /* Stop was acknowledged by the driver path above. */ }
        if (error != null && CapturedBytes < 3200)
        {
            var verdict = LastFault ?? AudioCapture.Classify(error, pinnedDevice);
            throw new InvalidOperationException(verdict.Explanation, error);
        }
        lock (sync)
        {
            if (limitReached) throw new InvalidOperationException("Recording exceeded the two-minute limit. Please try a shorter dictation.");
            if (pcm.Length < 3200) throw new InvalidOperationException("Recording was too short. Please try again.");
            return WavEncoder.Encode16KhzMono(pcm.ToArray());
        }
    }
    public void Dispose() { input.Dispose(); pcm.Dispose(); }
}
