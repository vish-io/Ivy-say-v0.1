namespace IvySay;

/// <summary>
/// Whether to offer "check each dictation before it's typed" after the user has had to recover text.
///
/// Right now the escape hatch for a bad insertion lives under a paragraph in Advanced, called
/// "How should Ivy Say insert text?". Nobody finds it at the moment they need it. But offering it
/// unprompted on the first launch would scare people away from a product whose whole promise is
/// that it just types.
///
/// The moment somebody actually needs it is the moment they have already lost text once — the pill
/// said "needs a quick look" and they went looking for what to do. That is the only moment this is
/// offered, and it is offered exactly once, so it can never become a nag.
/// </summary>
internal static class ReviewOffer
{
    // Shown at most once per installation. A second offer to slow the app down, after the first
    // was declined, would read as the app arguing with the user.
    public static bool ShouldOffer(bool alreadyOffered, bool alreadyReviewing, bool hasRecoveredText)
        => hasRecoveredText && !alreadyOffered && !alreadyReviewing;
}
