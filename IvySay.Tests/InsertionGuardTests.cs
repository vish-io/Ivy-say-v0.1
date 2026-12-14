using IvySay;
using Xunit;

public class InsertionGuardTests
{
    [Theory]
    [InlineData("Hello, world!")]
    [InlineData("line one\nline two")]
    [InlineData("a\tb")]
    [InlineData("rm -rf build\nnext command")]
    [InlineData("hidden\u202Etext")]
    [InlineData("secret\u001b[31m")]
    public void ContentNeverTriggersReviewInOrdinaryOrUnknownApps(string text) =>
        Assert.Null(InsertionGuard.ReviewReason(text, riskyTarget: false));

    [Theory]
    [InlineData("hello")]
    [InlineData("line one\nline two")]
    [InlineData("a\tb")]
    [InlineData("rm -rf build")]
    public void TerminalAlwaysRequiresReview(string text)
    {
        string? reason = InsertionGuard.ReviewReason(text, riskyTarget: true);
        Assert.NotNull(reason);
        Assert.Contains("terminal", reason);
    }

    [Fact] public void LegacySettingsMigrateSafely()
    {
        Assert.Equal("Guarded", Preferences.NormalizeSecurityLevel(null, true));
        Assert.Equal("Guarded", Preferences.NormalizeSecurityLevel(null, false));
        Assert.Equal("Guarded", Preferences.NormalizeSecurityLevel("Unrestricted", true));
        Assert.Equal("Guarded", Preferences.NormalizeSecurityLevel("ReviewAll", false));
        Assert.Equal("Guarded", Preferences.NormalizeSecurityLevel("invalid", true));
    }

    [Fact] public void UnsafeCharactersStillDetectedForManualCopy()
    {
        Assert.True(InsertionGuard.HasUnsafeCharacters("\u001b[2J"));
        Assert.True(InsertionGuard.HasUnsafeCharacters("\u202E"));
        Assert.True(InsertionGuard.HasUnsafeCharacters("\uD800"));
        Assert.False(InsertionGuard.HasUnsafeCharacters("hello\nworld 😀"));
    }
}

public class InsertionPolicyWiringTests
{
    [Fact]
    public void EveryCompletedResultChecksTheActualTargetIncludingSnippets()
    {
        var dir = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "IvySay", "MainWindow.xaml.cs"))) dir = dir.Parent;
        Assert.NotNull(dir);
        string source = System.IO.File.ReadAllText(System.IO.Path.Combine(dir!.FullName, "IvySay", "MainWindow.xaml.cs"));
        Assert.Contains("var (riskyTarget, _) = Native.AssessTarget(target);", source);
        Assert.DoesNotContain("smartMatched ? (false, false)", source);
        Assert.DoesNotContain("reviewReason ??=", source);
        Assert.Contains("!Native.AssessTarget(target).risky && spokenCommand", source);
    }
}
