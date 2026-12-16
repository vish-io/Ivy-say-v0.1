namespace IvySay;

// A task cannot gain cross-app scope after it starts. Broader capture/input and
// generative permissions are independently checked by the caller at every step.
internal static class VisualContinuationPolicy
{
    internal static bool CrossAppAllowed(bool allowedAtStart, bool settingsReadable, bool allowedNow, bool sequenceNow) =>
        allowedAtStart && settingsReadable && allowedNow && sequenceNow;
}
