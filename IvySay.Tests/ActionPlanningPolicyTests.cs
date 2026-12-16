using IvySay;
using Xunit;

public class ActionPlanningPolicyTests
{
    [Theory]
    [InlineData(false, true, true, true, true, false, true, true)]
    [InlineData(true, true, true, true, true, false, true, false)]
    [InlineData(false, false, true, true, true, false, true, false)]
    [InlineData(false, true, false, true, true, false, true, false)]
    [InlineData(false, true, true, false, true, false, true, false)]
    [InlineData(false, true, true, true, false, false, true, false)]
    [InlineData(false, true, true, true, true, true, true, false)]
    [InlineData(false, true, true, true, true, false, false, false)]
    public void GenerativeFallbackRequiresExplicitConsentAtStartAndNow(bool strictAtStart, bool fallbackAtStart, bool readable, bool enabled, bool control, bool strictNow, bool fallbackNow, bool expected) =>
        Assert.Equal(expected, ActionPlanningPolicy.MayUseGenerative(strictAtStart, fallbackAtStart, readable, enabled, control, strictNow, fallbackNow));

    [Fact]
    public void NewAndLegacyPreferencesDoNotGrantGenerativePlanningConsent()
    {
        Assert.False(new Preferences().IvyDecisionsOnly);
        Assert.False(new Preferences().IvyGenerativePlanningConsent);
        Assert.False(Preferences.ParseExisting("{}").IvyDecisionsOnly);
        Assert.False(Preferences.ParseExisting("{\"IvyActionsEnabled\":true,\"IvyControlConsent\":true}").IvyGenerativePlanningConsent);
        Assert.True(Preferences.ParseExisting("{\"IvyGenerativePlanningConsent\":true}").IvyGenerativePlanningConsent);
        Assert.True(Preferences.ParseExisting("{\"IvyDecisionsOnly\":true}").IvyDecisionsOnly);
    }
}
