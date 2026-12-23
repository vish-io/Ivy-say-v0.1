namespace IvySay;

// Frame-by-frame state of a morph, kept between ticks so the motion is continuous rather than
// restarted from zero every time something changes.
//
// What a user reads as "liquid" is continuity of velocity. The old driver recomputed progress
// from the morph's start time on every 16 ms tick, which is fine for one uninterrupted morph, but
// every interruption — changing status mid-open, a hover arriving while the pill is closing,
// a longer text widening it — began again from a stillstand. That is the visual equivalent of a
// stutter: the surface decelerates, stops dead, and starts again.
//
// This keeps a velocity and re-aims it at a new target when one arrives, so an interrupted morph
// turns the corner instead of resetting. It also accepts the frame's real elapsed time, so a
// dropped frame (a busy UI thread, a sleeping machine) is compensated for instead of showing up
// as a jump.
//
// A class, not a struct, deliberately: this is mutable state that is advanced from a timer and
// read from elsewhere. As a struct it was silently copied by every helper that took it as a
// parameter, so an "advanced" copy left the real one at rest — a mistake that would have been
// invisible on screen until the pill stopped animating for no obvious reason.
internal sealed class IslandMorphState
{
    // The target the motion is currently aiming at.
    public IslandShape From { get; private set; }
    public IslandShape Target { get; private set; }
    public bool Running { get; private set; }
    public TimeSpan Duration { get; private set; }

    private double elapsedMs;
    // The first segment uses the product's soft entrance. A retarget uses a Hermite segment whose
    // opening slope is the speed the previous segment actually had; that is what makes an
    // interruption turn the corner instead of stopping and starting again.
    private bool curved;
    private double initialSlope;

    public static IslandMorphState Start(IslandShape from, IslandShape target, TimeSpan duration) => new()
    {
        From = from,
        Target = target,
        Duration = duration <= TimeSpan.Zero ? TimeSpan.FromMilliseconds(1) : duration,
        elapsedMs = 0,
        Running = true,
        curved = false,
        initialSlope = 0
    };

    // Re-aim an in-flight morph. The new segment starts from wherever the surface currently is,
    // so there is no jump, and its opening speed is measured from the old curve rather than
    // reset, so there is no stop either.
    public void Retarget(IslandShape target, TimeSpan duration)
    {
        IslandShape from = Snapshot();
        double oldMs = Math.Max(1, Duration.TotalMilliseconds);
        double newMs = Math.Max(1, (duration <= TimeSpan.Zero ? TimeSpan.FromMilliseconds(1) : duration).TotalMilliseconds);
        double oldDistance = Distance(From, Target);
        double newDistance = Distance(from, target);
        // A reversal has a negative old distance relative to the new one. Carrying that momentum
        // literally would push the pill away from the target before it turned around; a small
        // overshoot outward is exactly what a capsule must not do. Start a reversal at rest.
        double slope = oldDistance * newDistance > .0001
            ? (oldDistance / oldMs * CurveDerivative(Progress)) / (newDistance / newMs)
            : 0;
        From = from;
        Target = target;
        Duration = duration <= TimeSpan.Zero ? TimeSpan.FromMilliseconds(1) : duration;
        elapsedMs = 0;
        Running = true;
        curved = true;
        // Two is enough to carry a normal interruption; more makes the capsule visibly overshoot.
        initialSlope = Math.Clamp(slope, 0, 2);
    }

    private static double Distance(IslandShape a, IslandShape b)
    {
        // Height is the dimension a state change almost always moves. Width-only changes (a longer
        // status) use width so the velocity is not taken from a zero height delta.
        double height = b.Height - a.Height;
        return Math.Abs(height) > .01 ? height : b.Width - a.Width;
    }

    private double Curve(double t) => curved ? IslandEase.Hermite(t, initialSlope) : IslandEase.Smooth(t);

    private double CurveDerivative(double t) => curved
        ? IslandEase.HermiteDerivative(t, initialSlope)
        : IslandEase.EaseOutSoftDerivative(t);

    // Advance by the real elapsed time and return the shape for this frame. Returns false when the
    // morph has arrived; the caller then settles to the exact resting shape.
    public bool Advance(TimeSpan delta, out IslandShape shape)
    {
        if (!Running) { shape = Target; return false; }
        // Guard against a negative or absurd delta (clock adjustment, a very long frame).
        double dt = Math.Clamp(delta.TotalMilliseconds, 0, 200);
        elapsedMs += dt;
        double progress = Math.Clamp(elapsedMs / Duration.TotalMilliseconds, 0, 1);
        if (progress >= 1)
        {
            Running = false;
            shape = Target;
            return false;
        }
        shape = IslandShape.Lerp(From, Target, Curve(progress));
        return true;
    }

    public IslandShape Snapshot() => Running ? IslandShape.Lerp(From, Target, Curve(Progress)) : Target;

    private double Progress => Math.Clamp(elapsedMs / Duration.TotalMilliseconds, 0, 1);

    public void Stop() => Running = false;

    // Time remaining, so a caller can decide to settle now rather than render one more frame.
    public TimeSpan Remaining => Running ? TimeSpan.FromMilliseconds(Math.Max(0, Duration.TotalMilliseconds - elapsedMs)) : TimeSpan.Zero;
}
