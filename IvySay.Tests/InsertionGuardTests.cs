using IvySay;
using Xunit;

public class InsertionGuardTests
{
    [Fact] public void NormalTextPasses() => Assert.Null(InsertionGuard.ReviewReason("Hello, world!", false, false));
    [Theory]
    [InlineData("line one\nline two")]
    [InlineData("a\tb")]
    [InlineData("secret\u001b[31m")]
    [InlineData("hidden\u202Etext")]
    public void RiskyCharactersRequireReview(string text) => Assert.NotNull(InsertionGuard.ReviewReason(text, false, false));
    [Fact] public void UnknownOrConsoleTargetsRequireReview()
    {
        Assert.NotNull(InsertionGuard.ReviewReason("hello", true, false));
        Assert.NotNull(InsertionGuard.ReviewReason("hello", false, true));
    }
    [Fact] public void NoLevelCanBypassTheChecksAnyMore()
    {
        // "Type automatically · no safety checks" was the default and skipped the terminal lookup
        // entirely. That option is gone; a stale "Unrestricted" in a saved file must not restore it.
        Assert.NotNull(InsertionGuard.ReviewReason("a\n\tb\u001b", true, true));
        Assert.NotNull(InsertionGuard.ReviewReason("hello", true, false));
        Assert.NotNull(InsertionGuard.ReviewReason("hello", false, true));
        Assert.Null(InsertionGuard.ReviewReason("Hello, world!", false, false));
    }
    [Fact] public void ATerminalIsHeldOnEveryInstallation()
    {
        // The exact reason the terminal list exists for: a command in a shell can execute itself.
        string? reason = InsertionGuard.ReviewReason("rm -rf build", riskyTarget: true, unknownTarget: false);
        Assert.NotNull(reason);
        Assert.Contains("terminal", reason);
    }
    [Fact] public void LegacySettingsMigrateSafely()
    {
        // Every legacy shape lands on the shipped level. The old "no checks" and "review every
        // dictation" answers are not preferences the product offers any more.
        Assert.Equal("Guarded", Preferences.NormalizeSecurityLevel(null, true));
        Assert.Equal("Guarded", Preferences.NormalizeSecurityLevel(null, false));
        Assert.Equal("Guarded", Preferences.NormalizeSecurityLevel("Unrestricted", true));
        Assert.Equal("Guarded", Preferences.NormalizeSecurityLevel("ReviewAll", false));
        Assert.Equal("Guarded", Preferences.NormalizeSecurityLevel("invalid", true));
    }
    [Fact] public void UnsafeCharactersBlockedFromCopyButNormalMultilineAllowed()
    {
        Assert.True(InsertionGuard.HasUnsafeCharacters("\u001b[2J"));
        Assert.True(InsertionGuard.HasUnsafeCharacters("\u202E"));
        Assert.True(InsertionGuard.HasUnsafeCharacters("\uD800"));
        Assert.False(InsertionGuard.HasUnsafeCharacters("hello\nworld 😀"));
    }
}
