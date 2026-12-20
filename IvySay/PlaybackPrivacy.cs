namespace IvySay;

// A pre-roll capture must not be given to the diagnostic or review playback windows.
internal static class PlaybackPrivacy
{
    internal const string UnavailableMessage = "Playback is unavailable because pre-roll was used.";
    // Null means pre-roll was used, so playback must be unavailable.
    internal static byte[]? ForWindow(byte[] wav, bool preRollUsed) => preRollUsed ? null : wav;
}
