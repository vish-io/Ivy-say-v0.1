using System.IO;
using System.Text.Json;

namespace IvySay;

// Local only: a bounded, anonymous opt-in observation. We never infer actions that occurred
// before consent. "Day 7" means a return at least seven days after the observation began.
internal sealed record ActivationProgress(DateTime StartedUtc, DateTime? KeyReadyUtc = null,
    DateTime? FirstDictationUtc = null, DateTime? ReturnedDay7Utc = null)
{
    internal ActivationProgress Observe(DateTime now, bool keyReady, bool dictationSucceeded)
    {
        now = now.ToUniversalTime();
        if (now < StartedUtc) return this; // Clock changed: do not manufacture a return.
        return this with {
            KeyReadyUtc = KeyReadyUtc ?? (keyReady ? now : null),
            FirstDictationUtc = FirstDictationUtc ?? (dictationSucceeded ? now : null),
            ReturnedDay7Utc = ReturnedDay7Utc ?? (now - StartedUtc >= TimeSpan.FromDays(7) ? now : null)
        };
    }
}
internal static class LocalActivation
{
    private static readonly object Gate = new();
    private static string FilePath => Path.Combine(Diagnostics.DirectoryPath, "activation.json");
    internal static void Observe(bool keyReady, bool dictationSucceeded = false)
    {
        try
        {
            if (!Preferences.TryLoad(out var preferences) || !preferences.DiagnosticsEnabled) return;
            lock (Gate)
            {
                var now = DateTime.UtcNow;
                var progress = ReadCore() ?? new ActivationProgress(now);
                var next = progress.Observe(now, keyReady, dictationSucceeded);
                if (next == progress && File.Exists(FilePath)) return;
                Directory.CreateDirectory(Diagnostics.DirectoryPath);
                string temp = FilePath + ".tmp";
                try { File.WriteAllText(temp, JsonSerializer.Serialize(next)); File.Move(temp, FilePath, true); }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
        }
        catch { /* Local support data must never interrupt dictation. */ }
    }
    internal static ActivationProgress? Read() { try { lock (Gate) return ReadCore(); } catch { return null; } }
    private static ActivationProgress? ReadCore()
    {
        if (!File.Exists(FilePath) || new FileInfo(FilePath).Length > 4096) return null;
        var p = JsonSerializer.Deserialize<ActivationProgress>(File.ReadAllText(FilePath));
        return p is { StartedUtc.Year: >= 2000 and <= 9998 } ? p : null;
    }
    internal static void Clear() { lock (Gate) { if (File.Exists(FilePath)) File.Delete(FilePath); } }
}
