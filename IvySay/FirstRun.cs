namespace IvySay;

/// <summary>
/// Whether this is a brand-new install, and the one-time welcome that follows it.
///
/// The app already did the right thing on launch without a key: it opened Settings with the key
/// field expanded. That is the correct instinct — get the key, get out of the way — but it is a bad
/// first thirty seconds. The window that opens is five tabs, thirty switches and a wall of controls
/// belonging to every later decision, presented to somebody who has not yet seen the app work once.
///
/// So a first run gets a single screen with one thing to do: paste the key. Everything else the
/// first dictation can teach. The flag below is written only after that screen is dismissed, so a
/// crash or a quit halfway through simply shows it again rather than losing the only instruction.
/// </summary>
internal static class FirstRun
{
    public static bool IsWelcomeNeeded(bool keyExists, bool preferencesExist, bool alreadyWelcomed)
        => !keyExists && !preferencesExist && !alreadyWelcomed;

    // Seconds a brand-new user gets to read the two facts that matter before anything else asks
    // for their attention. Short: the welcome is a door, not a tutorial.
    public const int WelcomeWidth = 520;
    public const int WelcomeHeight = 400;
}
