using IvySay;
using Xunit;

public class ActionPlanningPolicyTests
{
    [Theory]
    [InlineData(false, true, true, true, false, true)]
    [InlineData(true, true, true, true, false, false)]
    [InlineData(false, true, true, true, true, false)]
    [InlineData(true, true, true, true, true, false)]
    [InlineData(false, false, true, true, false, false)]
    [InlineData(false, true, false, true, false, false)]
    [InlineData(false, true, true, false, false, false)]
    public void GenerativeFallbackRequiresValidNonStrictConsent(bool strictAtStart, bool readable, bool enabled, bool control, bool strictNow, bool expected) =>
        Assert.Equal(expected, ActionPlanningPolicy.MayUseGenerative(strictAtStart, readable, enabled, control, strictNow));

    [Fact]
    public void NewAndLegacyPreferencesDoNotSilentlySelectDecisionsOnly()
    {
        Assert.False(new Preferences().IvyDecisionsOnly);
        Assert.False(Preferences.ParseExisting("{}").IvyDecisionsOnly);
        Assert.True(Preferences.ParseExisting("{\"IvyDecisionsOnly\":true}").IvyDecisionsOnly);
    }
}
