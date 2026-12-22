using IvySay;
using Xunit;

namespace IvySay.Tests;

/// <summary>
/// "Liquid" is a property of the motion, not of the shape: no jumps, no stops, no two frames
/// showing the same instant, and the same distance covered for the same elapsed time whatever the
/// frame rate happens to be. Each of those is checkable without a display.
/// </summary>
public class IslandMorphStateTests
{
    private static readonly IslandShape Open = IslandShape.Expanded(200);
    private static readonly TimeSpan Duration = TimeSpan.FromMilliseconds(420);

    private static List<IslandShape> Run(IslandMorphState state, TimeSpan frame, int frames)
    {
        var shapes = new List<IslandShape>();
        for (int i = 0; i < frames; i++)
        {
            if (!state.Advance(frame, out var shape)) { shapes.Add(shape); break; }
            shapes.Add(shape);
        }
        return shapes;
    }

    [Fact]
    public void TheMorphArrivesExactlyAndStops()
    {
        var state = IslandMorphState.Start(IslandShape.Collapsed, Open, Duration);
        var shapes = Run(state, TimeSpan.FromMilliseconds(16), 60);
        var last = shapes[^1];
        Assert.Equal(Open.Width, last.Width, 6);
        Assert.Equal(Open.Height, last.Height, 6);
        Assert.False(state.Running);
        // And it cannot produce another frame once it has arrived.
        Assert.False(state.Advance(TimeSpan.FromMilliseconds(16), out _));
    }

    [Fact]
    public void TheSameDistanceIsCoveredAt60And144Hertz()
    {
        // A different frame rate must not change the timing of the motion, only how finely it is
        // sampled. Otherwise the animation is faster on a gaming monitor.
        var slow = IslandMorphState.Start(IslandShape.Collapsed, Open, Duration);
        var fast = IslandMorphState.Start(IslandShape.Collapsed, Open, Duration);
        Run(slow, TimeSpan.FromMilliseconds(16.67), 8);
        Run(fast, TimeSpan.FromMilliseconds(6.94), 19); // ~same 133 ms
        var a = slow.Snapshot();
        var b = fast.Snapshot();
        Assert.Equal(a.Height, b.Height, 0);
    }

    [Fact]
    public void ALongFrameAdvancesInsteadOfJumpingBack()
    {
        // A dropped frame (busy UI thread, machine resume) must move further, not restart.
        var state = IslandMorphState.Start(IslandShape.Collapsed, Open, Duration);
        state.Advance(TimeSpan.FromMilliseconds(16), out var early);
        state.Advance(TimeSpan.FromMilliseconds(200), out var late);
        Assert.True(late.Height > early.Height, $"{late.Height} should be past {early.Height}");
        Assert.True(late.Height <= Open.Height);
    }

    [Fact]
    public void AnAbsurdFrameIsClampedAndCannotOvershoot()
    {
        // A clock that jumped (resume from sleep, a time-zone change) must not move the pill past
        // its target in one step. A single frame advances at most 200 ms of motion, which is
        // longer than any real frame and shorter than the shortest morph, so the surface is never
        // handed a value beyond the target.
        var state = IslandMorphState.Start(IslandShape.Collapsed, Open, Duration);
        state.Advance(TimeSpan.FromHours(1), out var shape);
        Assert.True(shape.Height <= Open.Height);
        Assert.True(shape.Height > IslandGeometry.CollapsedHeight);
        // The remaining frames finish the morph normally.
        for (int i = 0; i < 20 && state.Running; i++) state.Advance(TimeSpan.FromMilliseconds(16), out shape);
        Assert.Equal(Open.Height, shape.Height, 6);
        Assert.False(state.Running);
    }

    [Fact]
    public void InterruptingAMorphTurnsTheCornerInsteadOfStopping()
    {
        var state = IslandMorphState.Start(IslandShape.Collapsed, Open, Duration);
        Run(state, TimeSpan.FromMilliseconds(16), 6);
        var before = state.Snapshot();
        // The pill is told to close while it is still opening.
        state.Retarget(IslandShape.Collapsed, Duration);
        // The first frame after the reversal continues from where it was: no jump to the target,
        // no jump back to the start.
        state.Advance(TimeSpan.FromMilliseconds(16), out var after);
        Assert.True(Math.Abs(after.Height - before.Height) < before.Height * 0.25,
            $"reversal jumped from {before.Height} to {after.Height}");
        Assert.True(after.Height > IslandGeometry.CollapsedHeight);
    }

    [Fact]
    public void AReaimedSegmentStartsWithTheSpeedItAlreadyHad()
    {
        // The point of carrying a slope rather than restarting a curve: the first millisecond
        // after an interruption covers roughly the distance the last millisecond before it did.
        var state = IslandMorphState.Start(IslandShape.Collapsed, Open, Duration);
        Run(state, TimeSpan.FromMilliseconds(16), 8);
        var before = state.Snapshot();
        state.Advance(TimeSpan.FromMilliseconds(1), out var justBefore);
        double prior = justBefore.Height - before.Height;
        Assert.True(prior > 0);
        // A wider target at the same height: the height keeps moving, the width re-aims.
        state.Retarget(IslandShape.Expanded(240), Duration);
        state.Advance(TimeSpan.FromMilliseconds(1), out var after);
        double carried = after.Height - justBefore.Height;
        Assert.True(carried > 0, "a retarget stopped the surface");
        Assert.True(carried > prior * .5,
            $"the first frame after a retarget covered {carried:F4} px; the frame before covered {prior:F4}");
    }

    [Fact]
    public void EveryFrameMovesAndTheCurveIsMonotonic()
    {
        var state = IslandMorphState.Start(IslandShape.Collapsed, Open, Duration);
        var shapes = Run(state, TimeSpan.FromMilliseconds(16), 60);
        for (int i = 1; i < shapes.Count; i++)
            Assert.True(shapes[i].Height >= shapes[i - 1].Height, $"frame {i} went backwards");
    }

    [Fact]
    public void TheSmoothCurveStartsGentlyAndNeverOvershoots()
    {
        // The old ease-out began at its steepest, which is the lurch being removed here.
        const double h = 0.001;
        double smoothStart = (IslandEase.Smooth(h) - IslandEase.Smooth(0)) / h;
        double oldStart = (IslandEase.EaseOutCubic(h) - IslandEase.EaseOutCubic(0)) / h;
        Assert.True(smoothStart < oldStart, $"smooth start {smoothStart:F2} should be gentler than {oldStart:F2}");
        Assert.Equal(0, IslandEase.Smooth(0), 6);
        Assert.Equal(1, IslandEase.Smooth(1), 6);
        double previous = -1;
        for (int i = 0; i <= 200; i++)
        {
            double value = IslandEase.Smooth(i / 200.0);
            Assert.True(value >= previous && value <= 1.0000001, $"curve is not monotonic at {i / 200.0}");
            previous = value;
        }
    }

    [Fact]
    public void TheCrossFadeStillNeverEmptiesTheSurface()
    {
        for (int i = 0; i <= 20; i++)
        {
            var shape = IslandShape.Lerp(IslandShape.Collapsed, Open, i / 20.0);
            Assert.True(shape.TextOpacity + shape.DotsOpacity >= 0.6,
                $"both layers faded at step {i}: {shape.TextOpacity:F2} + {shape.DotsOpacity:F2}");
        }
    }
}
