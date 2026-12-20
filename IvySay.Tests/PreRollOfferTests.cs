using System.Text.Json;
using IvySay;
using Xunit;

namespace IvySay.Tests;

public class PreRollOfferTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DecisionIsOncePerInstallationAndPreservesKeeperChoice(bool accept)
    {
        var prefs = new Preferences { KeepMicrophoneReady = false };
        Assert.False(PreRollOffer.ShouldOffer(false, prefs));
        Assert.True(PreRollOffer.ShouldOffer(true, prefs));
        Assert.False(prefs.PreRollOfferSeen);
        PreRollOffer.RecordDecision(prefs, accept);
        var reloaded = Preferences.ParseExisting(JsonSerializer.Serialize(prefs));
        Assert.False(PreRollOffer.ShouldOffer(true, reloaded));
        Assert.Equal(accept, reloaded.PreRollEnabled);
        Assert.False(reloaded.KeepMicrophoneReady);
    }

    [Fact]
    public void AlreadyEnabledIsNeverOffered()
    {
        Assert.False(PreRollOffer.ShouldOffer(true, new Preferences { PreRollEnabled = true }));
    }
}
