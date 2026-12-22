namespace IvySay;

// Geometry for the floating pill, and its morph between the resting mark and the full pill.
//
// Collapsed, Ivy is a small capsule sitting at the bottom of the working area, just above the
// taskbar: the mock's "Floating Pill (Always Dark Palette, Bottom Center)". Active, it becomes
// the full pill. The window itself is never resized: it is one fixed box that holds the largest
// state, and the visible surface animates inside it. That keeps the animation smooth (no per-frame
// window moves or hit-test changes) and keeps the pill's screen anchor fixed while it grows and
// shrinks around that anchor.
internal static class IslandGeometry
{
    // Surface sizes in device independent pixels at 100% scaling.
    // The resting mark is the mock's idle leaf bud: a 48 x 16 capsule holding one 12 x 6 leaf, so
    // it reads as a bud with a leaf in it rather than as a sliver.
    public const double CollapsedWidth = 48;
    public const double CollapsedHeight = 16;
    public const double CollapsedRadius = CollapsedHeight / 2;
    // The open pill is the mock's 44 px listening pill (h-11): a tone chip, the wave, the timer
    // and the amber stop, with 12 px of inset at each end.
    public const double ExpandedHeight = 44;
    // The sent pill is the mock's shorter 36 px confirmation (h-9): a leaf and "Sent · 1.4s",
    // with no wave, chip or stop, so it needs less height than the working pill. It rests on the
    // same bottom line, so the pill shrinks into the confirmation instead of jumping to it.
    public const double SentHeight = 36;

    // A finished dictation holds its result on screen for a moment, then rests back to the bar.
    // Short enough to feel like a settled state rather than a stuck one.
    public static readonly TimeSpan RestAfterInsertion = TimeSpan.FromMilliseconds(600);
    // Everything else (idle, nothing to report) keeps the old, calmer delay.
    public static readonly TimeSpan RestWhenIdle = TimeSpan.FromSeconds(5);
    // The morph itself. The return is quicker than the arrival so the bar appears to settle.
    //
    // These are noticeably longer than the 360/240 ms they replace, and that is the point: a
    // shape that has to travel 34 px of height in under a third of a second is moving fast enough
    // that the eye cannot follow which edge is which, which is what reads as "abrupt". Longer, with
    // a smooth curve over a frame-locked driver, is what reads as liquid. The collapse stays
    // quicker than the expansion so the resting bar still feels like a settle rather than a retreat.
    public static readonly TimeSpan ExpandDuration = TimeSpan.FromMilliseconds(420);
    public static readonly TimeSpan CollapseDuration = TimeSpan.FromMilliseconds(300);
    // A status change inside the open pill only changes its width.
    public static readonly TimeSpan WidenDuration = TimeSpan.FromMilliseconds(260);

    // The window is a fixed box around the largest surface. The side and top padding is the room
    // for the pill's ambient shadow (0 8px 24px): 8 px of offset plus the 24 px blur, so the glow
    // is not cut off by the window's edge. The bottom gets the old 24 px so the window still ends
    // at the working area instead of covering the taskbar; the screen boundary clips the last
    // few pixels of the downward shadow, which is unavoidable with a 24 px bottom gap anyway.
    // The area outside the surface is transparent; Windows passes clicks through the fully
    // transparent pixels of a layered WPF window, so it costs no clicks. 504 px wide holds a
    // 440 px pill plus the shadow room, and the pill content still sits in the same 440 px box.
    public const double WindowPadding = 32;
    public const double WindowBottomPadding = 24;
    public const double WindowWidth = 504;
    public const double WindowHeight = ExpandedHeight + WindowPadding + WindowBottomPadding;
    // The mock floats the pill 24 px (bottom-xl) above the bottom of the working area.
    public const double BottomGap = 24;

    // Expanded every time the window is created, so a fresh start is always the full pill;
    // the bar is the resting shape the app animates down to once it has welcomed the user.
    public const bool StartsExpanded = true;

    public static double ExpandedWidth(double contentWidth) =>
        Math.Clamp(Math.Ceiling(contentWidth), 176, WindowWidth - WindowPadding * 2);

