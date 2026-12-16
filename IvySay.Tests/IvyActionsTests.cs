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
    [InlineData("type my password")]
    [InlineData("send an email")]
    public void UnsupportedOrUnsafePromptPhrasesAreRejected(string text) => Assert.Null(IvyUiCommands.Parse(text));
    [Fact] public void ControlConsentIsNotMigratedFromLegacyPermissions()
    {
        var p = Preferences.ParseExisting("{\"IvyActionsEnabled\":true,\"IvyScreenEnabled\":true,\"IvyGoogleEnabled\":true}");
        Assert.False(p.IvyControlConsent); Assert.False(p.IvyTypingConsent); Assert.False(p.IvyVisualControlConsent); Assert.False(p.IvyVisualSequenceConsent);
    }
}

public class TextControlPolicyTests
{
    [Fact] public void ExactTypeRequestKeepsTextAndField()
    {
        var request = IvyUiCommands.Parse("type Hello world into Search");
        Assert.NotNull(request); Assert.Equal(UiActionKind.Type, request!.Kind); Assert.Equal("Hello world", request.Text); Assert.Equal("Search", request.Name);
    }
    [Fact] public void AffirmativeWordsCanBeDictatedOrSelected()
    {
        Assert.Equal("yes", IvyUiCommands.Parse("type yes into Search")!.Text);
        Assert.Equal("Confirm", IvyUiCommands.Parse("click Confirm")!.Name);
        Assert.Equal("Yes", IvyUiCommands.Parse("press Yes button")!.Name);
    }
    [Theory]
    [InlineData("type hello then press enter into Search")]
    [InlineData("type hello")]
    public void UnsafeOrIncompleteTypeRequestsAreRejected(string input) => Assert.Null(IvyUiCommands.Parse(input));
}

public class VisualActionPolicyTests
{
    [Fact] public void OnlyExplicitHelpInvokesVisualPath()
    {
        Assert.Equal("open settings", VisualActionPolicy.Goal("help me open settings"));
        Assert.Null(VisualActionPolicy.Goal("open settings"));
    }
    [Fact] public void VisualStepsAreBoundedAndScreenComparisonDetectsChanges()
    {
        Assert.Equal(12, VisualActionPolicy.MaximumSteps); Assert.Equal(1, VisualActionPolicy.StepLimit(false)); Assert.Equal(12, VisualActionPolicy.StepLimit(true));
        Assert.False(VisualActionPolicy.ScreenChanged(new byte[] { 1, 2 }, new byte[] { 1, 2 }));
        Assert.True(VisualActionPolicy.ScreenChanged(new byte[] { 1, 2 }, new byte[] { 1, 3 }));
    }
    [Fact] public void OneClickUsesVirtualDesktopCoordinates()
    {
        var p = VisualActionPolicy.Parse("{\"status\":\"completed\",\"steps\":[{\"type\":\"function_call\",\"name\":\"click\",\"arguments\":{\"x\":500,\"y\":250}}]}");
        Assert.NotNull(p); Assert.Equal((0, 250), VisualActionPolicy.Point(p!, -1000, 0, 2000, 1000));
    }
    [Theory]
    [InlineData("{\"steps\":[{\"type\":\"function_call\",\"name\":\"type\",\"arguments\":{\"x\":1,\"y\":2}}]}")]
    [InlineData("{\"steps\":[{\"type\":\"function_call\",\"name\":\"click\",\"arguments\":{\"x\":1000,\"y\":2}}]}")]
    [InlineData("{\"steps\":[{\"type\":\"function_call\",\"name\":\"click\",\"arguments\":{\"x\":1,\"y\":2,\"safety_decision\":{\"decision\":\"blocked\"}}}]}")]
    [InlineData("{\"steps\":[{\"type\":\"function_call\",\"name\":\"click\",\"arguments\":{\"x\":1,\"y\":2}},{\"type\":\"function_call\",\"name\":\"click\",\"arguments\":{\"x\":2,\"y\":2}}]}")]
    [InlineData("{\"status\":\"failed\",\"steps\":[]}")]
    public void UnknownBlockedMultipleAndInvalidCallsNeverExecute(string json) => Assert.Null(VisualActionPolicy.Parse(json));
}

