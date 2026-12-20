using System.IO;

namespace IvySay;

// Owned and synchronized by MicrophoneKeeper. The buffer is never exposed to a network or file API.
internal sealed class PreRollState
{
    private readonly PreRollBuffer buffer = new();
    private bool enabled, suspended, handleOpen, capturing, paused;
    internal bool Active => enabled && !suspended && handleOpen && !capturing && !paused;
    internal int Count => buffer.Count;

    internal void SetEnabled(bool value) { enabled = value; if (!value) buffer.Clear(); }
    internal void DeviceOpened() { buffer.Clear(); handleOpen = true; }
    internal void DeviceClosed() { buffer.Clear(); handleOpen = false; }
    internal void Suspend() { suspended = true; buffer.Clear(); }
    internal void Resume() { suspended = false; }
    internal void Clear() => buffer.Clear();
    internal void SetPaused(bool value) { paused = value; if (value) buffer.Clear(); }
    internal void AddIdleAudio(byte[] audio, int length) { if (Active) buffer.Append(audio, length); }

    internal int BeginCapture(Stream capture)
    {
        int count = Active ? buffer.ConsumeInto(capture) : 0;
        buffer.Clear();
        capturing = true;
        suspended = true;
        paused = false;
        return count;
    }
    internal void EndCapture() { buffer.Clear(); capturing = false; paused = false; }
    internal static bool HasMinimumNewAudio(int capturedBytes, int prependedBytes, int minimumBytes) =>
        capturedBytes - prependedBytes >= minimumBytes;
}
