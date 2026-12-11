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
    public const double CollapsedWidth = 46;
    public const double CollapsedHeight = 12;
    public const double CollapsedRadius = 4;
    public const double ExpandedHeight = 46;

    // The window is a fixed box around the largest surface, with room for the soft shadow
    // and a few pixels of breathing space so the glow is never clipped.
    public const double WindowPadding = 10;
    public const double WindowWidth = 300;
    public const double WindowHeight = ExpandedHeight + WindowPadding * 2;

    // Dark band behind collapsed bars, so a white desktop never swallows a small pill.
    public const double BandHeight = 18;


    // Expanded every time the window is created, so a fresh start is always the full pill;
    // the bar is the resting shape the app animates down to once it has welcomed the user.
    public const bool StartsExpanded = true;

    public static double ExpandedWidth(double contentWidth) =>
        Math.Clamp(Math.Ceiling(contentWidth), 132, WindowWidth - WindowPadding * 2);

    // The open pill is a capsule. The collapsed bar is smaller still, with softened rather
    // than fully rounded corners so it reads as a handle rather than a second pill.
    public static double RadiusFor(bool expanded, double width, double height) =>
        expanded ? Math.Min(height / 2, Math.Max(0, width / 2)) : CollapsedRadius;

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
        if (double.IsPositiveInfinity(workRight)) return anchorCenterX - half;
        // A work area narrower than the window cannot fit it, so the left edge wins.
        return Math.Clamp(anchorCenterX - half, workLeft, Math.Max(workLeft, workRight - WindowWidth));
    }
}
