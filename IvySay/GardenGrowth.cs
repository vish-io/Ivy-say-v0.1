namespace IvySay;

// Stable, bounded milestones, derived only from the existing lifetime word counter.
// Coordinates are fractions of the page, so the composition adapts without random reshuffling.
internal enum GardenKind { Vine, Flower, Sprig, Butterfly, Wisteria }
internal readonly record struct GardenMilestone(long Words, GardenKind Kind, double X, double Y, double Size, double Angle, string Label);
internal static class GardenGrowth
{
    internal static readonly GardenMilestone[] Milestones = {
        new(170, GardenKind.Vine, .91, .68, .55, 8, "a new vine"),
        new(425, GardenKind.Sprig, .87, .73, .22, 12, "a lavender sprig"),
        new(700, GardenKind.Flower, .77, .87, .20, -14, "a flower"),
        new(1020, GardenKind.Butterfly, .68, .32, .095, 0, "a butterfly"),
        new(1445, GardenKind.Wisteria, .80, .07, .42, 0, "hanging blossoms"),
        new(2040, GardenKind.Flower, .92, .86, .21, 15, "a flower"),
        new(2720, GardenKind.Vine, .69, .90, .42, -42, "a trailing vine"),
        new(3570, GardenKind.Butterfly, .52, .57, .07, 0, "a butterfly"),
        new(4590, GardenKind.Flower, .58, .91, .19, -18, "a flower"),
        new(5780, GardenKind.Wisteria, .53, .02, .37, -8, "hanging blossoms"),
        new(7140, GardenKind.Sprig, .68, .79, .20, -12, "a lavender sprig"),
        new(8670, GardenKind.Butterfly, .87, .48, .075, 0, "a butterfly"),
        new(10370, GardenKind.Flower, .42, .95, .17, 8, "a flower"),
        new(12240, GardenKind.Vine, .31, .98, .36, -48, "a trailing vine"),
        new(14280, GardenKind.Butterfly, .57, .42, .065, 0, "a butterfly"),
        new(16490, GardenKind.Flower, .27, .96, .16, -5, "a flower"),
        new(18870, GardenKind.Wisteria, .29, .01, .34, 6, "hanging blossoms"),
        new(21420, GardenKind.Sprig, .98, .59, .20, 22, "a lavender sprig"),
        new(24140, GardenKind.Butterfly, .36, .35, .065, 0, "a butterfly"),
        new(27200, GardenKind.Flower, .50, .94, .17, 18, "a flower"),
        new(30000, GardenKind.Sprig, .82, .66, .18, 18, "a lavender sprig"),
        new(34000, GardenKind.Butterfly, .73, .25, .065, 0, "a butterfly"),
        new(39000, GardenKind.Flower, .35, .87, .18, 12, "a flower"),
        new(45000, GardenKind.Wisteria, .66, .06, .32, 4, "hanging blossoms"),
        new(52000, GardenKind.Vine, .17, .96, .35, -42, "a trailing vine"),
        new(60000, GardenKind.Flower, .95, .76, .19, -10, "a flower"),
        new(70000, GardenKind.Butterfly, .83, .36, .07, 0, "a butterfly"),
        new(82000, GardenKind.Sprig, .46, .89, .19, -9, "a lavender sprig"),
        new(96000, GardenKind.Wisteria, .43, .04, .30, -4, "hanging blossoms"),
        new(112000, GardenKind.Flower, .64, .84, .17, 16, "a flower")
    };
    // The lifetime total remains exact, but draw only the most recent insects to keep
    // rendering bounded even for long-time users. Each new insect has a stable identity.
    internal const int WordsPerInsect = 250;
    internal const int MaxVisibleInsects = 48;
    internal static long InsectCount(long words) => Math.Max(0, words) / WordsPerInsect;
    internal static int VisibleInsectCount(long words) => (int)Math.Min(InsectCount(words), MaxVisibleInsects);
    internal static long FirstVisibleInsect(long words) => InsectCount(words) - VisibleInsectCount(words);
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
