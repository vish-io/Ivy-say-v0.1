namespace IvySay;

internal static class UpdatePolicy
{
    // Updating never closes a window or destroys a recoverable dictation.
    public static bool CanInstall(bool staged, bool busy, bool recording, bool held, bool capturing, bool recovery, bool otherWindow, bool idle)
        => staged && !busy && !recording && !held && !capturing && !recovery && !otherWindow && idle;
}
