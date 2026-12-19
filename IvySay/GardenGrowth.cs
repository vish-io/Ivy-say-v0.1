namespace IvySay;

// Stable, bounded milestones, derived only from the existing lifetime word counter.
// Coordinates are fractions of the page, so the composition adapts without random reshuffling.
internal enum GardenKind { Vine, Flower, Sprig, Butterfly }
internal readonly record struct GardenMilestone(long Words, GardenKind Kind, double X, double Y, double Size, double Angle, string Label);
internal static class GardenGrowth
{
    internal static readonly GardenMilestone[] Milestones = {
        new(100, GardenKind.Vine, .14, .10, .90, -12, "a new vine"),
        new(250, GardenKind.Sprig, .91, .38, .19, 15, "a lavender sprig"),
        new(400, GardenKind.Flower, .11, .82, .22, -20, "a flower"),
        new(600, GardenKind.Butterfly, .72, .30, .07, 0, "a butterfly"),
        new(850, GardenKind.Vine, .82, .10, 1.05, 12, "a trailing vine"),
        new(1200, GardenKind.Flower, .89, .82, .24, 20, "a flower"),
        new(1600, GardenKind.Sprig, .07, .45, .20, -20, "a lavender sprig"),
        new(2100, GardenKind.Butterfly, .32, .59, .06, 0, "a butterfly"),
        new(2700, GardenKind.Flower, .25, .90, .18, -30, "a flower"),
        new(3400, GardenKind.Vine, .47, .03, .80, -8, "a hanging vine"),
        new(4200, GardenKind.Sprig, .76, .74, .17, 20, "a lavender sprig"),
        new(5100, GardenKind.Butterfly, .86, .58, .055, 0, "a butterfly"),
        new(6100, GardenKind.Flower, .64, .89, .18, 10, "a flower"),
        new(7200, GardenKind.Sprig, .30, .22, .15, -24, "a lavender sprig"),
        new(8400, GardenKind.Butterfly, .54, .42, .05, 0, "a butterfly"),
        new(9700, GardenKind.Flower, .46, .91, .16, -5, "a flower"),
        new(11100, GardenKind.Vine, .65, .02, .88, 5, "a hanging vine"),
        new(12600, GardenKind.Sprig, .96, .65, .18, 22, "a lavender sprig"),
        new(14200, GardenKind.Butterfly, .18, .34, .05, 0, "a butterfly"),
        new(16000, GardenKind.Flower, .77, .89, .18, 18, "a flower")
    };
    internal static int Unlocked(long words) => Milestones.Count(item => item.Words <= Math.Max(0, words));
    internal static GardenMilestone? Next(long words) => Milestones.FirstOrDefault(item => item.Words > Math.Max(0, words)) is var next && next.Words > 0 ? next : null;
}
