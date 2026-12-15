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
    [Fact] public void LegacyWindowConsentDoesNotGrantDesktopAccess()
    {
        var p = Preferences.ParseExisting("{\"IvyActionsEnabled\":true,\"IvyScreenEnabled\":true,\"IvyGoogleEnabled\":true}");
        Assert.False(p.IvyDesktopCaptureConsent); Assert.False(p.IvyDesktopGoogleConsent);
        p.IvyDesktopCaptureConsent = true;
        var saved = Preferences.ParseExisting(System.Text.Json.JsonSerializer.Serialize(p));
        Assert.True(saved.IvyDesktopCaptureConsent); Assert.False(saved.IvyDesktopGoogleConsent);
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

public class ActionPlanTests
{
    [Fact] public void ExactMultiStepPlanPreservesOrder()
    {
        var plan = IvyActionPolicy.Plan("open display settings then turn on light mode");
        Assert.Equal(new[] { IvyActionKind.OpenDisplaySettings, IvyActionKind.LightMode }, plan);
    }
    [Theory]
    [InlineData("open settings then delete files")]
    [InlineData("delete files then open settings")]
    [InlineData("open settings then open calculator then delete files")]
    [InlineData("open settings then")]
    [InlineData("open settings and delete files")]
    public void InvalidPlanNeverRunsPrefix(string text) => Assert.Null(IvyActionPolicy.Plan(text));
    [Fact] public void PlanIsBounded() => Assert.Null(IvyActionPolicy.Plan(string.Join(" then ", Enumerable.Repeat("open settings", 6))));
    [Theory]
    [InlineData("continue", 1)]
    [InlineData("resume.", 1)]
    [InlineData("pause", 2)]
    [InlineData("stop", 3)]
    [InlineData("continue but wait", 0)]
    [InlineData("", 0)]
    public void StepControlIsExact(string text, int result) => Assert.Equal((ActionVoiceConfirmation.StepControl)result, ActionVoiceConfirmation.ParseStepControl(text));
}

public class WindowActionPolicyTests
{
    [Theory]
    [InlineData("minimize this window", 8)]
    [InlineData("minimise the window", 8)]
    [InlineData("maximize this window", 9)]
    [InlineData("maximise the window", 9)]
    [InlineData("restore this window", 10)]
    public void OnlyExplicitWindowCommandsAreAccepted(string text, int expected)
        => Assert.Equal((IvyActionKind)expected, IvyActionPolicy.Parse(text));
    [Theory]
    [InlineData("minimize this window then delete files")]
    [InlineData("open settings then minimize this window")]
    [InlineData("minimize this window then open settings")]
    [InlineData("close this window")]
    [InlineData("minimize every window")]
    public void UnsupportedOrMixedPlansAreRejected(string text) => Assert.Null(IvyActionPolicy.Plan(text));
}

public class AccessibleControlPolicyTests
{
    [Theory]
    [InlineData("click Save button", 0, "Save")]
    [InlineData("press Search", 0, "Search")]
    [InlineData("select General", 1, "General")]
    [InlineData("check Remember me", 2, "Remember me")]
    [InlineData("uncheck Remember me", 3, "Remember me")]
    public void ExplicitNamesBecomeBoundedRequests(string text, int kind, string name)
    {
        var request = IvyUiCommands.Parse(text);
        Assert.NotNull(request); Assert.Equal((UiActionKind)kind, request!.Kind); Assert.Equal(name, request.Name);
    }
    [Theory]
    [InlineData("click")]
    [InlineData("click Save then delete")]
    [InlineData("press Yes button")]
    [InlineData("click Confirm")]
    [InlineData("type my password")]
    [InlineData("send an email")]
    public void UnsupportedOrUnsafePromptPhrasesAreRejected(string text) => Assert.Null(IvyUiCommands.Parse(text));
    [Fact] public void ControlConsentIsNotMigratedFromLegacyPermissions()
    {
        var p = Preferences.ParseExisting("{\"IvyActionsEnabled\":true,\"IvyScreenEnabled\":true,\"IvyGoogleEnabled\":true}");
        Assert.False(p.IvyControlConsent);
    }
}
