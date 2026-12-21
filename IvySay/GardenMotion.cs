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
    // Fade both ends of a looping particle's path so it never visibly jumps.
    internal static double ParticleOpacity(double travel) =>
        Math.Clamp(Math.Min(travel, 1 - travel) * 6, 0, 1);

    // A new visit starts at phase zero, so the pattern needs a seed as well as a clock. These
    // derived values are deterministic for one seed and different for another, which keeps the
    // motion testable while making each visit start somewhere else.
    internal static double VisitShift(double seed) => Fraction(seed) * Math.Tau;
    internal static double ButterflyOffset(double seed, int index) =>
        Fraction(seed * .6180339887498949 + index * .3819660112501051) * Math.Tau;
    internal static double ButterflyTempo(double seed, int index) =>
        .82 + Fraction(seed * .7548776662466927 + index * .5698402909980532) * .36;
    internal static double ButterflyReach(double seed, int index) =>
        .80 + Fraction(seed * .438579088 + index * .7182818) * .40;
    private static double Fraction(double value) => value - Math.Floor(value);
}
