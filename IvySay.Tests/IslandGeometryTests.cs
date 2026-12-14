using IvySay;
using Xunit;

namespace IvySay.Tests;

public class IslandGeometryTests
{
    [Fact]
    public void CollapsedBarIsCentredInTheFixedWindow()
    {
        Assert.Equal((IslandGeometry.WindowWidth - IslandGeometry.CollapsedWidth) / 2, IslandGeometry.LeftFor(IslandGeometry.CollapsedWidth), 3);
    }

    [Fact]
    public void ExpandedWidthAlwaysFitsInsideTheWindow()
    {
        Assert.Equal(IslandGeometry.WindowWidth - IslandGeometry.WindowPadding * 2, IslandGeometry.ExpandedWidth(5000), 3);
        Assert.Equal(132, IslandGeometry.ExpandedWidth(-20), 3);
        Assert.Equal(150, IslandGeometry.ExpandedWidth(150), 3);
    }

    [Fact]
    public void EveryShapeIsACapsule()
    {
        // The radius is always half the current height, so the outline is a capsule on every
        // frame of the morph rather than only at rest.
        foreach (var height in new[] { 10, 12, 18, 24, 30, 36, 46 })
            Assert.Equal(height / 2, IslandGeometry.RadiusFor(true, IslandGeometry.ExpandedWidth(200), height), 3);
        // Clamped by width for a surface narrower than it is tall.
        Assert.Equal(4, IslandGeometry.RadiusFor(true, 8, 40), 3);
        Assert.Equal(0, IslandGeometry.RadiusFor(true, -10, 20), 3);
        // The resting bar is a capsule too, not a rounded rectangle.
        Assert.Equal(IslandGeometry.CollapsedHeight / 2,
            IslandGeometry.RadiusFor(false, IslandGeometry.CollapsedWidth, IslandGeometry.CollapsedHeight), 3);
        Assert.Equal(IslandGeometry.CollapsedRadius, IslandGeometry.CollapsedHeight / 2, 3);
    }

    [Fact]
    public void RestingBarSmallAndQuickToReturnAfterInsertion()
    {
        // The user asked for a smaller resting bar, and for it to be back within 0.6 s of an
        // insertion landing. Both are contracts, not styling. The height grew by two pixels when
        // the resting mark became the Bud's seed, which needs 8 px of inner space to stay clear
        // of the rim; it is still a presence mark, not a control.
        Assert.True(IslandGeometry.CollapsedWidth <= 36);
        Assert.True(IslandGeometry.CollapsedHeight <= 12);
        Assert.Equal(TimeSpan.FromMilliseconds(600), IslandGeometry.RestAfterInsertion);
        // The return is quicker than the arrival, so the bar reads as settling away.
        Assert.True(IslandGeometry.CollapseDuration < IslandGeometry.ExpandDuration);
    }

    [Fact]
    public void SurfaceOffsetIsCentredForEveryWidth()
    {
        // The offset is measured from a zero Canvas.Left, so its centre must land on the
        // window's centre for the bar and for every expanded width.
        foreach (var width in new[] { IslandGeometry.CollapsedWidth, 150, 220, IslandGeometry.WindowWidth - 20 })
            Assert.Equal(IslandGeometry.WindowWidth / 2, IslandGeometry.LeftFor(width) + width / 2, 3);
        Assert.Equal(0, IslandGeometry.LeftFor(IslandGeometry.WindowWidth), 3);
    }

    [Fact]
    public void WindowStartsExpandedSoTheVersionIsReadable()
    {
        // The app opens as the full pill and rests down to the bar; if this flips, a fresh
        // launch would greet the user with the bar and no visible version.
        Assert.True(IslandGeometry.StartsExpanded);
        Assert.True(IslandGeometry.ExpandedHeight > IslandGeometry.CollapsedHeight);
    }

