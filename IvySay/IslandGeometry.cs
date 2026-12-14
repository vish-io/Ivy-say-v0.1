namespace IvySay;

// Geometry for the top-of-screen pill and its Dynamic Island style morph.
//
// Collapsed, Ivy is a small bar centred on the top edge of the working area. Active, it
// becomes the full pill. The window itself is never resized: it is one fixed box that
// holds the largest state, and the visible surface animates inside it. That keeps the
// animation smooth (no per-frame window moves or hit-test changes) and keeps the pill's
// screen anchor fixed while it grows and shrinks around that anchor.
internal static class IslandGeometry
{
    // Surface sizes in device independent pixels at 100% scaling.
    // The resting mark is the Bud's seed, not a control surface: a small capsule with room for
    // the 4 px seed and its 2.5 px echo, which is what the collapsed content actually renders.
    // 8 px of inner height keeps both marks clear of the 1 px rim.
    public const double CollapsedWidth = 34;
    public const double CollapsedHeight = 12;
    // Fully rounded, not "softened": a 6px radius on a 12px bar is a capsule. A smaller radius
    // on the same bar reads as a small rectangle, which is what made the old bar look boxy.
    public const double CollapsedRadius = CollapsedHeight / 2;
    public const double ExpandedHeight = 46;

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

    // The window is a fixed box around the largest surface, with a few pixels of breathing
    // space so the capsule's rim is never clipped.
    public const double WindowPadding = 10;
    public const double WindowWidth = 300;
    public const double WindowHeight = ExpandedHeight + WindowPadding * 2;

    // Expanded every time the window is created, so a fresh start is always the full pill;
    // the bar is the resting shape the app animates down to once it has welcomed the user.
    public const bool StartsExpanded = true;

    public static double ExpandedWidth(double contentWidth) =>
        Math.Clamp(Math.Ceiling(contentWidth), 132, WindowWidth - WindowPadding * 2);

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

    // A bar pinned to the top of the working area, centred horizontally. The fixed window
    // straddles the top edge, so the band sits flush against it.
    public static double TopFor(double workTop) => workTop - WindowPadding;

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
