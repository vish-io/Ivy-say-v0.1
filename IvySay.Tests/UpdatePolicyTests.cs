using IvySay;
using Xunit;

public class UpdatePolicyTests
{
    [Fact] public void InstallOnlyWhenEverythingIsIdle()
    {
        Assert.True(UpdatePolicy.CanInstall(true, false, false, false, false, false, false, true));
        Assert.False(UpdatePolicy.CanInstall(false, false, false, false, false, false, false, true));
        Assert.False(UpdatePolicy.CanInstall(true, true, false, false, false, false, false, true));
        Assert.False(UpdatePolicy.CanInstall(true, false, true, false, false, false, false, true));
        Assert.False(UpdatePolicy.CanInstall(true, false, false, true, false, false, false, true));
        Assert.False(UpdatePolicy.CanInstall(true, false, false, false, true, false, false, true));
        Assert.False(UpdatePolicy.CanInstall(true, false, false, false, false, true, false, true));
        Assert.False(UpdatePolicy.CanInstall(true, false, false, false, false, false, true, true));
        Assert.False(UpdatePolicy.CanInstall(true, false, false, false, false, false, false, false));
    }
}
