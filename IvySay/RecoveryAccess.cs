namespace IvySay;

// How the user always has a way back in, independent of the pill window.
//
// The pill is one WPF window. A stuck topmost window, a monitor that was unplugged while
// the pill sat on it, a remote-desktop session with a different display layout, or a
// render failure can all leave it invisible or unreachable even though the process is
// healthy. The menu shortcut registered by MainWindow and the notification-area icon are
// what make that recoverable, so neither may depend on the pill being visible or correct.
internal static class RecoveryAccess
{
    // Ctrl+Alt+Win+I. Deliberately not derived from the user's dictation shortcut, which
    // they may set to almost anything, and distinct from every secondary shortcut.
    public const uint MenuModifiers = Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_WIN | Native.MOD_NOREPEAT;
    public const uint MenuKey = 0x49;

    // Shown in the tray tooltip and Settings so the user can find it without the pill.
    public const string MenuShortcutLabel = "Ctrl + Alt + Win + I";

    public sealed record Rect(int X, int Y, int Width, int Height)
    {
        public int Right => X + Width;
        public int Bottom => Y + Height;
        public bool IsEmpty => Width <= 0 || Height <= 0;
    }

    // The pill counts as reachable only when it is visible and overlaps an installed
    // monitor. A zero-size or off-screen window needs the menu fallback to be loud.
    public static bool NeedsFallback(bool pillVisible, Rect? windowBounds, IReadOnlyList<Rect> screens)
    {
        if (!pillVisible || windowBounds is not { } bounds || bounds.IsEmpty) return true;
        return !IsUsablePosition(bounds, screens);
    }

    // True when the saved position is usable on one of the installed monitors.
    public static bool IsUsablePosition(Rect pill, IReadOnlyList<Rect> screens) =>
        !pill.IsEmpty && screens.Any(screen =>
        {
            // Require the full interactive width and most of the height, not a sliver that
            // can only be recovered by dragging. A small top-edge overhang is tolerated.
            int overlapWidth = Math.Max(0, Math.Min(pill.Right, screen.Right) - Math.Max(pill.X, screen.X));
            int overlapHeight = Math.Max(0, Math.Min(pill.Bottom, screen.Bottom) - Math.Max(pill.Y, screen.Y));
            return overlapWidth >= Math.Min(pill.Width, screen.Width) &&
                   overlapHeight >= Math.Min(pill.Height, screen.Height) * 3 / 4;
        });
}
