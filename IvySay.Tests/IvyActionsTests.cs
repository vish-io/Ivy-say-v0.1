using IvySay;
using Xunit;

public class IvyActionsTests
{
    [Theory]
    [InlineData("Open Windows Settings.", 0)]
    [InlineData("open settings", 0)]
    [InlineData("Open the Calculator!", 1)]
    [InlineData("launch calculator", 1)]
    [InlineData("turn on dark mode", 2)]
    [InlineData("open Windows Settings and turn on dark mode", 3)]
    public void ExactAllowlistOnly(string text, int action) => Assert.Equal((IvyActionKind)action, IvyActionPolicy.Parse(text));
    [Theory]
    [InlineData("open calculator and delete files")]
    [InlineData("open calculator then run powershell")]
    [InlineData("send a message")]
    [InlineData("open settings; format c")]
    [InlineData("")]
    public void NeverPartiallyExecuteAnUnsupportedRequest(string text) => Assert.Null(IvyActionPolicy.Parse(text));
    [Fact] public void ScreenQuestionsRequireExplicitPrefixAndAreBounded()
    {
        Assert.Equal("dark mode is enabled", IvyActionPolicy.ScreenQuestion("check if dark mode is enabled"));
        Assert.Null(IvyActionPolicy.ScreenQuestion("open settings"));
        Assert.Null(IvyActionPolicy.ScreenQuestion("check if "));
        Assert.Null(IvyActionPolicy.ScreenQuestion("check if " + new string('a', 201)));
        Assert.Null(IvyActionPolicy.ScreenQuestion("check if a\nb"));
    }
    [Fact] public void ActionsAreOptInAndSettingsRoundTrip()
    {
        var p = new Preferences(); Assert.False(p.IvyActionsEnabled); Assert.False(p.IvyScreenEnabled); Assert.False(p.IvyGoogleEnabled);
        Assert.Equal(0, p.ActionsShortcutKey);
        p.ActionsShortcutKey = 112; p.ActionsShortcutModifiers = 2;
        p.IvyActionsEnabled = true;
        var saved = Preferences.ParseExisting(System.Text.Json.JsonSerializer.Serialize(p));
        Assert.True(saved.IvyActionsEnabled); Assert.Equal(112, saved.ActionsShortcutKey); Assert.Equal(2u, saved.ActionsShortcutModifiers);
    }
}

public class VoiceApprovalTests
{
    [Theory]
    [InlineData("yes")][InlineData("Yes, do it.")][InlineData("yes do it")][InlineData("confirm")]
    public void OnlyExplicitAffirmationsApprove(string text) => Assert.True(ActionVoiceConfirmation.Approves(text));
    [Theory]
    [InlineData("")][InlineData("no")][InlineData("cancel")][InlineData("not yes")]
    [InlineData("yes no")][InlineData("maybe")][InlineData("yes but not now")][InlineData("no confirm")]
    public void AmbiguousOrNegativeNeverApprove(string text) => Assert.False(ActionVoiceConfirmation.Approves(text));
    [Fact] public void SilenceCannotApprove()
    {
        Assert.False(ActionVoiceConfirmation.HasUsableSignal(new byte[44 + 32000]));
        Assert.False(ActionVoiceConfirmation.HasUsableSignal(Array.Empty<byte>()));
    }
}