public class GoogleVisualPlannerTests
{
    private sealed class FakeHandler : System.Net.Http.HttpMessageHandler
    {
        internal string? Body;
        protected override async Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage request, CancellationToken token)
        {
            Assert.Equal("https://generativelanguage.googleapis.com/v1beta/interactions", request.RequestUri!.ToString());
            Assert.Equal("test-key", Assert.Single(request.Headers.GetValues("x-goog-api-key")));
            Body = await request.Content!.ReadAsStringAsync(token);
            return new(System.Net.HttpStatusCode.OK) { Content = new System.Net.Http.StringContent("{\"steps\":[{\"type\":\"function_call\",\"name\":\"click\",\"arguments\":{\"x\":10,\"y\":20}}]}") };
        }
    }
    [Fact] public async Task RequestIsStatelessAndProducesOnlyAValidatedSuggestion()
    {
        var handler = new FakeHandler(); using var client = new System.Net.Http.HttpClient(handler);
        var proposal = await GoogleVisualPlanner.ProposeAsync("open the menu", new byte[] { 1, 2, 3 }, "test-key", CancellationToken.None, client);
        Assert.NotNull(proposal); Assert.Equal(10, proposal!.X);
        using var json = System.Text.Json.JsonDocument.Parse(handler.Body!);
        Assert.False(json.RootElement.GetProperty("store").GetBoolean());
        var tool = json.RootElement.GetProperty("tools")[0];
        Assert.Equal("desktop", tool.GetProperty("environment").GetString());
        Assert.True(tool.GetProperty("enable_prompt_injection_detection").GetBoolean());
    }
}

public class ActionVoiceControlTests
{
    [Theory]
    [InlineData("Ivy stop", 1)] [InlineData("cancel ivy!", 1)] [InlineData("ivy done", 2)] [InlineData("ivy finish", 2)] [InlineData("ivy go quiet", 3)]
    [InlineData("stop", 0)] [InlineData("Ivy stop later", 0)] [InlineData("", 0)]
    public void OnlyExactControlPhrasesAreAccepted(string phrase, int result) => Assert.Equal((ActionVoiceControl.Command)result, ActionVoiceControl.Parse(phrase));
    [Theory]
    [InlineData("open settings Ivy done.", "open settings")]
    [InlineData("open settings, Ivy finish", "open settings")]
    [InlineData("open settings", null)]
    [InlineData("Ivy done", null)]
    [InlineData("open settings ivy done now", null)]
    public void VoiceFinishNeedsMatchingTranscriptSuffix(string raw, string? expected) => Assert.Equal(expected, ActionVoiceControl.RemoveFinish(raw));
    [Fact] public void AutomaticRecordingIsBounded() { Assert.Equal(20, ActionVoiceControl.MaximumActionSeconds); Assert.Equal(10, ActionVoiceControl.NoSpeechSeconds); Assert.Equal(60, ActionVoiceControl.WakeCooldownSeconds); }
}