    [Fact]
    public void BarIsSmallerThanItWas()
    {
        // Regression guard: the bar must stay a small handle, not grow back into a pill.
        Assert.True(IslandGeometry.CollapsedWidth <= 36);
        Assert.True(IslandGeometry.CollapsedHeight <= 12);
        Assert.True(IslandGeometry.CollapsedWidth > IslandGeometry.CollapsedHeight * 2);
    }

    [Fact]
    public void BarSitsFlushWithTheTopOfTheWorkingArea()
    {
        // The window straddles the work area's top edge by exactly its padding, so the
        // collapsed bar's top edge lands on the edge itself.
        Assert.Equal(100 - IslandGeometry.WindowPadding, IslandGeometry.TopFor(100), 3);
        Assert.Equal(0 - IslandGeometry.WindowPadding + IslandGeometry.WindowPadding, IslandGeometry.TopFor(0) + IslandGeometry.WindowPadding, 3);
    }

    [Fact]
    public void WindowKeepsTheBarCentredOverTheUsersAnchor()
    {
        Assert.Equal(960, IslandGeometry.LeftForAnchor(960) + IslandGeometry.WindowWidth / 2, 3);
        // A bar dragged to either edge keeps the whole window, and the whole pill, on screen.
        Assert.Equal(0, IslandGeometry.LeftForAnchor(-400, 0, 1920), 3);
        Assert.Equal(1920 - IslandGeometry.WindowWidth, IslandGeometry.LeftForAnchor(5000, 0, 1920), 3);
        // A work area narrower than the window still produces a usable left edge.
        Assert.Equal(0, IslandGeometry.LeftForAnchor(50, 0, 100), 3);
    }

    [Fact]
    public void GrowingTheSurfaceNeverMovesItsAnchor()
    {
        double collapsedCentre = IslandGeometry.LeftFor(IslandGeometry.CollapsedWidth) + IslandGeometry.CollapsedWidth / 2;
        double expandedCentre = IslandGeometry.LeftFor(IslandGeometry.ExpandedWidth(180)) + IslandGeometry.ExpandedWidth(180) / 2;
        Assert.Equal(collapsedCentre, expandedCentre, 3);
        Assert.Equal(IslandGeometry.WindowWidth / 2, collapsedCentre, 3);
    }
}

/// <summary>
/// The boxed pill in the screenshot: a wide, short surface whose corner radius was left over
/// from an earlier pass, so the two layers inside were invisible and the outline was a rounded
/// rectangle. Interpolating the shape in one place makes both failure modes structural rather
/// than something to remember to reset.
/// </summary>
public class IslandMorphTests
{
    private static readonly IslandShape Open = IslandShape.Expanded(200);

    [Fact]
    public void TheRadiusIsHalfTheHeightAtEveryFrame()
    {
        // Walk a full morph in 41 steps. At no point may the surface be anything but a capsule,
        // which is what stops the "it became a box" regression.
        for (int i = 0; i <= 40; i++)
        {
            var shape = IslandShape.Lerp(IslandShape.Collapsed, Open, i / 40.0);
            Assert.Equal(shape.Height / 2, shape.Radius, 6);
        }
        for (int i = 0; i <= 40; i++)
        {
            var shape = IslandShape.Lerp(Open, IslandShape.Collapsed, i / 40.0);
            Assert.Equal(shape.Height / 2, shape.Radius, 6);
        }
    }

    [Fact]
    public void TheRadiusIsNeverLargerThanHalfTheWidth()
    {
        // A narrow-but-tall surface is clamped by width, and still never negative.
        var narrow = new IslandShape(8, 46, 0, 1, 0);
        Assert.Equal(4, narrow.Radius, 6);
        Assert.Equal(0, new IslandShape(0, 0, 0, 0, 0).Radius, 6);
    }

