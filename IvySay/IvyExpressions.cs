namespace IvySay;

// Seven deliberately different performances, each with eight individual moods. The shared
// catalogue makes selection deterministic in tests without storing any personal information.
internal enum IvyAct { Curious, Blink, Bounce, Dream, Dance, Peek, Celebrate }
internal sealed record IvyExpression(string Name, IvyAct Act, int Variation);
internal static class IvyExpressions
{
    internal readonly record struct SurprisePose(double EyeRadius, double EyeHalfSpacing, double MouthWidth, double MouthHeight);
    // A persistent, clearly readable wow: both eyes grow and separate while the mouth opens.
    internal static SurprisePose SurpriseAt(double progress)
    {
        double t = Math.Clamp(progress, 0, 1);
        double ease = 1 - Math.Pow(1 - t, 3);
        return new(2.42 + 2.35 * ease, 4.8 + 4.2 * ease, 0.75 + 1.85 * ease, 0.8 + 1.8 * ease);
    }
    private static readonly string[][] Names = {
        new[] { "Curious left", "Curious right", "Looking up", "Looking down", "Searching", "Daydream glance", "Double take", "Wondering" },
        new[] { "Slow blink", "Quick blink", "Double blink", "Sleepy blink", "Hello wink", "Shy wink", "Peekaboo blink", "Sparkle blink" },
        new[] { "Happy hop", "Tiny bounce", "Double bounce", "Spring hop", "Wobbly hop", "Excited bounce", "Floating hop", "Surprise hop" },
        new[] { "Sleepy sigh", "Dreaming", "Drowsy nod", "Peaceful rest", "Cloud watching", "Gentle yawn", "Wake up", "Drowsy smile" },
        new[] { "Sway left", "Sway right", "Happy wiggle", "Little dance", "Twirl", "Side shuffle", "Bouncy dance", "Happy spin" },
        new[] { "Peeking left", "Peeking right", "Hide and seek", "Shy hello", "Looking around", "Cautious peek", "Little wave", "Friendly peek" },
        new[] { "Starry eyes", "Sparkle pop", "Delighted", "Yay", "Proud smile", "Confetti", "Happy wave", "Big wonder" }
    };
    internal static readonly IReadOnlyList<IvyExpression> All = Names.SelectMany((names, group) =>
        names.Select((name, variant) => new IvyExpression(name, (IvyAct)group, variant))).ToArray();
}