public class ExtendedVisualActionTests
{
    private static string Call(string name, string arguments) => "{\"steps\":[{\"type\":\"function_call\",\"name\":\"" + name + "\",\"arguments\":" + arguments + "}]}";
    [Theory]
    [InlineData("double_click")] [InlineData("right_click")] [InlineData("middle_click")]
    public void PointerActionsNeedNewConsent(string name)
    {
        string json = Call(name, "{\"x\":200,\"y\":300}");
        Assert.Null(VisualActionPolicy.Parse(json));
        Assert.Equal(name, VisualActionPolicy.Parse(json, "open the menu", true)!.Kind);
    }
    [Fact] public void DragAndScrollRequireValidArguments()
    {
        Assert.Equal("move", VisualActionPolicy.Parse(Call("move", "{\"x\":10,\"y\":20}"), "move the pointer", true)!.Kind);
        Assert.Equal("triple_click", VisualActionPolicy.Parse(Call("triple_click", "{\"x\":10,\"y\":20}"), "triple click", true)!.Kind);
        Assert.Null(VisualActionPolicy.Parse(Call("move", "{\"x\":1000,\"y\":20}"), "move the pointer", true));
        Assert.Null(VisualActionPolicy.Parse(Call("move", "{\"x\":10,\"y\":20}"), "move the pointer", false));
        Assert.Equal("drag_and_drop", VisualActionPolicy.Parse(Call("drag_and_drop", "{\"start_x\":4,\"start_y\":5,\"end_x\":999,\"end_y\":0}"), "move it", true)!.Kind);
        Assert.Null(VisualActionPolicy.Parse(Call("drag_and_drop", "{\"start_x\":4,\"start_y\":5,\"end_x\":1000,\"end_y\":0}"), "move it", true));
        Assert.Equal("down", VisualActionPolicy.Parse(Call("scroll", "{\"x\":4,\"y\":5,\"direction\":\"down\"}"), "scroll", true)!.Direction);
        Assert.Null(VisualActionPolicy.Parse(Call("scroll", "{\"x\":4,\"y\":5,\"direction\":\"away\"}"), "scroll", true));
    }
    [Fact] public void TypeMustComeFromTheUserAndCannotSendEnter()
    {
        string json = Call("type", "{\"text\":\"hello world\"}");
        Assert.Equal("hello world", VisualActionPolicy.Parse(json, "type hello world in the field", true)!.Text);
        Assert.Null(VisualActionPolicy.Parse(json, "find the search box", true));
        Assert.Null(VisualActionPolicy.Parse(Call("type", "{\"text\":\"hello world\",\"press_enter\":true}"), "type hello world", true));
        Assert.Equal("yes", VisualActionPolicy.Parse(Call("type", "{\"text\":\"yes\"}"), "type yes", true)!.Text);
        Assert.Null(VisualActionPolicy.Parse(Call("type", "{\"text\":\"hello\",\"x\":1,\"y\":2}"), "type hello", true));
    }
    [Fact] public void EnterRequiresExplicitSpeechEvenInsideAChord()
    {
        string enter = Call("press_key", "{\"key\":\"Enter\"}");
        Assert.Null(VisualActionPolicy.Parse(enter, "search for cats", true));
        Assert.Equal("enter", VisualActionPolicy.Parse(enter, "press enter", true)!.KeyLabel);
        Assert.Equal("f4", VisualActionPolicy.Parse(Call("press_key", "{\"key\":\"F4\"}"), "press F4", true)!.KeyLabel);
        string chord = Call("hotkey", "{\"keys\":[\"ctrl\",\"enter\"]}");
        Assert.Null(VisualActionPolicy.Parse(chord, "send the message", true));
        Assert.NotNull(VisualActionPolicy.Parse(chord, "press control enter", true));
    }
    [Fact] public void ShortcutsAreNotRestrictedToAnIntentionAllowlist()
    {
        string save = Call("hotkey", "{\"keys\":[\"CONTROL\",\"S\"]}");
        Assert.Equal("control plus s", VisualActionPolicy.Parse(save, "save the file", true)!.KeyLabel);
        Assert.NotNull(VisualActionPolicy.Parse(save, "open the file", true)); // User still sees and confirms the precise chord.
        Assert.NotNull(VisualActionPolicy.Parse(Call("hotkey", "{\"keys\":[\"ALT\",\"F4\"]}"), "close the app", true));
        Assert.NotNull(VisualActionPolicy.Parse(Call("hotkey", "{\"keys\":[\"CONTROL\",\"SHIFT\",\"F12\"]}"), "do it", true));
        Assert.Null(VisualActionPolicy.Parse(Call("hotkey", "{\"keys\":[\"CONTROL\",\"unknown key\"]}"), "do it", true));
        Assert.Null(VisualActionPolicy.Parse(Call("hotkey", "{\"keys\":[\"CONTROL\",\"CONTROL\"]}"), "do it", true));
    }
    [Fact] public void PriorVisualConsentDoesNotGrantExpandedInput()
    {
        var preferences = Preferences.ParseExisting("{\"IvyVisualControlConsent\":true,\"IvyVisualSequenceConsent\":true}");
        Assert.False(preferences.IvyVisualInputConsent);
    }
}

