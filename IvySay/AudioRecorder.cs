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

    public AudioRecorder(string? microphone)
    {
        // A saved device that has since been unplugged must not break dictation: fall back to
        // the Windows default input and say so, rather than throwing.
        var selection = MicrophoneSelection.Resolve(EnumerateDevices(), microphone);
        LastSelectionDetail = selection.Detail;
        LastSelectionFellBack = selection.FellBack;
        input = new WaveInEvent { DeviceNumber = selection.DeviceNumber, WaveFormat = new WaveFormat(16000, 16, 1), BufferMilliseconds = 50 };
        input.DataAvailable += (_, e) => { long energy = 0; int count = e.BytesRecorded / 2; for (int i = 0; i + 1 < e.BytesRecorded; i += 2) { int sample = (short)(e.Buffer[i] | e.Buffer[i + 1] << 8); energy += (long)sample * sample; } System.Threading.Volatile.Write(ref level, count == 0 ? 0 : (int)Math.Sqrt((double)energy / count)); lock (sync) { int remaining = MaxBytes - (int)pcm.Length; if (remaining > 0) pcm.Write(e.Buffer, 0, Math.Min(remaining, e.BytesRecorded)); if (e.BytesRecorded > remaining) limitReached = true; } if (e.BytesRecorded > 0) firstBuffer.TrySetResult(true); };
        input.RecordingStopped += (_, e) => stopped.TrySetResult(e.Exception);
    }
    public async Task StartAsync(CancellationToken token)
    {
        input.StartRecording();
        Task completed = await Task.WhenAny(firstBuffer.Task, stopped.Task).WaitAsync(TimeSpan.FromSeconds(5), token);
        if (completed == stopped.Task)
        {
            Exception? error = await stopped.Task;
            throw new InvalidOperationException("Microphone stopped before recording began. Check the selected input and Windows permissions.", error);
        }
    }
    public byte[] SnapshotPcm() { lock (sync) return pcm.ToArray(); }
    public async Task<byte[]> StopAsync()
    {
        input.StopRecording();
        Exception? error = await stopped.Task.WaitAsync(TimeSpan.FromSeconds(5));
        if (error != null) throw new InvalidOperationException("Microphone recording failed.", error);
        lock (sync)
        {
            if (limitReached) throw new InvalidOperationException("Recording exceeded the two-minute limit. Please try a shorter dictation.");
            if (pcm.Length < 3200) throw new InvalidOperationException("Recording was too short. Please try again.");
            return WavEncoder.Encode16KhzMono(pcm.ToArray());
        }
    }
    public void Dispose() { input.Dispose(); pcm.Dispose(); }
}
