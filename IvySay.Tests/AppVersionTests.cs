using IvySay;
using Xunit;

public class AppVersionTests
{
    [Fact]
    public void ShortVersionIsThreeParts() =>
        Assert.Matches(@"^\d+\.\d+\.\d+$", AppVersion.Short);

    [Fact]
    public void StampNeverClaimsABuildItDoesNotHave()
    {
        // A test build has no commit stamp, so it must not invent one.
        Assert.DoesNotContain("unknown", AppVersion.Stamp, StringComparison.OrdinalIgnoreCase);
        if (AppVersion.Build.Length == 0) Assert.Equal(AppVersion.Short, AppVersion.Stamp);
        else
        {
            Assert.True(AppVersion.Build.Length <= 8);
            Assert.Equal($"{AppVersion.Short} (build {AppVersion.Build})", AppVersion.Stamp);
        }
    }
}
