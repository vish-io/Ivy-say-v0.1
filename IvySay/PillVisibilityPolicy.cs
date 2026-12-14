namespace IvySay;
internal static class PillVisibilityPolicy
{
    // The pill floats above the taskbar at the bottom of the screen, so it never sits over the
    // line being typed. It collapses to a small bar when idle and expands when active; the
    // "hide when idle" preference now means "hide the bar entirely when not in use".
    public static bool ShouldHide(bool hideWhenIdle, bool hotkeyAvailable, bool recording, bool busy, bool settingsOpen, bool notificationAvailable) =>
        hideWhenIdle && hotkeyAvailable && notificationAvailable && !recording && !busy && !settingsOpen;

    // Collapsed while idle and healthy; expanded for every active state.
    public static bool IsCollapsed(string visualState, bool hideWhenIdle, bool hotkeyAvailable, bool notificationAvailable) =>
        visualState == "idle" && !hideWhenIdle && hotkeyAvailable && notificationAvailable;
}