public class HybridTargetIdentityTests
{
    [Fact] public void IdentityChecksProcessTypeAndRuntimeId()
    {
        var a = new HybridTargetIdentity.Element(10, new[] { 1, 2 }, "ControlType.Button");
        Assert.True(HybridTargetIdentity.Matches(a, new(10, new[] { 1, 2 }, "ControlType.Button")));
        Assert.False(HybridTargetIdentity.Matches(a, new(11, new[] { 1, 2 }, "ControlType.Button")));
        Assert.False(HybridTargetIdentity.Matches(a, new(10, new[] { 1, 3 }, "ControlType.Button")));
        Assert.False(HybridTargetIdentity.Matches(a, new(10, new[] { 1, 2 }, "ControlType.Edit")));
        var empty = new HybridTargetIdentity.Element(10, Array.Empty<int>(), "ControlType.Button");
        Assert.False(HybridTargetIdentity.Matches(empty, empty));
    }
    [Fact] public void DragAlsoRequiresTheSameDestination()
    {
        var a = new HybridTargetIdentity.Element(10, new[] { 1 }, "ControlType.ListItem");
        var b = new HybridTargetIdentity.Element(10, new[] { 2 }, "ControlType.List");
        Assert.True(HybridTargetIdentity.Matches(new HybridTargetIdentity.Snapshot(a, b), new HybridTargetIdentity.Snapshot(a, b)));
        Assert.False(HybridTargetIdentity.Matches(new HybridTargetIdentity.Snapshot(a, b), new HybridTargetIdentity.Snapshot(a, null)));
        Assert.False(HybridTargetIdentity.Matches(new HybridTargetIdentity.Snapshot(a, b), new HybridTargetIdentity.Snapshot(a, a)));
    }
}

