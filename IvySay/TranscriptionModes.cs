namespace IvySay;

internal static class TranscriptionModes
{
    public const string Auto = "auto";
    public const string Cloud = "cloud";
    public const string Local = "local";

    public static string Normalize(string? mode) => mode is Cloud or Local ? mode : Auto;
    public static bool AllowsCloud(string? mode) => Normalize(mode) != Local;
    public static bool AllowsLocal(string? mode) => Normalize(mode) != Cloud;

    // Readiness is about having a route for the chosen language, not about owning a Groq key.
    // A local-only first run is valid when Windows has the matching speech engine.
    public static bool IsReady(Preferences preferences, bool hasKey, Func<string, bool> canUseLocal)
    {
        string mode = Normalize(preferences.TranscriptionMode);
        if (mode == Local) return canUseLocal(preferences.Language);
        if (mode == Cloud) return hasKey;
        return hasKey || canUseLocal(preferences.Language);
    }

    // The Windows recognizer consumes WAV. If a local route could be used, keep the audio
    // uncompressed so a fallback cannot fail on an Opus payload it cannot read.
    public static int CompressionFor(Preferences preferences, int configured, Func<string, bool> canUseLocal) =>
        AllowsLocal(preferences.TranscriptionMode) && canUseLocal(preferences.Language) ? 0 : configured;
}

internal interface ITranscriptionEngineInfo
{
    TranscriptionEngine LastEngine { get; }
}

internal enum TranscriptionEngine { None, Cloud, WindowsSpeech }

internal sealed class LocalSpeechException : Exception
{
    public LocalSpeechException(string message) : base(message) { }
}
