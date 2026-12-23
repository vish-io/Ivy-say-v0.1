namespace IvySay;

// Capture can finish with usable audio without being complete. Never insert such a transcript
// automatically, even when every transcription chunk itself succeeded.
internal static class CaptureReview
{
    internal static string? Explanation(bool safetyStop, bool byteLimit, bool interrupted, bool uncertainChunks)
    {
        if (safetyStop || byteLimit)
            return "The recording reached its memory limit and may be cut off. Nothing was inserted. Review your words before copying.";
        if (interrupted)
            return "The microphone stopped unexpectedly. The recording may be incomplete. Nothing was inserted. Review your words before copying.";
        if (uncertainChunks)
            return "Some audio segments could not be joined confidently or transcribed. Nothing was inserted. Review the marked sections before copying.";
        return null;
    }
}