public class AiActionPlannerTests
{
    [Fact] public void OnlyStructuredSupportedDirectActionsAreAccepted()
    {
        Assert.Equal("minimize", ActionPlanner.Parse("{\"kind\":\"window\",\"action\":\"minimize\"}", "minimize this window")!.Action);
        Assert.Null(ActionPlanner.Parse("{\"kind\":\"shell\",\"command\":\"whoami\"}", "run whoami"));
        Assert.Null(ActionPlanner.Parse("{\"kind\":\"window\",\"action\":\"close\"}", "close this window"));
        Assert.Null(ActionPlanner.Parse("{\"kind\":\"window\",\"action\":\"minimize\"}", "minimize this window then open calculator"));
        Assert.Null(ActionPlanner.Parse("{\"kind\":\"control\",\"action\":\"press\",\"name\":\"Save\"}", "click Save and open settings"));
        Assert.Null(ActionPlanner.Parse("not json", "open calculator"));
    }
    [Theory]
    [InlineData("open VS Code then open settings")]
    [InlineData("click Save and open settings")]
    [InlineData("minimize the window after that open calculator")]
    public void DetectedSequencesCannotUseSingleStepRoutes(string request)
    {
        Assert.False(ActionPlanner.SingleStepEligible(request));
        Assert.Null(ActionPlanner.Parse("{\"kind\":\"question\"}", request));
        var fallback = ActionPlanner.SequenceFallback(request);
        Assert.Equal("visual", fallback!.Kind);
        Assert.Empty(fallback.Roadmap);
    }
    [Fact] public void SequenceFallbackDoesNotConvertSingleOrInvalidRequests()
    {
        Assert.True(ActionPlanner.SingleStepEligible("open VS Code"));
        Assert.Null(ActionPlanner.SequenceFallback("open VS Code"));
        Assert.Null(ActionPlanner.SequenceFallback("open app then\nclose it"));
        Assert.Null(ActionPlanner.SequenceFallback(new string('a', 301) + " then close it"));
    }
    [Fact] public void SimpleAppRequestsUseSpokenNameNotAnExecutable()
    {
        var plan = ActionPlanner.Parse("{\"kind\":\"launch\",\"name\":\"VS Code\"}", "open VS Code");
        Assert.Equal("VS Code", plan!.Name);
        Assert.Null(ActionPlanner.Parse("{\"kind\":\"launch\",\"name\":\"Visual Studio Code\"}", "open VS Code"));
        Assert.Null(ActionPlanner.Parse("{\"kind\":\"launch\",\"name\":\"VS Code\"}", "open VS Code then open settings"));
        Assert.Equal("yes", ActionPlanner.Parse("{\"kind\":\"launch\",\"name\":\"yes\"}", "open yes")!.Name);
    }
    [Fact] public void ControlsNeedLabelsAndTextFromTheSpokenRequest()
    {
        string json = "{\"kind\":\"control\",\"action\":\"type\",\"name\":\"Search\",\"text\":\"hello\"}";
        Assert.Equal("hello", ActionPlanner.Parse(json, "type hello into Search")!.Text);
        Assert.Null(ActionPlanner.Parse(json, "type goodbye into Search"));
        Assert.Null(ActionPlanner.Parse(json, "type hello into Notes"));
        Assert.Null(ActionPlanner.Parse("{\"kind\":\"control\",\"action\":\"press\",\"name\":\"Save\",\"text\":\"extra\"}", "click Save"));
    }
    [Fact] public void RoadmapIsBoundedAndDoesNotExecuteModelCode()
    {
        var plan = ActionPlanner.Parse("{\"kind\":\"visual\",\"roadmap\":[\"find the setting\",\"change it\"]}", "change a setting");
        Assert.Equal(2, plan!.Roadmap.Length);
        Assert.Null(ActionPlanner.Parse("{\"kind\":\"visual\",\"roadmap\":[]}", "change a setting"));
        Assert.Null(ActionPlanner.Parse("{\"kind\":\"visual\",\"roadmap\":[\"a\",\"b\",\"c\",\"d\",\"e\",\"f\"]}", "change a setting"));
        Assert.Null(ActionPlanner.Parse("{\"kind\":\"visual\",\"roadmap\":[\"line\\nline\"]}", "change a setting"));
    }
    private sealed class Handler : System.Net.Http.HttpMessageHandler
    {
        internal string? Body;
        protected override async Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage request, CancellationToken token)
        {
            Assert.Equal("https://api.groq.com/openai/v1/chat/completions", request.RequestUri!.ToString());
            Assert.Equal("Bearer", request.Headers.Authorization!.Scheme);
            Body = await request.Content!.ReadAsStringAsync(token);
            return new(System.Net.HttpStatusCode.OK) { Content = new System.Net.Http.StringContent("{\"choices\":[{\"message\":{\"content\":\"{\\\"kind\\\":\\\"visual\\\",\\\"roadmap\\\":[\\\"Find the button\\\"]}\"}}]}") };
        }
    }
    private sealed class RateLimitHandler : System.Net.Http.HttpMessageHandler
    {
        internal readonly List<string> Models = new();
        internal int Failures = 1;
        internal System.Net.HttpStatusCode Error = System.Net.HttpStatusCode.TooManyRequests;
        internal CancellationTokenSource? Cancel;
        protected override async Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage request, CancellationToken token)
        {
            using var body = System.Text.Json.JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
            Models.Add(body.RootElement.GetProperty("model").GetString()!);
            Assert.Equal("open an app", body.RootElement.GetProperty("messages")[1].GetProperty("content").GetString());
            if (Models.Count <= Failures) { Cancel?.Cancel(); return new(Error); }
            return new(System.Net.HttpStatusCode.OK) { Content = new System.Net.Http.StringContent("{\"choices\":[{\"message\":{\"content\":\"{\\\"kind\\\":\\\"visual\\\",\\\"roadmap\\\":[\\\"Find the button\\\"]}\"}}]}") };
        }
    }
    [Fact] public async Task PlannerFallsBackOn429AndKeepsTheSameRequest()
    {
        var handler = new RateLimitHandler { Failures = 2 }; using var client = new System.Net.Http.HttpClient(handler);
        var result = await ActionPlanner.PlanAsync("open an app", "key", CancellationToken.None, client);
        Assert.Equal("visual", result!.Kind);
        Assert.Equal(new[] { FormatterRouter.Primary, FormatterRouter.Fallback, FormatterRouter.LastResort }, handler.Models);
    }
    [Fact] public async Task PlannerStopsAfterThreeRateLimits()
    {
        var handler = new RateLimitHandler { Failures = 3 }; using var client = new System.Net.Http.HttpClient(handler);
        var error = await Assert.ThrowsAsync<System.Net.Http.HttpRequestException>(() => ActionPlanner.PlanAsync("open an app", "key", CancellationToken.None, client));
        Assert.Equal(System.Net.HttpStatusCode.TooManyRequests, error.StatusCode);
        Assert.Equal(3, handler.Models.Count);
    }
    [Fact] public async Task PlannerDoesNotRetryAuthFailureOrCancellation()
    {
        var handler = new RateLimitHandler { Error = System.Net.HttpStatusCode.Unauthorized }; using var client = new System.Net.Http.HttpClient(handler);
        await Assert.ThrowsAsync<System.Net.Http.HttpRequestException>(() => ActionPlanner.PlanAsync("open an app", "key", CancellationToken.None, client));
        Assert.Single(handler.Models);
        using var cts = new CancellationTokenSource();
        var cancelled = new RateLimitHandler { Cancel = cts }; using var secondClient = new System.Net.Http.HttpClient(cancelled);
        await Assert.ThrowsAnyAsync<Exception>(() => ActionPlanner.PlanAsync("open an app", "key", cts.Token, secondClient));
        Assert.Single(cancelled.Models);
    }
    [Fact] public async Task PlannerSendsTextAndParsesUntrustedResponse()
    {
        var handler = new Handler(); using var client = new System.Net.Http.HttpClient(handler);
        var result = await ActionPlanner.PlanAsync("open an app", "test-key", CancellationToken.None, client);
        Assert.Equal("visual", result!.Kind);
        using var body = System.Text.Json.JsonDocument.Parse(handler.Body!);
        Assert.Equal("open an app", body.RootElement.GetProperty("messages")[1].GetProperty("content").GetString());
        Assert.DoesNotContain("image", handler.Body!, StringComparison.OrdinalIgnoreCase);
    }
}

