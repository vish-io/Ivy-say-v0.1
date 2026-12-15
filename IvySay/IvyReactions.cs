namespace IvySay;

// A small, deterministic personality state machine. It receives only Windows' aggregate idle
// time, never keystrokes, screen content, microphone data, or application names.
internal enum IvyReaction { Approach, Click, Moved, Quiet, LongQuiet, WelcomeBack }
internal readonly record struct IvyReactionSpec(int? Expression, IvyMood Mood);
internal static class IvyReactions
{
    internal static IvyReactionSpec For(IvyReaction reaction) => reaction switch {
        IvyReaction.Approach => new(null, IvyMood.Surprised),
        IvyReaction.Click => new(12, IvyMood.Happy),       // Hello wink
        IvyReaction.Moved => new(34, IvyMood.Playful),    // Happy wiggle
        IvyReaction.Quiet => new(24, IvyMood.Sleepy),    // Sleepy sigh
        IvyReaction.LongQuiet => new(29, IvyMood.Sleepy), // Gentle yawn
        _ => new(0, IvyMood.Curious)                     // Looking toward activity
    };
}
internal sealed class IvyIdleReactions
{
    private int stage;
    private bool witnessed;
    internal void Reset() { stage = 0; witnessed = false; }
    // One reaction at each threshold per idle episode, never a backlog when unavailable.
    internal IvyReaction? Observe(int? idleSeconds, bool available)
    {
        if (!idleSeconds.HasValue) { Reset(); return null; }
        if (!available) witnessed = false;
        if (idleSeconds.Value < 60)
        {
            bool returned = witnessed;
            Reset();
            return returned && available ? IvyReaction.WelcomeBack : null;
        }
        int next = idleSeconds.Value >= 180 ? 2 : 1;
        if (next <= stage) return null;
        stage = next;
        witnessed |= available;
        return available ? (next == 2 ? IvyReaction.LongQuiet : IvyReaction.Quiet) : null;
    }
}
