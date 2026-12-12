namespace IvySay;

// Explains a recording that ended before it carried usable speech.
//
// The common case is not a broken microphone: it is a tap of the shortcut that starts and
// stops dictation immediately, or a stop pressed while the start chime is still playing.
// Both produce a few hundred milliseconds of beep and room tone. The old single message
// ("Check your microphone, key, and network connection") was wrong for every one of these,
// and because it fired on prepare/stop it appeared on every attempt.
internal static class ShortRecordingGuide
{
    internal enum Cause
    {
        NothingRecorded,
        StartsAndStopsImmediately,
        StopTooSoon,
        StartChimeOnly,
    }

    internal readonly record struct Advice(Cause Cause, string Explanation);

    // durationMs: how long the recorder actually ran, whether or not samples arrived.
    // capturedMs: how much audio reached the recorder (may be shorter than durationMs).
    internal static Advice Explain(double durationMs, int capturedBytes)
    {
        if (capturedBytes <= 0)
            return new(Cause.NothingRecorded,
                "No audio reached Ivy Say. Check that the microphone is not muted and that Windows allows microphone access.");

        double capturedMs = capturedBytes / 32d; // 16 kHz, 16-bit mono = 32 bytes per millisecond
        if (durationMs < 400)
            return new(Cause.StartsAndStopsImmediately,
                "That was a tap, not a dictation. Press the shortcut once to start, speak, then press it again to finish.");
        if (capturedMs < 700)
            return new(Cause.StopTooSoon,
                "Recording stopped almost immediately. Hold the shortcut while you speak, or press it again only once you have finished talking.");
        return new(Cause.StartChimeOnly,
            "Only the start sound was captured. Speak after you see Listening, then press the shortcut again to finish.");
    }

    // 0.1 s of 16 kHz 16-bit mono, the floor below which no transcript is plausible.
    internal const int MinimumUsefulBytes = 3200;
}
