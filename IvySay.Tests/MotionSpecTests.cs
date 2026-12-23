using IvySay;
using Xunit;

public class MotionSpecTests
{
    [Fact]
    public void OperatingSystemAccessibilitySettingsAlwaysWin()
    {
        Assert.True(MotionSpec.Allowed(true, false));
        Assert.False(MotionSpec.Allowed(false, false));
        Assert.False(MotionSpec.Allowed(true, true));
        Assert.False(MotionSpec.Allowed(false, true));
    }
    [Fact]
    public void MotionIsShortAndDoesNotDelayInput()
    {
        Assert.InRange(MotionSpec.PressMs, 1, 120);
        Assert.InRange(MotionSpec.ReleaseMs, MotionSpec.PressMs, 250);
        Assert.InRange(MotionSpec.MenuMs, 100, 250);
        Assert.InRange(MotionSpec.PageMs, 150, 300);
        Assert.InRange(MotionSpec.PressScale, .95, 1);
        Assert.InRange(MotionSpec.PageDistance, 1, 16);
        Assert.InRange(MotionSpec.ProgressMs, 300, 800);
        Assert.InRange(MotionSpec.SuccessMs, 200, 500);
        Assert.InRange(MotionSpec.SuccessPeakMs, 1, MotionSpec.SuccessMs);
        Assert.InRange(MotionSpec.SuccessScale, 1, 1.1);
        Assert.InRange(MotionSpec.BudMs, 150, 400);
        Assert.InRange(MotionSpec.FrameSeconds, 1d / 120, 1d / 50);
        Assert.InRange(MotionSpec.IdlePulseMin, .4, .9);
    }
}
