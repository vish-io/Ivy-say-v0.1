namespace IvySay;

// App-only bridge to the Windows speech engine. Keeping the decision table above free of
// System.Speech lets the unit tests exercise modes and fallbacks without a desktop.
internal static class TranscriptionSetup
{
    public static bool IsReady(Preferences preferences, bool hasKey) =>
        TranscriptionModes.IsReady(preferences, hasKey, LocalSpeechModels.CanHandle);

    public static int CompressionFor(Preferences preferences, int configured) =>
        TranscriptionModes.CompressionFor(preferences, configured, LocalSpeechModels.CanHandle);
}

