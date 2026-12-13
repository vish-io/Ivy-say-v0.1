namespace IvySay;

// The pill's shape at one instant, and how to interpolate between two of them.
//
// This exists because the shape was previously produced by four independent WPF animations —
// width, height, corner radius and offset — plus two opacity animations and a scale animation,
// all with their own easing, durations and beginning times. Every bug the pill has had came from
// those drifting apart: a radius left over from a previous pass produced a rounded *box*, and an
// opacity animation that did not finish left the open pill with its contents invisible.
//
// Now there is one function of (from, to, t) and the radius is *derived* from the interpolated
// height rather than animated separately, so it is mathematically impossible for the surface to
// be anything other than a capsule at any frame.
internal readonly record struct IslandShape(double Width, double Height, double Left, double TextOpacity, double DotsOpacity)
{
    // The pill's radius is always half its height, clamped by half its width. Derived, never set.
    public double Radius => Math.Min(Height / 2, Width / 2);

    public static IslandShape Expanded(double width) =>
        new(width, IslandGeometry.ExpandedHeight, IslandGeometry.LeftFor(width), 1, 0);

    public static IslandShape Collapsed =>
        new(IslandGeometry.CollapsedWidth, IslandGeometry.CollapsedHeight, IslandGeometry.LeftFor(IslandGeometry.CollapsedWidth), 0, 1);

    // t is 0..1 progress, already eased by the caller. Text and dots do not fade at the same
    // rate: the arriving layer holds back slightly so the two never both sit at half opacity
    // over each other, which is what made an empty bar appear inside a wide pill.
    public static IslandShape Lerp(IslandShape from, IslandShape to, double t)
    {
        t = Math.Clamp(t, 0, 1);
        double width = Mix(from.Width, to.Width, t);
        double height = Mix(from.Height, to.Height, t);
        // Opacity lags: the covering layer stays opaque until the other is nearly gone.
        double layer = Math.Clamp((t - 0.15) / 0.7, 0, 1);
        return new IslandShape(
            width,
            height,
            Mix(from.Left, to.Left, t),
            Mix(from.TextOpacity, to.TextOpacity, layer),
            Mix(from.DotsOpacity, to.DotsOpacity, layer));
    }

    private static double Mix(double a, double b, double t) => a + (b - a) * t;
}

// Easing, kept here so the shape and its timing are decided in one place and can be tested
// without WPF. A plain cubic ease-out: the surface decelerates into its resting size.
internal static class IslandEase
{
    public static double EaseOutCubic(double t)
    {
        t = Math.Clamp(t, 0, 1);
        double inverse = 1 - t;
        return 1 - inverse * inverse * inverse;
    }
}
