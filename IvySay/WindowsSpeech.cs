using System.Speech.Synthesis;
using NAudio.CoreAudioApi;

namespace IvySay;

internal static class WindowsSpeech
{
    internal static async Task SpeakAsync(string text, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        // Do not start voice confirmation if the normal output device is muted or absent.
        using (var devices = new MMDeviceEnumerator())
        using (var device = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia))
            if (device.AudioEndpointVolume.Mute || device.AudioEndpointVolume.MasterVolumeLevelScalar <= 0.001f)
                throw new InvalidOperationException("Windows audio is muted.");
        using var synth = new SpeechSynthesizer(); // Uses the Windows SAPI default voice.
        var finished = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        synth.SpeakCompleted += (_, e) => {
            if (e.Cancelled) finished.TrySetCanceled();
            else if (e.Error != null) finished.TrySetException(e.Error);
            else finished.TrySetResult(true);
        };
        var gate = new object();
        using var registration = token.Register(() => { lock (gate) { try { synth.SpeakAsyncCancelAll(); } catch { } finished.TrySetCanceled(token); } });
        lock (gate) { token.ThrowIfCancellationRequested(); synth.SpeakAsync(text); }
        await finished.Task.WaitAsync(TimeSpan.FromSeconds(15), token);
    }
}
