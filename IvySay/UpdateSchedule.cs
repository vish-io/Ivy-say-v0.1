namespace IvySay;

// When to look for an update again.
//
// This was a fixed three-minute timer, and that was wrong in both directions. Offline moments,
// GitHub rate limits, sleep/resume and the hourly reality of a laptop lid all raced a constant
// retry: a machine that happened to be asleep every three minutes never checked, and a check that
// failed at minute three waited a full three minutes to notice the network had come back.
//
// The schedule now widens while nothing changes (3, 3, 6, 12, then 30 minutes) and collapses back
// to the base interval the moment a check fails, because a failure means "ask again soon", not
// "nothing to see here". Anything the user does resets it, since a user who opens Settings or
// looks at the pill is a user who is present and may well be waiting for an update.
internal static class UpdateSchedule
{
    public static readonly TimeSpan Base = TimeSpan.FromMinutes(3);

    private static readonly TimeSpan[] Steps =
    {
        Base, Base, TimeSpan.FromMinutes(6), TimeSpan.FromMinutes(12), TimeSpan.FromMinutes(30)
    };

    public static TimeSpan Interval(int quietChecks, bool retryAfterFailure) =>
        retryAfterFailure ? Base : Steps[Math.Clamp(quietChecks, 0, Steps.Length - 1)];

    // Elapsed-time comparison rather than a countdown: a machine that slept for six hours is due
    // immediately on wake, instead of sleeping through the interval it missed.
    public static bool Due(DateTime lastCheckUtc, DateTime nowUtc, TimeSpan interval) =>
        nowUtc < lastCheckUtc || nowUtc - lastCheckUtc >= interval;

    // Network notifications can repeat rapidly, and "network available" does not mean
    // GitHub or DNS is reachable. Coalesce them and keep the normal timer as a fallback.
    public static bool RecoverySignalDue(DateTime lastCheckUtc, DateTime nowUtc, bool retryAfterFailure) =>
        retryAfterFailure && (nowUtc < lastCheckUtc || nowUtc - lastCheckUtc >= TimeSpan.FromSeconds(15));

    // The next quiet-check index: unchanged when a check found something, incremented when it did
    // not, so a long-idle machine polls less and a release is still noticed within half an hour.
    public static int NextQuietCount(int quietChecks, bool foundSomething) =>
        foundSomething ? 0 : Math.Min(quietChecks + 1, Steps.Length - 1);
}
