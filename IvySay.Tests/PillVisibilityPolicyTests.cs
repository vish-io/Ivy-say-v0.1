using IvySay;
using Xunit;

public class PillVisibilityPolicyTests
{
    [Fact] public void OnlyHidesWhenEnabledAndReachableAndIdle()
    {
        Assert.True(PillVisibilityPolicy.ShouldHide(true, true, false, false, false, true));
        Assert.False(PillVisibilityPolicy.ShouldHide(false, true, false, false, false, true));
        Assert.False(PillVisibilityPolicy.ShouldHide(true, false, false, false, false, true));
        Assert.False(PillVisibilityPolicy.ShouldHide(true, true, true, false, false, true));
        Assert.False(PillVisibilityPolicy.ShouldHide(true, true, false, true, false, true));
        Assert.False(PillVisibilityPolicy.ShouldHide(true, true, false, false, true, true));
        Assert.False(PillVisibilityPolicy.ShouldHide(true, true, false, false, false, false));
    }
    [Fact] public void HidePreferenceDefaultsOff() => Assert.False(new Preferences().HidePillWhenIdle);
    // "Hide the bar" left Settings as an option; the policy still has to be honest about a state
    // no screen can now produce, because a bar nobody can see is a support question.
    [Fact] public void HidingCannotBeSwitchedOnFromDisk() =>
        Assert.False(Preferences.ParseExisting("{\"HidePillWhenIdle\":true}").HidePillWhenIdle);
    [Fact] public void IdleBarCollapsesOnlyWhenHealthy()
    {
        Assert.True(PillVisibilityPolicy.IsCollapsed("idle", false, true, true));
        // Never a dead bar with no way back to Settings.
        Assert.False(PillVisibilityPolicy.IsCollapsed("idle", false, false, true));
        Assert.False(PillVisibilityPolicy.IsCollapsed("idle", false, true, false));
        // Hidden entirely, so nothing to collapse.
        Assert.False(PillVisibilityPolicy.IsCollapsed("idle", true, true, true));
    }
    [Theory]
    [InlineData("listening")]
    [InlineData("processing")]
    [InlineData("problem")]
    [InlineData("done")]
    public void EveryActiveStateExpands(string state) =>
        Assert.False(PillVisibilityPolicy.IsCollapsed(state, false, true, true));
}