public class ActionReplyActivityTests
{
    private static byte[] Audio(int activeFrames, int quietFrames)
    {
        var pcm = new byte[(activeFrames + quietFrames) * ActionVoiceConfirmation.ReplyActivity.FrameBytes];
        for (int frame = 0; frame < activeFrames; frame++)
            for (int n = 0; n < ActionVoiceConfirmation.ReplyActivity.FrameBytes; n += 2)
            {
                short value = (short)((n / 2 % 2 == 0) ? 1000 : -1000);
                int i = frame * ActionVoiceConfirmation.ReplyActivity.FrameBytes + n;
                pcm[i] = (byte)value; pcm[i + 1] = unchecked((byte)(value >> 8));
            }
        return pcm;
    }
    [Fact] public void WaitsForSignalAndAFullSecondOfQuiet()
    {
        var state = new ActionVoiceConfirmation.ReplyActivity(0);
        state.Update(Audio(6, 49)); Assert.True(state.HasSignal); Assert.False(state.Finished);
        state.Update(Audio(6, 50)); Assert.True(state.Finished);
    }
    [Fact] public void SilenceAndContinuousNoiseDoNotFinishAReply()
    {
        var silent = new ActionVoiceConfirmation.ReplyActivity(0);
        silent.Update(Audio(0, 100)); Assert.False(silent.HasSignal); Assert.False(silent.Finished);
        var noisy = new ActionVoiceConfirmation.ReplyActivity(0);
        noisy.Update(Audio(100, 0)); Assert.True(noisy.HasSignal); Assert.False(noisy.Finished);
    }
    [Fact] public void PromptAndCueSamplesCanBeExcluded()
    {
        var pcm = Audio(6, 50);
        var state = new ActionVoiceConfirmation.ReplyActivity(6 * ActionVoiceConfirmation.ReplyActivity.FrameBytes);
        state.Update(pcm);
        Assert.False(state.HasSignal); Assert.False(state.Finished);
    }
    [Fact] public void ShortNoiseIsNotACompleteReply()
    {
        var state = new ActionVoiceConfirmation.ReplyActivity(0);
        state.Update(Audio(5, 100)); Assert.False(state.HasSignal); Assert.False(state.Finished);
    }
}

