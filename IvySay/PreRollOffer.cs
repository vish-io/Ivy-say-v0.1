namespace IvySay;

internal static class PreRollOffer
{
    internal static bool ShouldOffer(bool complained, Preferences preferences) =>
        complained && !preferences.PreRollOfferSeen && !preferences.PreRollEnabled;

    internal static bool ShowMenu(Preferences preferences, bool recordingOrProcessing, bool offerPending) =>
        !recordingOrProcessing && !offerPending && ShouldOffer(true, preferences);

    // A decision is made only when the offer has been accepted or dismissed. The keeper is
    // deliberately not changed: enabling that separate setting always requires user consent.
    internal static void RecordDecision(Preferences preferences, bool accepted)
    {
        preferences.PreRollOfferSeen = true;
        if (accepted) preferences.PreRollEnabled = true;
    }
}
