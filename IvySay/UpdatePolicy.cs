namespace IvySay;

internal static class UpdatePolicy
{
    // Updating never closes a window or destroys a recoverable dictation.
    public static bool CanInstall(bool staged, bool busy, bool recording, bool held, bool capturing, bool recovery, bool otherWindow, bool idle)
        => staged && !busy && !recording && !held && !capturing && !recovery && !otherWindow && idle;

    // How long the whole system must be untouched before Ivy Say replaces itself.
    //
    // This was one full minute, polled every fifteen seconds, and it is why updates reached some
    // users and not others: a person who types, dictates or moves the mouse more often than once
    // a minute never presents a qualifying moment, so the app kept a verified installer staged and
    // never used it. Reported as "it never updates by itself". The checks above are what keep an
    // install from interrupting anything; this threshold only decides when replacing the app
    // underneath the user is polite. Fifteen seconds is long enough not to grab the machine
    // mid-keystroke and short enough that an ordinary pause qualifies.
    public const int IdleThresholdSeconds = 15;
}
