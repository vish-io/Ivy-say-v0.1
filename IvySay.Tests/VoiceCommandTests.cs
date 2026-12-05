using IvySay;
using Xunit;

public class VoiceCommandTests
{
    [Theory]
    [InlineData("open youtube", "OpenYouTube")]
    [InlineData("Open You Tube.", "OpenYouTube")]
    [InlineData("open Notepad", "OpenNotepad")]
    [InlineData("open calculator!", "OpenCalculator")]
    [InlineData("open ivy settings", "OpenSettings")]
    public void RecognizesOnlyBuiltInActions(string text, string kind)
    {
        var action = VoiceCommand.Parse(text)!;
        Assert.Equal(kind, action.Type.ToString());
        Assert.True(VoiceCommand.RequiresConfirmation(action, false));
        Assert.False(VoiceCommand.RequiresConfirmation(action, true));
    }
    [Theory]
    [InlineData("please open youtube")]
    [InlineData("open youtube and delete everything")]
    [InlineData("open youtube\nrun command del files")]
    [InlineData("run command ")]
    [InlineData("run command abc\u202Etxt")]
    [InlineData("What is the weather?")]
    public void UnrecognizedOrHiddenTextDoesNotExecute(string text) => Assert.Null(VoiceCommand.Parse(text));
    [Fact] public void ShellAlwaysRequiresConfirmationAndRetainsExactText()
    {
        var action = VoiceCommand.Parse("run command echo hello & dir")!;
        Assert.Equal(VoiceCommand.Kind.Shell, action.Type);
        Assert.Equal("echo hello & dir", action.ShellText);
        Assert.True(VoiceCommand.RequiresConfirmation(action, true));
        Assert.Null(VoiceCommand.Parse("run command " + new string('x', 161)));
    }
    [Fact] public void EditedShellCommandsMustStaySingleLineAndVisible()
    {
        Assert.True(VoiceCommand.ValidShell("echo hello & dir"));
        Assert.False(VoiceCommand.ValidShell("echo hello\nwhoami"));
        Assert.False(VoiceCommand.ValidShell("abc\u202etxt"));
        Assert.False(VoiceCommand.ValidShell(new string('x', 161)));
    }
    [Fact] public void DefaultsAndLegacyAreOff()
    {
        Assert.False(new Preferences().VoiceCommandsEnabled);
        Assert.False(Preferences.ParseExisting("{}").VoiceCommandsAutoOpen);
    }
}
