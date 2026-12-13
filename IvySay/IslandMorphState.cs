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
    // Distance already covered, as a fraction of the remaining distance, per millisecond. Used
    // only to select the opening speed of the next segment.
    private double speed;

    public static IslandMorphState Start(IslandShape from, IslandShape target, TimeSpan duration) => new()
    {
        From = from,
        Target = target,
        Duration = duration <= TimeSpan.Zero ? TimeSpan.FromMilliseconds(1) : duration,
        elapsedMs = 0,
        Running = true,
        // A morph started from rest has no velocity to carry.
        speed = 0
    };

    // Re-aim an in-flight morph. The new segment starts from wherever the surface currently is
    // (which is in From), so there is no jump, and it starts already moving at the speed the
    // surface was already moving, so there is no stop either.
    public void Retarget(IslandShape target, TimeSpan duration)
    {
        From = Snapshot();
        Target = target;
        Duration = duration <= TimeSpan.Zero ? TimeSpan.FromMilliseconds(1) : duration;
        elapsedMs = 0;
        Running = true;
        // Carry the speed across, damped: full carry would overshoot a much shorter target.
        speed = Math.Clamp(speed, -2, 2) * 0.5;
    }

    // Advance by the real elapsed time and return the shape for this frame. Returns false when the
    // morph has arrived; the caller then settles to the exact resting shape.
    public bool Advance(TimeSpan delta, out IslandShape shape)
    {
        if (!Running) { shape = Target; return false; }
        // Guard against a negative or absurd delta (clock adjustment, a very long frame).
        double dt = Math.Clamp(delta.TotalMilliseconds, 0, 200);
        elapsedMs += dt;
        double progress = Math.Clamp(elapsedMs / Duration.TotalMilliseconds, 0, 1);
        speed = speed * 0.5 + (1 - IslandEase.Smooth(progress)) * 0.5;
        if (progress >= 1)
        {
            Running = false;
            shape = Target;
            return false;
        }
        shape = IslandShape.Lerp(From, Target, IslandEase.Smooth(progress));
        return true;
    }

    public IslandShape Snapshot() => Running ? IslandShape.Lerp(From, Target, IslandEase.Smooth(Progress)) : Target;

    private double Progress => Math.Clamp(elapsedMs / Duration.TotalMilliseconds, 0, 1);

    public void Stop() => Running = false;

    // Time remaining, so a caller can decide to settle now rather than render one more frame.
    public TimeSpan Remaining => Running ? TimeSpan.FromMilliseconds(Math.Max(0, Duration.TotalMilliseconds - elapsedMs)) : TimeSpan.Zero;
}
