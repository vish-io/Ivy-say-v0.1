using IvySay;
using Xunit;

public class SelectionBubblePlacementTests
{
    [Fact]
    public void CentersBelowSelectionWithComfortableGap()
    {
        var p = SelectionBubblePlacement.Place(400, 100, 500, 120, 200, 46, 0, 0, 1200, 800, 8);
        Assert.Equal(350, p.X);
        Assert.Equal(128, p.Y);
    }
    [Fact]
    public void UsesSpaceAboveWhenNearBottom()
    {
        var p = SelectionBubblePlacement.Place(400, 740, 500, 760, 200, 46, 0, 0, 1200, 800, 8);
        Assert.Equal(686, p.Y);
    }
    [Fact]
    public void ClampsToNegativeMonitorWorkArea()
    {
        var p = SelectionBubblePlacement.Place(-1900, 90, -1850, 110, 220, 46, -1920, 0, 0, 1080, 8);
        Assert.Equal(-1912, p.X);
        Assert.Equal(118, p.Y);
    }
    [Fact]
    public void StaysWithinRightEdgeAndAboveTaskbar()
    {
        var p = SelectionBubblePlacement.Place(1170, 700, 1190, 730, 220, 46, 0, 0, 1200, 750, 8);
        Assert.Equal(972, p.X);
        Assert.Equal(646, p.Y);
    }
    [Fact]
    public void OversizedBubbleNeverThrowsOnTinyWorkArea()
    {
        var p = SelectionBubblePlacement.Place(0, 0, 1, 1, 200, 100, 0, 0, 50, 50, 8);
        Assert.Equal(8, p.X);
        Assert.Equal(8, p.Y);
    }
}
