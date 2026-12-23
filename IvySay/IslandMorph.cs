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

    // The open pill, at the working height unless the state asks for another (the sent
    // confirmation is shorter).
    public static IslandShape Expanded(double width, double height = IslandGeometry.ExpandedHeight) =>
        new(width, height, IslandGeometry.LeftFor(width), 1, 0);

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
        // The cross-fade runs over a slightly later window than the geometry, so the arriving
        // layer appears as the surface finishes opening rather than while it is still small.
        double layer = Math.Clamp((t - 0.18) / 0.66, 0, 1);
        layer = layer * layer * (3 - 2 * layer);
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
// without WPF.
internal static class IslandEase
{
    // The curve that used to drive every morph. Kept because the tests pin its shape and other
    // callers still expect a plain deceleration.
    public static double EaseOutCubic(double t)
    {
        t = Math.Clamp(t, 0, 1);
        double inverse = 1 - t;
        return 1 - inverse * inverse * inverse;
    }

    // What the pill uses. A cubic ease-out starts at its steepest, which on a few hundred ms of
    // motion is exactly the speed the eye reads least accurately: the surface lurches away and
    // then creeps. That lurch is what made a short morph feel mechanical rather than fluid.
    //
    // This is a blend of a symmetric ease-in-out and an ease-out. The symmetric half forces the
    // first frame to be slow — the shape leaves its resting size gently — the ease-out half keeps
    // the arrival soft, and the blend's peak speed is a little over a third of the old curve's,
    // spread over the middle of the motion instead of all at its start. Measured: opening slope
    // 1.05 (was 3.00), peak 1.33 (was 3.00), closing slope 0. Monotonic, 0 at 0, 1 at 1, no
    // overshoot.
    public static double EaseOutSoft(double t)
    {
        t = Math.Clamp(t, 0, 1);
        double easeInOut = t * t * (3 - 2 * t);
        double inverse = 1 - t;
        double easeOut = 1 - inverse * inverse * inverse;
        return Math.Clamp(0.65 * easeInOut + 0.35 * easeOut, 0, 1);
    }

    // Used for the whole shape while it moves. Chosen so the derivative at t=0 is smaller than an
    // ease-out's, which removes the lurch, while the derivative at t=1 is still small, which keeps
    // the settle soft.
    public static double Smooth(double t) => EaseOutSoft(t);

    // Derivative of EaseOutSoft. Kept next to the curve so retargeting can ask how fast the shape
    // is actually moving instead of guessing from a progress value.
    public static double EaseOutSoftDerivative(double t)
    {
        t = Math.Clamp(t, 0, 1);
        double inverse = 1 - t;
        return 0.65 * 6 * t * inverse + 0.35 * 3 * inverse * inverse;
    }

    // A segment that starts with the speed the previous segment had and still arrives at rest.
    // h(0)=0, h(1)=1, h'(0)=initialSlope, h'(1)=0. With initialSlope 0 this is the symmetric
    // smoothstep; with the measured slope it keeps the old momentum through an interruption.
    // The slope is clamped by the caller; a bounded value keeps the curve monotonic.
    public static double Hermite(double t, double initialSlope)
    {
        t = Math.Clamp(t, 0, 1);
        double t2 = t * t, t3 = t2 * t;
        return Math.Clamp(3 * t2 - 2 * t3 + initialSlope * (t - 2 * t2 + t3), 0, 1);
    }

    // Derivative of Hermite, used when a retarget interrupts another retarget.
    public static double HermiteDerivative(double t, double initialSlope)
    {
        t = Math.Clamp(t, 0, 1);
        return 6 * t - 6 * t * t + initialSlope * (1 - 4 * t + 3 * t * t);
    }
}