    // Completion has only a short status and, sometimes, an Undo action. Fit both rather than
    // imposing the wider listening minimum; never make the capsule narrower than its height.
    public static double CompletionWidth(double contentWidth) =>
        Math.Clamp(Math.Ceiling(contentWidth), SentHeight, WindowWidth - WindowPadding * 2);

    // The width the pill needs for its content: the measured natural width of the pill row
    // plus the surface's own inset. The inset is 12 px of padding at each end, the 1 px border
    // on each side, and 2 px of slack. The padding belongs to the surface, not to the measured
    // row: a Margin on the row would already be included in DesiredSize and would be counted
    // twice here.
    //
    // This must come from a fresh Measure() pass, never from ActualWidth. The row is stretched
    // to whatever the surface was last arranged at, so a long status leaves an ActualWidth
    // that the shorter status after it never gives back -- the pill would ratchet wider and
    // wider and never shrink again. DesiredSize reflects only the children on screen now, so
    // the pill settles back to its natural width.
    public const double ContentInset = 28;
    public const double MinContentWidth = 150;

    // Per-state text limits. They live here with the rest of the box model so the XAML, the
    // status writer and the smoke measurements cannot drift apart.
    public const double StatusTitleMaxWidth = 175;
    // While the two retry chips share the row, the state word gives ground first.
    public const double RetryTitleMaxWidth = 132;
    public const double DetailMaxWidth = 132;
    public const double PreviewDetailMaxWidth = 220;

    public static double ContentWidth(double measuredWidth) =>
        measuredWidth > 0 ? measuredWidth + ContentInset : MinContentWidth;

    // Every state is a capsule: the radius is always half the *current* height, clamped so it
    // can never exceed half the width. Because the morph animates height and radius with the
    // same duration and easing, the surface stays a capsule on every frame — there is no
    // moment where it is wide and tall but still square-cornered.
    public static double RadiusFor(bool expanded, double width, double height) =>
        Math.Min(HeightHalf(height), Math.Max(0, width / 2));

    private static double HeightHalf(double height) => Math.Max(0, height) / 2;

    // Horizontal offset of a surface of this width inside the fixed window. This is the whole
    // offset: the surface's Canvas.Left must stay 0, or the static value is added to this one
    // and the pill sits right of centre (the bug that put the bar off-centre in 1.0.10).
    public static double LeftFor(double width) => (WindowWidth - Math.Max(0, width)) / 2;

    // The pill floats near the bottom of the working area, centred horizontally and set
    // BottomGap above the taskbar. The fixed window's bottom edge sits WindowBottomPadding below
    // the largest surface, so the surface itself never touches the window's edge and the window
    // still ends at the working area rather than over the taskbar.
    public static double TopFor(double workTop, double workBottom) =>
        workBottom - WindowHeight - BottomGap + WindowBottomPadding;

    // Window position that keeps the collapsed bar centred over the user's chosen point.
    // The whole window is kept on the working area, so a bar dragged to an edge stays fully
    // visible and cannot end up half off screen.
    public static double LeftForAnchor(double anchorCenterX, double workLeft = 0, double workRight = double.PositiveInfinity)
    {
        double half = WindowWidth / 2;
        // A remembered position from a monitor that is no longer connected must land on screen,
        // not off the left edge where nobody can reach it.
        if (double.IsNaN(anchorCenterX) || double.IsInfinity(anchorCenterX)) anchorCenterX = workLeft + (workRight - workLeft) / 2;
        // Clamped to the usable range only when the window actually fits; the narrow case is
        // handled below by the original rule, which pins it to the left edge.
        if (workRight - workLeft >= WindowWidth)
            anchorCenterX = Math.Clamp(anchorCenterX, workLeft + half, workRight - half);
        if (double.IsPositiveInfinity(workRight)) return anchorCenterX - half;
        // A work area narrower than the window cannot fit it, so the left edge wins.
        return Math.Clamp(anchorCenterX - half, workLeft, Math.Max(workLeft, workRight - WindowWidth));
    }
}
