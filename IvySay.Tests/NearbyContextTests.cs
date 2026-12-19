using IvySay;
using Xunit;

public class NearbyContextTests
{
    [Fact] public void LocalUseRemainsOnButSharingRequiresAnExplicitNewChoice()
    {
        Assert.True(new Preferences().UseNearbyText);
        Assert.False(new Preferences().ShareNearbyText);
        Assert.False(Preferences.ParseExisting("{}").ShareNearbyText);
        // Old versions wrote true without consent; upgrading must not opt people in.
        Assert.False(Preferences.ParseExisting("{\"ShareNearbyText\":true}").ShareNearbyText);
        Assert.False(Preferences.ParseExisting("{\"ShareNearbyText\":true,\"NearbySharingChoiceMade\":false}").ShareNearbyText);
        Assert.True(Preferences.ParseExisting("{\"ShareNearbyText\":true,\"NearbySharingChoiceMade\":true}").ShareNearbyText);
        Assert.False(Preferences.ParseExisting("{\"ShareNearbyText\":false,\"NearbySharingChoiceMade\":true}").ShareNearbyText);
        var enabled = new Preferences { ShareNearbyText = true, NearbySharingChoiceMade = true };
        var restored = Preferences.ParseExisting(System.Text.Json.JsonSerializer.Serialize(enabled));
        Assert.Equal("context", NearbyContext.ForSharing(restored.UseNearbyText, restored.ShareNearbyText, "context"));
        restored.ShareNearbyText = false;
        var disabled = Preferences.ParseExisting(System.Text.Json.JsonSerializer.Serialize(restored));
        Assert.Null(NearbyContext.ForSharing(disabled.UseNearbyText, disabled.ShareNearbyText, "context"));
    }
    [Fact] public void SharingRequiresBothConsentsAndBoundedValidText()
    {
        Assert.Null(NearbyContext.ForSharing(false, true, "private context"));
        Assert.Null(NearbyContext.ForSharing(true, false, "private context"));
        Assert.Null(NearbyContext.ForSharing(true, true, new string('a', 257)));
        Assert.Null(NearbyContext.ForSharing(true, true, "secret\0text"));
        Assert.Null(NearbyContext.Validate("bad\uD800"));
        Assert.Equal("Hello 😀 there", NearbyContext.ForSharing(true, true, "Hello 😀 there"));
        Assert.True(NearbyContext.CanStreamDirect(true, true, false, null));
        Assert.False(NearbyContext.CanStreamDirect(true, true, false, "context"));
    }
    [Fact] public void LocallyMatchesOnlyAlreadyPresentWordsAndCase()
    {
        string context = "Talk with Prabhjot about FastAPI and Groq now.";
        Assert.Equal("Ask Prabhjot about FastAPI, Groq and unlisted words.", NearbyContext.ApplyCase("Ask prabhjot about fastapi, groq and unlisted words.", context));
        Assert.Equal("Ask prabjot.", NearbyContext.ApplyCase("Ask prabjot.", context));
        Assert.Equal("Speak to alice.", NearbyContext.ApplyCase("Speak to alice.", "Hello. Alice arrived today."));
        Assert.Equal("I like groq.", NearbyContext.ApplyCase("I like groq.", " use Groq then GROQ here "));
        Assert.Equal("Keep groq.", NearbyContext.ApplyCase("Keep groq.", "Groq"));
    }
}
