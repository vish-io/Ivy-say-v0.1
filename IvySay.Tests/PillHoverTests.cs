using IvySay;
using Xunit;

namespace IvySay.Tests;

/// <summary>
/// The resting bar is 34 x 10 px, which is a hard target to hit deliberately. Hovering near it
/// opens the full pill. Two properties matter: the zone is comfortably larger than the bar, and
/// it has hysteresis so a pointer sitting on the boundary cannot make the pill flicker open and
/// shut on every poll.
/// </summary>
public class PillHoverTests
{
    private const double Left = 500, Top = 0;
    private static readonly double W = IslandGeometry.CollapsedWidth, H = IslandGeometry.CollapsedHeight;

    [Fact]
    public void TheZoneIsComfortablyLargerThanTheBar()
    {
        // Well outside the bar's pixels but within reach still opens it.
        Assert.True(PillHoverPolicy.IsNear(Left + W / 2, Top + H / 2, Left, Top, W, H, engaged: false));
        Assert.True(PillHoverPolicy.IsNear(Left - 20, Top + H / 2, Left, Top, W, H, engaged: false));
        Assert.True(PillHoverPolicy.IsNear(Left + W / 2, Top + H + 20, Left, Top, W, H, engaged: false));
        // Far away does not.
        Assert.False(PillHoverPolicy.IsNear(Left - 200, Top + H / 2, Left, Top, W, H, engaged: false));
        Assert.False(PillHoverPolicy.IsNear(Left + W + 200, Top + 300, Left, Top, W, H, engaged: false));
    }

    [Fact]
    public void HysteresisStopsThePillFlickeringOnTheBoundary()
    {
        // A point just inside the engage margin: opens.
        double x = Left - PillHoverPolicy.EngageMargin + 2;
        Assert.True(PillHoverPolicy.IsNear(x, Top + H / 2, Left, Top, W, H, engaged: false));
        // The same point, once open, is well inside the release margin, so it stays open.
        Assert.True(PillHoverPolicy.IsNear(x, Top + H / 2, Left, Top, W, H, engaged: true));
        // A point between the two margins opens, then keeps holding, then finally releases.
        double mid = Left - (PillHoverPolicy.EngageMargin + PillHoverPolicy.ReleaseMargin) / 2;
        Assert.False(PillHoverPolicy.IsNear(mid, Top + H / 2, Left, Top, W, H, engaged: false));
        Assert.True(PillHoverPolicy.IsNear(mid, Top + H / 2, Left, Top, W, H, engaged: true));
        // Past the release margin it closes, and stays closed.
        double away = Left - PillHoverPolicy.ReleaseMargin - 2;
        Assert.False(PillHoverPolicy.IsNear(away, Top + H / 2, Left, Top, W, H, engaged: true));
        Assert.False(PillHoverPolicy.IsNear(away, Top + H / 2, Left, Top, W, H, engaged: false));
        Assert.True(PillHoverPolicy.ReleaseMargin > PillHoverPolicy.EngageMargin);
    }

    [Fact]
    public void HoverNeverClosesSomethingTheUserNeedsToRead()
    {
        // An active dictation or a problem keeps the pill open with the pointer anywhere.
        Assert.True(PillHoverPolicy.ShouldExpand(expanded: true, pointerNear: false, pillHidden: false));
        // Hover opens the resting bar.
        Assert.True(PillHoverPolicy.ShouldExpand(expanded: false, pointerNear: true, pillHidden: false));
        // Nothing happens when the bar is hidden: there is nothing on screen to grow.
        Assert.False(PillHoverPolicy.ShouldExpand(expanded: false, pointerNear: true, pillHidden: true));
        Assert.False(PillHoverPolicy.ShouldExpand(expanded: false, pointerNear: false, pillHidden: false));
    }

    [Fact]
    public void TheZoneWrapsTheSurfaceExactly()
    {
        var (zoneLeft, zoneTop, zoneRight, zoneBottom) = PillHoverPolicy.Zone(Left, Top, W, H, PillHoverPolicy.EngageMargin);
        Assert.Equal(Left - PillHoverPolicy.EngageMargin, zoneLeft, 6);
        Assert.Equal(Top - PillHoverPolicy.EngageMargin, zoneTop, 6);
        Assert.Equal(Left + W + PillHoverPolicy.EngageMargin, zoneRight, 6);
        Assert.Equal(Top + H + PillHoverPolicy.EngageMargin, zoneBottom, 6);
    }
}
