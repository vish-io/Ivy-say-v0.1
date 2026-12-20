namespace IvySay;

// Stable, bounded milestones, derived only from the existing lifetime word counter.
// Coordinates are fractions of the page, so the composition adapts without random reshuffling.
internal enum GardenKind { Vine, Flower, Sprig, Butterfly, Wisteria }
internal readonly record struct GardenMilestone(long Words, GardenKind Kind, double X, double Y, double Size, double Angle, string Label);
internal static class GardenGrowth
{
    internal static readonly GardenMilestone[] Milestones = {
        new(100, GardenKind.Vine, .91, .68, .55, 8, "a new vine"),
        new(250, GardenKind.Sprig, .87, .73, .22, 12, "a lavender sprig"),
        new(400, GardenKind.Flower, .77, .87, .20, -14, "a flower"),
        new(600, GardenKind.Butterfly, .68, .32, .095, 0, "a butterfly"),
        new(850, GardenKind.Wisteria, .80, .07, .42, 0, "hanging blossoms"),
        new(1200, GardenKind.Flower, .92, .86, .21, 15, "a flower"),
        new(1600, GardenKind.Vine, .69, .90, .42, -42, "a trailing vine"),
        new(2100, GardenKind.Butterfly, .52, .57, .07, 0, "a butterfly"),
        new(2700, GardenKind.Flower, .58, .91, .19, -18, "a flower"),
        new(3400, GardenKind.Wisteria, .53, .02, .37, -8, "hanging blossoms"),
        new(4200, GardenKind.Sprig, .68, .79, .20, -12, "a lavender sprig"),
        new(5100, GardenKind.Butterfly, .87, .48, .075, 0, "a butterfly"),
        new(6100, GardenKind.Flower, .42, .95, .17, 8, "a flower"),
        new(7200, GardenKind.Vine, .31, .98, .36, -48, "a trailing vine"),
        new(8400, GardenKind.Butterfly, .57, .42, .065, 0, "a butterfly"),
        new(9700, GardenKind.Flower, .27, .96, .16, -5, "a flower"),
        new(11100, GardenKind.Wisteria, .29, .01, .34, 6, "hanging blossoms"),
        new(12600, GardenKind.Sprig, .98, .59, .20, 22, "a lavender sprig"),
        new(14200, GardenKind.Butterfly, .36, .35, .065, 0, "a butterfly"),
        new(16000, GardenKind.Flower, .50, .94, .17, 18, "a flower")
    };
    internal static int Unlocked(long words) => Milestones.Count(item => item.Words <= Math.Max(0, words));
    internal static double Progress(long words)
    {
        words = Math.Max(0, words);
        var next = Next(words);
        if (next == null) return 1;
        long previous = Milestones.LastOrDefault(item => item.Words <= words).Words;
        return Math.Clamp((double)(words - previous) / (next.Value.Words - previous), 0, 1);
    }
    internal static GardenMilestone? Next(long words) => Milestones.FirstOrDefault(item => item.Words > Math.Max(0, words)) is var next && next.Words > 0 ? next : null;
}
