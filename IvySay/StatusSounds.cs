using NAudio.Wave;
using System.IO;
namespace IvySay;
// The only sound Ivy Say makes is the cue that the microphone is live ("turn on").
//
// It used to also play a warm two-tone bell for every outcome — landed, failed, cut off,
// only filler captured, undone. Those play *after* listening has stopped, so a user never needs
// them to know the mic is on, and a wrong "mic off" tone is worse than none: it reads as a
// failure even when the text landed. One short, gentle, rising chime at the start is the
// whole audio contract. See ProductDefaults.StatusSounds.
internal static class StatusSounds
{
    // The turn-on cue: a soft, gently overlapping two-note chime.
    public static void PlayStart(bool enabled) => _ = PlayStartAsync(enabled, CancellationToken.None);

    // Confirmation needs to know when the mic-on cue has finished, so the next spoken word is
    // not clipped and the chime itself is excluded from the reply sent for transcription.
    internal static Task<bool> PlayStartAsync(bool enabled, CancellationToken token)
    {
        if (!enabled) return Task.FromResult(false);
        return Task.Run(() =>
        {
            try
            {
                token.ThrowIfCancellationRequested();
                const int rate = 22050;
                const double duration = 0.24;
                int length = (int)(rate * duration);
                byte[] pcm = new byte[length * 2];
                for (int i = 0; i < length; i++)
                {
                    double t = i / (double)rate;
                    double first = Note(t, 329.63, 0.20);
                    double second = Note(t - 0.07, 392.00, 0.17);
                    double fadeEnd = Math.Clamp((duration - t) / 0.025, 0, 1);
                    short sample = (short)(420 * (first + 0.65 * second) * fadeEnd);
                    pcm[i * 2] = (byte)sample; pcm[i * 2 + 1] = (byte)(sample >> 8);
                }
                using var output = new WaveOutEvent { DesiredLatency = 80 };
                using var stream = new RawSourceWaveStream(new MemoryStream(pcm), new WaveFormat(rate, 16, 1));
                output.Init(stream); output.Play();
                while (output.PlaybackState == PlaybackState.Playing) { token.ThrowIfCancellationRequested(); Thread.Sleep(20); }
                token.ThrowIfCancellationRequested();
                return true;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch { return false; }
        }, token);
    }
    private static double Note(double t, double pitch, double length)
    {
        if (t < 0 || t >= length) return 0;
        double attack = Math.Min(1, t / 0.03);
        double release = Math.Min(1, (length - t) / 0.06);
        double envelope = attack * release * Math.Exp(-3 * t);
        return envelope * (Math.Sin(2 * Math.PI * pitch * t) + 0.08 * Math.Sin(4 * Math.PI * pitch * t));
    }

}
