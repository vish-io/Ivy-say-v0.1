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
    // The turn-on cue: a soft rising two-tone chime, quieter and shorter than a bell.
    public static void PlayStart(bool enabled)
    {
        if (!enabled) return;
        _ = Task.Run(() =>
        {
            try
            {
                const int rate = 22050;
                // 0.18 s: two short notes, a fourth apart, so it reads as "listening" not "alarm".
                int length = (int)(rate * 0.18);
                byte[] pcm = new byte[length * 2];
                for (int i = 0; i < length; i++)
                {
                    double t = i / (double)rate;
                    // First note for 60 ms, then a step up; each note fades in and out so the
                    // step does not click.
                    bool second = t >= 0.07;
                    double noteT = second ? t - 0.07 : t;
                    double noteLen = second ? 0.11 : 0.07;
                    double fadeIn = Math.Min(1, noteT / 0.012);
                    double fadeOut = Math.Min(1, Math.Max(0, noteLen - noteT) / 0.03);
                    double envelope = Math.Max(0, fadeIn * fadeOut);
                    double fundamental = second ? 523.25 : 392.0; // G4 -> C5
                    double tone = Math.Sin(2 * Math.PI * fundamental * t) + 0.15 * Math.Sin(2 * Math.PI * fundamental * 2 * t);
                    short sample = (short)(700 * envelope * tone);
                    pcm[i * 2] = (byte)sample; pcm[i * 2 + 1] = (byte)(sample >> 8);
                }
                using var output = new WaveOutEvent { DesiredLatency = 80 };
                using var stream = new RawSourceWaveStream(new MemoryStream(pcm), new WaveFormat(rate, 16, 1));
                output.Init(stream); output.Play();
                while (output.PlaybackState == PlaybackState.Playing) Thread.Sleep(20);
            }
            catch { /* Audio feedback is optional and must never interrupt dictation. */ }
        });
    }
}