    [Fact]
    public void TheMorphEndsExactlyWhereItStartedAndViceVersa()
    {
        var atZero = IslandShape.Lerp(IslandShape.Collapsed, Open, 0);
        Assert.Equal(IslandGeometry.CollapsedWidth, atZero.Width, 6);
        Assert.Equal(IslandGeometry.CollapsedHeight, atZero.Height, 6);
        var atOne = IslandShape.Lerp(IslandShape.Collapsed, Open, 1);
        Assert.Equal(200, atOne.Width, 6);
        Assert.Equal(IslandGeometry.ExpandedHeight, atOne.Height, 6);
        // Overshoot is clamped, so a stray progress value cannot inflate the pill past its target.
        Assert.Equal(200, IslandShape.Lerp(IslandShape.Collapsed, Open, 1.4).Width, 6);
    }

    [Fact]
    public void TheOpenPillAlwaysEndsWithVisibleContent()
    {
        // Both layers must never be invisible at the end of a morph: that emptiness inside a
        // wide surface is the second half of the reported bug.
        Assert.Equal(1, Open.TextOpacity, 6);
        Assert.Equal(0, Open.DotsOpacity, 6);
        Assert.Equal(1, IslandShape.Collapsed.DotsOpacity, 6);
        Assert.Equal(0, IslandShape.Collapsed.TextOpacity, 6);
        var settled = IslandShape.Lerp(IslandShape.Collapsed, Open, 1);
        Assert.Equal(1, settled.TextOpacity, 6);
    }

    [Fact]
    public void OneLayerIsAlwaysPresentThroughTheCrossFade()
    {
        // Summed opacity never dips far enough for the surface to look empty mid-morph.
        for (int i = 0; i <= 20; i++)
        {
            var shape = IslandShape.Lerp(IslandShape.Collapsed, Open, i / 20.0);
            Assert.True(shape.TextOpacity + shape.DotsOpacity >= 0.6,
                $"both layers faded at step {i}: {shape.TextOpacity:F2} + {shape.DotsOpacity:F2}");
        }
    }

    [Fact]
    public void EasingIsMonotonicAndPinnedToItsEndpoints()
    {
        Assert.Equal(0, IslandEase.EaseOutCubic(0), 6);
        Assert.Equal(1, IslandEase.EaseOutCubic(1), 6);
        double previous = -1;
        for (int i = 0; i <= 20; i++)
        {
            double value = IslandEase.EaseOutCubic(i / 20.0);
            Assert.True(value >= previous);
            previous = value;
        }
        // Clamped outside the unit interval rather than extrapolating past the target.
        Assert.Equal(1, IslandEase.EaseOutCubic(3), 6);
        Assert.Equal(0, IslandEase.EaseOutCubic(-3), 6);
    }

    // The bar now remembers where it was left. Two things must never happen as a result: a
    // remembered position that no longer exists on any monitor must not strand the bar off
    // screen, and a window wider than the work area must still be reachable.
    [Fact]
    public void ARememberedPositionIsClampedToTheScreen()
    {
        Assert.Equal(0, IslandGeometry.LeftForAnchor(0, 0, 1920), 3);
        Assert.Equal(1920 - IslandGeometry.WindowWidth, IslandGeometry.LeftForAnchor(1920, 0, 1920), 3);
        Assert.Equal(960 - IslandGeometry.WindowWidth / 2, IslandGeometry.LeftForAnchor(double.NaN, 0, 1920), 3);
        Assert.Equal(600 - IslandGeometry.WindowWidth / 2, IslandGeometry.LeftForAnchor(double.NaN, 0, 1200), 3);
    }

    [Fact]
    public void APositionForAMonitorThatIsGoneFallsBackToTheMiddle()
    {
        // A saved anchor from a 4K monitor, restored on a laptop screen.
        double left = IslandGeometry.LeftForAnchor(3400, 0, 1440);
        Assert.Equal(1440 - IslandGeometry.WindowWidth, left, 3);
        Assert.True(left >= 0);
    }
}
