namespace IvySay;

// A task cannot gain cross-app scope after it starts. Broader capture/input and
// generative permissions are independently checked by the caller at every step.
internal static class VisualContinuationPolicy
{
    internal enum ForegroundChoice { KeepCurrent, AdoptObserved, Stop }

    // Ivy's own panel may be foreground during voice control. A different external
    // foreground must be re-observed, never silently replaced by an old target.
    internal static ForegroundChoice ChooseForeground(bool ownForeground, bool eligibleObserved, bool crossAppAllowed) =>
        ownForeground ? ForegroundChoice.KeepCurrent :
        crossAppAllowed && eligibleObserved ? ForegroundChoice.AdoptObserved : ForegroundChoice.Stop;

    internal static bool CrossAppAllowed(bool allowedAtStart, bool settingsReadable, bool allowedNow, bool sequenceNow) =>
        allowedAtStart && settingsReadable && allowedNow && sequenceNow;
}
