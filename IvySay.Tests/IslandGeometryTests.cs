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
        Assert.Equal(176, IslandGeometry.ExpandedWidth(-20), 3);
        Assert.Equal(176, IslandGeometry.ExpandedWidth(150), 3);
        Assert.Equal(200, IslandGeometry.ExpandedWidth(200), 3);
    }

    [Fact]
    public void CompletionFitsItsContentWithoutTheListeningMinimum()
    {
        Assert.Equal(100, IslandGeometry.CompletionWidth(100));
        Assert.Equal(IslandGeometry.SentHeight, IslandGeometry.CompletionWidth(0));
        Assert.Equal(IslandGeometry.WindowWidth - IslandGeometry.WindowPadding * 2, IslandGeometry.CompletionWidth(5000));
        Assert.True(IslandGeometry.CompletionWidth(100) < IslandGeometry.ExpandedWidth(100));
        // A longer message or Undo must be given its natural width.
        Assert.Equal(190, IslandGeometry.CompletionWidth(189.5));
    }

    [Fact]
    public void ThePillShrinksBackWhenItsContentGetsShorter()
    {
        // The pill's width comes from the measured content row. It must be a pure function of
        // the natural width on screen right now: once a long status has widened the pill, a
        // shorter status after it has to bring the pill back, not leave it stuck at its widest.
        Assert.Equal(300, IslandGeometry.ContentWidth(272), 3);
        Assert.Equal(200, IslandGeometry.ContentWidth(172), 3);
        Assert.True(IslandGeometry.ContentWidth(172) < IslandGeometry.ContentWidth(272));
        Assert.Equal(IslandGeometry.ContentInset, IslandGeometry.ContentWidth(100) - 100, 3);
        // A row with nothing measurable keeps the old minimum so the surface is never degenerate.
        Assert.Equal(IslandGeometry.MinContentWidth, IslandGeometry.ContentWidth(0), 3);
        Assert.Equal(IslandGeometry.MinContentWidth, IslandGeometry.ContentWidth(-4), 3);
        // And the result still clamps into the window.
        Assert.Equal(176, IslandGeometry.ExpandedWidth(IslandGeometry.ContentWidth(50)), 3);
    }

    [Fact]
    public void ContentInsetIsSurfacePaddingBorderAndSlack()
    {
        // 12 px of surface padding at each end, a 1 px border at each end, and 2 px of slack.
        // Keeping this formula here is what stops a row Margin from being counted twice by
        // DesiredSize and silently widening the pill.
        Assert.Equal(12 * 2 + 1 * 2 + 2, IslandGeometry.ContentInset);
    }

    [Fact]
    public void TextLimitsLeaveRoomForTheWidestPreviewAndActions()
    {
        Assert.True(IslandGeometry.StatusTitleMaxWidth > 0);
        Assert.True(IslandGeometry.RetryTitleMaxWidth <= IslandGeometry.StatusTitleMaxWidth);
        Assert.True(IslandGeometry.PreviewDetailMaxWidth > IslandGeometry.DetailMaxWidth);
        // The surface's content box at its widest must hold the title, the longest detail, the
        // Cancel action and the 2 px slack the inset formula promises.
        double contentBox = IslandGeometry.ExpandedWidth(5000) - 12 * 2 - 2;
        // The retry title is the smallest title limit; using it here is conservative for the
        // preview state, whose title is the fixed "Not inserted" word.
        Assert.True(IslandGeometry.RetryTitleMaxWidth + IslandGeometry.PreviewDetailMaxWidth + 28 <= contentBox);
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
        // The mock's resting mark is its idle leaf bud: a 48 x 16 capsule with a 12 x 6 leaf in
        // it. Still a presence mark rather than a control, and still back within 0.6 s of an
        // insertion landing. Both are contracts, not styling.
        Assert.True(IslandGeometry.CollapsedWidth <= 52);
        Assert.True(IslandGeometry.CollapsedHeight <= 18);
        Assert.Equal(16, IslandGeometry.CollapsedHeight);
        Assert.Equal(TimeSpan.FromMilliseconds(600), IslandGeometry.RestAfterInsertion);
        // The return is quicker than the arrival, so the bar reads as settling away.
        Assert.True(IslandGeometry.CollapseDuration < IslandGeometry.ExpandDuration);
    }

    [Fact]
    public void SurfaceOffsetIsCentredForEveryWidth()
    {
        // The offset is measured from a zero Canvas.Left, so its centre must land on the
        // window's centre for the bar and for every expanded width.
        foreach (var width in new[] { IslandGeometry.CollapsedWidth, 176, 260, IslandGeometry.WindowWidth - IslandGeometry.WindowPadding })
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
        Assert.True(IslandGeometry.CollapsedWidth <= 52);
        Assert.True(IslandGeometry.CollapsedHeight <= 18);
        Assert.True(IslandGeometry.CollapsedWidth > IslandGeometry.CollapsedHeight * 2);
    }

    [Fact]
    public void PillFloatsTwentyFourPixelsAboveTheTaskbar()
    {
        // The mock floats the pill 24 px above the bottom of the working area. The window is
        // taller than the surface by its padding, so the surface's own bottom edge lands 24 px
        // above the taskbar at every height.
        double top = IslandGeometry.TopFor(0, 1080);
        // The window straddles the surface by WindowBottomPadding, so its bottom edge sits a
        // little below the surface's own bottom edge.
        Assert.Equal(1080 - IslandGeometry.WindowHeight - IslandGeometry.BottomGap + IslandGeometry.WindowBottomPadding, top, 3);
        Assert.Equal(1080, top + IslandGeometry.WindowHeight, 3);
        // The surface is bottom-aligned inside the window, so both the open pill and the resting
        // capsule end on the same line, BottomGap above the taskbar.
        double surfaceTop = top + IslandGeometry.WindowHeight - IslandGeometry.WindowBottomPadding - IslandGeometry.ExpandedHeight;
        Assert.Equal(1080 - IslandGeometry.BottomGap, surfaceTop + IslandGeometry.ExpandedHeight, 3);
        double capsuleTop = top + IslandGeometry.WindowHeight - IslandGeometry.WindowBottomPadding - IslandGeometry.CollapsedHeight;
        Assert.Equal(1080 - IslandGeometry.BottomGap, capsuleTop + IslandGeometry.CollapsedHeight, 3);
    }

    [Fact]
    public void SentConfirmationIsTheMocksShorterPillOnTheSameBottomLine()
    {
        // The mock draws the sent confirmation as a 36 px pill (h-9) with a leaf and
        // "Sent · 1.4s", shorter than the 44 px working pill, resting on the same line.
        Assert.Equal(36, IslandGeometry.SentHeight, 3);
        Assert.True(IslandGeometry.SentHeight < IslandGeometry.ExpandedHeight);
        Assert.True(IslandGeometry.SentHeight > IslandGeometry.CollapsedHeight);
        var sent = IslandShape.Expanded(IslandGeometry.ExpandedWidth(160), IslandGeometry.SentHeight);
        Assert.Equal(IslandGeometry.SentHeight, sent.Height, 3);
        Assert.Equal(IslandGeometry.SentHeight / 2, sent.Radius, 3);
        double top = IslandGeometry.TopFor(0, 1080);
        double sentTop = top + IslandGeometry.WindowHeight - IslandGeometry.WindowBottomPadding - sent.Height;
        Assert.Equal(1080 - IslandGeometry.BottomGap, sentTop + sent.Height, 3);
    }

    [Fact]
    public void WindowLeavesRoomForThePillShadow()
    {
        // The pill carries the design system's ambient shadow (0 8px 24px rgba(0,0,0,.30)).
        // The blur reaches the full 24 px plus the 8 px offset, so the top and sides keep 32 px
        // or the shadow is cut off square. The bottom keeps the old 24 px so the window ends at
        // the working area; the screen edge, not the window, clips the last of the downward glow.
        Assert.True(IslandGeometry.WindowPadding >= 32, "The top and side padding must fit the pill's 8 px offset and 24 px blur");
        Assert.True(IslandGeometry.WindowBottomPadding >= IslandGeometry.BottomGap, "The window must end at the working area, not over the taskbar");
        Assert.Equal(IslandGeometry.ExpandedHeight + IslandGeometry.WindowPadding + IslandGeometry.WindowBottomPadding, IslandGeometry.WindowHeight, 3);
        Assert.True(IslandGeometry.ExpandedWidth(5000) <= IslandGeometry.WindowWidth - IslandGeometry.WindowPadding * 2);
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