public class TargetAppearanceTests
{
    [Fact] public void MinorAnimationIsToleratedButMajorTargetChangesStop()
    {
        var before = new byte[300]; var after = new byte[300];
        for (int i = 0; i < 20; i++) after[i * 3] = 100;
        Assert.False(TargetImagePolicy.MateriallyChanged(before, after));
        after[20 * 3] = 100;
        Assert.True(TargetImagePolicy.MateriallyChanged(before, after));
        Assert.True(TargetImagePolicy.MateriallyChanged(before, new byte[3]));
        Assert.True(TargetImagePolicy.MateriallyChanged(Array.Empty<byte>(), Array.Empty<byte>()));
    }
    [Fact] public void BoundsMustRemainClose()
    {
        var a = new HybridTargetIdentity.Bounds(20, 30, 100, 40);
        Assert.True(a.Near(new(21, 29, 101, 40)));
        Assert.False(a.Near(new(30, 30, 100, 40)));
        Assert.False(a.Near(new(double.NaN, 30, 100, 40)));
    }
    [Fact] public void KeyboardRoundTripsKeysAndExtendedBits()
    {
        var keys = KeyboardChord.Parse(new[] { "win", "ctrl", "shift", "f12", "arrowleft" })!;
        var decoded = KeyboardChord.Decode(KeyboardChord.Encode(keys))!;
        Assert.Equal(keys.Select(k => k.Vk), decoded.Select(k => k.Vk));
        Assert.True(decoded.Last().Extended);
        Assert.Equal((ushort)0xAD, KeyboardChord.Parse(new[] { "VK_AD" })![0].Vk);
        Assert.Null(KeyboardChord.Parse(new[] { "vk_ff" }));
    }
}

public class TaskbarNameMatcherTests
{
    [Theory]
    [InlineData("VS Code", "Visual Studio Code")]
    [InlineData("VS Code", "Visual Studio Code - 1 running window")]
    [InlineData("Visual Studio Code", "Visual Studio Code")]
    [InlineData("file explorer", "File Explorer")]
    [InlineData("MS Teams", "Microsoft Studio Teams")]
    public void MatchesAccessibleNameAndGeneralInitials(string requested, string label) => Assert.True(TaskbarNameMatcher.Matches(requested, label));
    [Theory]
    [InlineData("VS Code", "Visual Studio")]
    [InlineData("VS Code", "Visual Studio Community")]
    [InlineData("VS Code", "Evil VS Code")]
    [InlineData("", "Visual Studio Code")]
    [InlineData("VS Code", "")]
    public void DoesNotMatchDifferentNames(string requested, string label) => Assert.False(TaskbarNameMatcher.Matches(requested, label));
}
