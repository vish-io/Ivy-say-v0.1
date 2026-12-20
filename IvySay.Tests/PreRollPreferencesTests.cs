using System.Text.Json;
using IvySay;
using Xunit;

namespace IvySay.Tests;

public class PreRollPreferencesTests
{
    [Fact]
    public void OldSettingsKeepPreRollAndOfferOff()
    {
        var preferences = Preferences.ParseExisting("{\"KeepMicrophoneReady\":true}");
        Assert.False(preferences.PreRollEnabled);
        Assert.False(preferences.PreRollOfferSeen);
    }

    [Fact]
    public void PreRollChoicesSurvivePreferenceSerialization()
    {
        var preferences = new Preferences { PreRollEnabled = true, PreRollOfferSeen = true };
        var restored = Preferences.ParseExisting(JsonSerializer.Serialize(preferences));
        Assert.True(restored.PreRollEnabled);
        Assert.True(restored.PreRollOfferSeen);
    }
}
