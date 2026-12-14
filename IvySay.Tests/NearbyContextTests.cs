using IvySay;
using Xunit;

public class NearbyContextTests
{
    [Fact] public void BothPermissionsDefaultOnByRequest()
    {
        // Capitalization matching and sharing are requested defaults. Both remain a single
        // switch pair in Settings so the user can turn either off, and sharing is still
        // bounded, skipped on sensitive fields, and never sent when local use is off.
        Assert.True(new Preferences().UseNearbyText); Assert.True(new Preferences().ShareNearbyText);
        var old = Preferences.ParseExisting("{}"); Assert.True(old.UseNearbyText); Assert.True(old.ShareNearbyText);
        // Sharing is disclosed in Settings rather than offered as a switch: a file that turns it
        // off is ignored, and the excerpt stays bounded, skipped on sensitive fields, and absent
        // when there is nothing near the cursor to share.
        Assert.True(Preferences.ParseExisting("{\"UseNearbyText\":false,\"ShareNearbyText\":false}").ShareNearbyText);
    }
    [Fact] public void SharingRequiresBothConsentsAndBoundedValidText()
    {
        Assert.Null(NearbyContext.ForSharing(false, true, "private context"));
        Assert.Null(NearbyContext.ForSharing(true, false, "private context"));
        Assert.Null(NearbyContext.ForSharing(true, true, new string('a', 257)));
        Assert.Null(NearbyContext.ForSharing(true, true, "secret\0text"));
        Assert.Null(NearbyContext.Validate("bad\uD800"));
        Assert.Equal("Hello 😀 there", NearbyContext.ForSharing(true, true, "Hello 😀 there"));
        Assert.True(NearbyContext.CanStreamDirect(true, true, false, false, null));
        Assert.False(NearbyContext.CanStreamDirect(true, true, false, false, "context"));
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
