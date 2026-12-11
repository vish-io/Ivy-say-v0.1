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
    public void CornerRadiusStaysFullyRoundedAtEveryFrame()
    {
        // Half the height is a capsule; width never forces a larger radius than that.
        Assert.Equal(IslandGeometry.CollapsedHeight / 2, IslandGeometry.CornerRadius(IslandGeometry.CollapsedWidth, IslandGeometry.CollapsedHeight), 3);
        Assert.Equal(IslandGeometry.ExpandedHeight / 2, IslandGeometry.CornerRadius(IslandGeometry.ExpandedWidth(200), IslandGeometry.ExpandedHeight), 3);
        Assert.Equal(4, IslandGeometry.CornerRadius(8, 40), 3);
        Assert.Equal(0, IslandGeometry.CornerRadius(-10, 20), 3);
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
