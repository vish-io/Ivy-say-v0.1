using IvySay;
using Xunit;

public class RecoveryAccessTests
{
    private static readonly RecoveryAccess.Rect Primary = new(0, 0, 1920, 1040);
    private static readonly RecoveryAccess.Rect Secondary = new(1920, 0, 1280, 984);
    private static readonly RecoveryAccess.Rect[] Screens = { Primary, Secondary };

    [Fact]
    public void VisiblePillOnAScreenNeedsNoFallback() =>
        Assert.False(RecoveryAccess.NeedsFallback(true, new RecoveryAccess.Rect(900, -10, 300, 66), Screens));

    [Fact]
    public void HiddenPillNeedsTheFallback() =>
        Assert.True(RecoveryAccess.NeedsFallback(false, new RecoveryAccess.Rect(900, -10, 300, 66), Screens));

    [Fact]
    public void PillLeftOnAnUnpluggedMonitorNeedsTheFallback() =>
        Assert.True(RecoveryAccess.NeedsFallback(true, new RecoveryAccess.Rect(3200, -10, 300, 66), [Primary]));

    [Fact]
    public void ZeroSizedWindowNeedsTheFallback()
    {
        Assert.True(RecoveryAccess.NeedsFallback(true, new RecoveryAccess.Rect(900, -10, 0, 0), Screens));
        Assert.True(RecoveryAccess.NeedsFallback(true, null, Screens));
    }

    [Fact]
    public void PartlyOffScreenPillStillCountsAsReachable() =>
        Assert.False(RecoveryAccess.NeedsFallback(true, new RecoveryAccess.Rect(-280, -10, 300, 66), Screens));

    [Fact]
    public void SavedPositionIsUsableOnEitherMonitor()
    {
        Assert.True(RecoveryAccess.IsUsablePosition(new RecoveryAccess.Rect(2000, -10, 300, 66), Screens));
        Assert.False(RecoveryAccess.IsUsablePosition(new RecoveryAccess.Rect(5000, -10, 300, 66), Screens));
        Assert.False(RecoveryAccess.IsUsablePosition(new RecoveryAccess.Rect(0, 0, 0, 0), Screens));
    }

    [Fact]
    public void MenuShortcutIsDistinctAndDoesNotUseTheDictationKey()
    {
        Assert.Equal("Ctrl + Alt + Win + I", RecoveryAccess.MenuShortcutLabel);
        Assert.Equal(0x49u, RecoveryAccess.MenuKey);
        Assert.NotEqual(0x20u, RecoveryAccess.MenuKey);
        Assert.True((RecoveryAccess.MenuModifiers & Native.MOD_NOREPEAT) != 0);
    }
}
