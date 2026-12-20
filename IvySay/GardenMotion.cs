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
}
