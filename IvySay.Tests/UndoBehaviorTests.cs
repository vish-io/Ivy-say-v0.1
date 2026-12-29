using Xunit;

namespace IvySay.Tests;

public class UndoBehaviorTests
{
    [Fact]
    public void RemoveIsTheDefaultAndUnknownValuesNormalizeToIt()
    {
        Assert.Equal(UndoBehaviors.Remove, new Preferences().UndoBehavior);
        Assert.Equal(UndoBehaviors.Remove, Preferences.ParseExisting("{}").UndoBehavior);
        Assert.Equal(UndoBehaviors.Remove, Preferences.ParseExisting("""{"UndoBehavior":"Bogus"}""").UndoBehavior);
        Assert.False(UndoBehaviors.RestoresOriginal(null));
        Assert.False(UndoBehaviors.RestoresOriginal("Bogus"));
    }

    [Fact]
    public void RestoreOriginalRoundTripsThroughPreferences()
    {
        var preferences = Preferences.ParseExisting("""{"UndoBehavior":"RestoreOriginal"}""");
        Assert.Equal(UndoBehaviors.RestoreOriginal, preferences.UndoBehavior);
        Assert.True(UndoBehaviors.RestoresOriginal(preferences.UndoBehavior));
    }
}
