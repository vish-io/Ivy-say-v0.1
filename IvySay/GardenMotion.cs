namespace IvySay;

// Pure timing curves shared by the garden renderer and its tests. Motion never changes growth.
internal static class GardenMotion
{
    internal const double RevealSeconds = 1.15, StaggerSeconds = .16;
    internal static double EaseOut(double value)
    {
        double t = Math.Clamp(value, 0, 1);
        return 1 - Math.Pow(1 - t, 3);
    }
    internal static double Reveal(double elapsed, int sequence) =>
        EaseOut((elapsed - sequence * StaggerSeconds) / RevealSeconds);
    // Each visit receives a new phase; individual butterflies keep their own smooth,
    // bounded path. Values are fractions of the garden width and height.
    internal static (double X, double Y, double WingTime) ButterflyPose(double visitPhase, int index, double elapsed)
    {
        double start = visitPhase + index * 2.399963229728653;
        double time = Math.Max(0, elapsed);
        return (.065 * Math.Sin(start + time * .12) + .025 * Math.Sin(start * 1.7 + time * .21),
                .055 * Math.Cos(start * 1.3 + time * .10) + .020 * Math.Sin(start + time * .17),
                time + start * 2);
    }
    // Fade both ends of a looping particle's path so it never visibly jumps.
    internal static double ParticleOpacity(double travel) =>
        Math.Clamp(Math.Min(travel, 1 - travel) * 6, 0, 1);
}
