using IvySay;
using Xunit;

public class InsertionGuardTests
{
    [Fact] public void NormalTextPasses() => Assert.Null(InsertionGuard.ReviewReason("Hello, world!", false));
    [Theory]
    [InlineData("line one\nline two")]
    [InlineData("a\tb")]
    [InlineData("secret\u001b[31m")]
    [InlineData("hidden\u202Etext")]
    public void RiskyCharactersRequireReview(string text) => Assert.NotNull(InsertionGuard.ReviewReason(text, false));
    [Fact] public void AnUnidentifiedAppIsTypedIntoRatherThanHeld()
    {
        // "We could not read the process name" is not evidence of a shell. Holding text on that
        // basis stopped ordinary dictation for no reason the user could see, so the guard now
        // needs a positive identification before it refuses: known terminal, or nothing.
        Assert.Null(InsertionGuard.ReviewReason("Just an ordinary sentence.", riskyTarget: false));
        // An unidentified app still cannot receive control characters; that check is about the
        // text, not the target, and does not depend on knowing the app.
        Assert.NotNull(InsertionGuard.ReviewReason("hidden\u202Etext", riskyTarget: false));
    }
    [Fact] public void ConsoleTargetsRequireReview()
    {
        Assert.NotNull(InsertionGuard.ReviewReason("hello", true));
    }
    [Fact] public void NoLevelCanBypassTheChecksAnyMore()
    {
        // "Type automatically · no safety checks" was the default and skipped the terminal lookup
        // entirely. That option is gone; a stale "Unrestricted" in a saved file must not restore it.
        Assert.NotNull(InsertionGuard.ReviewReason("a\n\tb\u001b", true));
        Assert.NotNull(InsertionGuard.ReviewReason("hello", true));
        Assert.Null(InsertionGuard.ReviewReason("Hello, world!", false));
    }
    [Fact] public void ATerminalIsHeldOnEveryInstallation()
    {
        // The exact reason the terminal list exists for: a command in a shell can execute itself.
        string? reason = InsertionGuard.ReviewReason("rm -rf build", riskyTarget: true);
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
