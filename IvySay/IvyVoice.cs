using NAudio.Wave;
using System.IO;

namespace IvySay;

// All requests and Stop are made on the WPF dispatcher. Playback preparation is off-thread;
// the generation counter prevents an old task from starting after dictation begins.
internal static class IvyVoice
{
    private static readonly object Gate = new();
    private static int generation;
    private static WaveOutEvent? output;
    private static DateTime lastPlayed = DateTime.MinValue;
    internal static Func<bool>? IsBlocked { get; set; }
    internal static void Play(IvyMood mood, bool hover = false, bool preview = false, bool idle = false)
    {
        var p = Preferences.Load();
        if (!IvyVoicePolicy.Allowed(IsBlocked?.Invoke() != false, p.IvyVoiceEnabled, p.IvyVoiceQuiet, p.IvyVoiceInteractions, p.IvyVoiceHover, hover, preview, p.IvyVoiceIdle, idle)) return;
        if (!preview && DateTime.UtcNow - lastPlayed < TimeSpan.FromSeconds(hover ? 15 : 3)) return;
        lastPlayed = DateTime.UtcNow;
        Stop();
        int ticket; lock (Gate) ticket = generation;
        double volume = p.IvyVoiceVolume / 100.0;
        _ = Task.Run(() =>
        {
            try
            {
                short[] samples = IvyVoiceSynth.Render(mood, 0, volume);
                byte[] bytes = new byte[samples.Length * 2]; Buffer.BlockCopy(samples, 0, bytes, 0, bytes.Length);
                using var stream = new RawSourceWaveStream(new MemoryStream(bytes), new WaveFormat(IvyVoiceSynth.SampleRate, 16, 1));
                using var player = new WaveOutEvent { DesiredLatency = 80 };
                lock (Gate)
                {
                    if (ticket != generation) return;
                    player.Init(stream); output = player; player.Play();
                }
                while (player.PlaybackState == PlaybackState.Playing) Thread.Sleep(20);
                lock (Gate) { if (ReferenceEquals(output, player)) output = null; }
            }
            catch { /* Optional audio must never interrupt dictation. */ }
        });
    }
    internal static void Stop()
    {
        lock (Gate) { generation++; try { output?.Stop(); } catch { } output = null; }
    }
}
