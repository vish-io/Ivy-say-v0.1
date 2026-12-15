using IvySay;
using Xunit;

public class IvyActionsTests
{
    [Theory]
    [InlineData("Open Windows Settings.", 0)]
    [InlineData("open settings", 0)]
    [InlineData("Open the Calculator!", 1)]
    [InlineData("launch calculator", 1)]
    public void ExactAllowlistOnly(string text, int action) => Assert.Equal((IvyActionKind)action, IvyActionPolicy.Parse(text));
    [Theory]
    [InlineData("open settings and turn on dark mode")]
    [InlineData("open calculator and delete files")]
    [InlineData("open calculator then run powershell")]
    [InlineData("send a message")]
    [InlineData("open settings; format c")]
    [InlineData("")]
    public void NeverPartiallyExecuteAnUnsupportedRequest(string text) => Assert.Null(IvyActionPolicy.Parse(text));
    [Fact] public void ActionsAreOptInAndSettingsRoundTrip()
    {
        var p = new Preferences(); Assert.False(p.IvyActionsEnabled);
        p.IvyActionsEnabled = true;
        Assert.True(Preferences.ParseExisting(System.Text.Json.JsonSerializer.Serialize(p)).IvyActionsEnabled);
    }
}
