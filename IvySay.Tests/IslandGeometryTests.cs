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
    public void OpenPillIsACapsuleAndBarIsSubtlyRounded()
    {
        // The open pill hugs its height at every frame, so it never shows a squared corner.
        Assert.Equal(IslandGeometry.ExpandedHeight / 2, IslandGeometry.RadiusFor(true, IslandGeometry.ExpandedWidth(200), IslandGeometry.ExpandedHeight), 3);
        Assert.Equal(4, IslandGeometry.RadiusFor(true, 8, 40), 3);
        Assert.Equal(0, IslandGeometry.RadiusFor(true, -10, 20), 3);
        // The collapsed bar is smaller with softened corners.
        Assert.Equal(IslandGeometry.CollapsedRadius, IslandGeometry.RadiusFor(false, IslandGeometry.CollapsedWidth, IslandGeometry.CollapsedHeight), 3);
        Assert.True(IslandGeometry.CollapsedRadius < IslandGeometry.CollapsedHeight);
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
        Assert.True(IslandGeometry.CollapsedWidth <= 50);
        Assert.True(IslandGeometry.CollapsedHeight <= 13);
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
