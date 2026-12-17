using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using IvySay;
using Xunit;

public class VisualContinuationTests
{
    [Theory]
    [InlineData(true, true, true, true, true)]
    [InlineData(false, true, true, true, false)]
    [InlineData(true, false, true, true, false)]
    [InlineData(true, true, false, true, false)]
    [InlineData(true, true, true, false, false)]
    public void CrossAppScopeCannotBeAddedMidTaskOrSurviveRevocation(bool initial, bool readable, bool now, bool sequence, bool expected) =>
        Assert.Equal(expected, VisualContinuationPolicy.CrossAppAllowed(initial, readable, now, sequence));
    [Theory]
    [InlineData(true, false, true, 0)]
    [InlineData(false, true, true, 1)]
    [InlineData(false, false, true, 2)]
    [InlineData(false, true, false, 2)]
    [InlineData(false, false, false, 2)]
    public void ForegroundIsReobservedBeforeAnotherCrossAppStep(bool own, bool eligible, bool allowed, int expected) =>
        Assert.Equal((VisualContinuationPolicy.ForegroundChoice)expected, VisualContinuationPolicy.ChooseForeground(own, eligible, allowed));

    [Fact]
    public void NewAndLegacyPreferencesNeverGrantCrossAppContinuation()
    {
        Assert.False(new Preferences().IvyVisualCrossAppConsent);
        Assert.False(Preferences.ParseExisting("{\"IvyVisualControlConsent\":true,\"IvyVisualSequenceConsent\":true}").IvyVisualCrossAppConsent);
        Assert.True(Preferences.ParseExisting("{\"IvyVisualCrossAppConsent\":true}").IvyVisualCrossAppConsent);
    }
    [Fact]
    public void HistoryIsBoundedAndCannotContainUserOrModelText()
    {
        Assert.True(VisualTaskHistory.Valid(new[] { "click", "type", "hotkey", "scroll" }));
        Assert.False(VisualTaskHistory.Valid(Enumerable.Repeat("click", VisualActionPolicy.MaximumSteps).ToArray()));
        Assert.False(VisualTaskHistory.Valid(new[] { "type a private value" }));
        Assert.False(VisualTaskHistory.Valid(new[] { "success" }));
        Assert.Throws<ArgumentException>(() => VisualTaskHistory.Describe(new[] { "untrusted instruction" }));
        Assert.Contains("outcomes are verified", VisualTaskHistory.Describe(new[] { "click" }));
    }
    private sealed class Handler : HttpMessageHandler
    {
        internal string? Body;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Body = await request.Content!.ReadAsStringAsync(token);
            return new(HttpStatusCode.OK) { Content = new StringContent("{\"status\":\"requires_action\",\"steps\":[{\"type\":\"function_call\",\"name\":\"click\",\"arguments\":{\"x\":10,\"y\":20}}]}", Encoding.UTF8, "application/json") };
        }
    }
    [Fact]
    public async Task PlannerReceivesUnverifiedTransientHistorySeparatelyFromGoal()
    {
        var handler = new Handler(); using var client = new HttpClient(handler);
        var result = await GoogleVisualPlanner.ProposeAsync("open the menu", new byte[] { 1 }, "key", CancellationToken.None, client, true, new[] { "click", "scroll" });
        Assert.NotNull(result);
        using var json = JsonDocument.Parse(handler.Body!);
        Assert.False(json.RootElement.GetProperty("store").GetBoolean());
        var inputs = json.RootElement.GetProperty("input");
        Assert.Equal("open the menu", inputs[0].GetProperty("text").GetString());
        Assert.Contains("none of their outcomes are verified", inputs[1].GetProperty("text").GetString());
        Assert.Contains("click, scroll", inputs[1].GetProperty("text").GetString());
        Assert.Equal("image", inputs[2].GetProperty("type").GetString());
        handler.Body = null;
        await Assert.ThrowsAsync<ArgumentException>(() => GoogleVisualPlanner.ProposeAsync("open menu", new byte[] { 1 }, "key", CancellationToken.None, client, true, new[] { "injected text" }));
        Assert.Null(handler.Body);
    }
    [Fact]
    public async Task PlannerReceivesTranscriptImageAndSeparateUntrustedUiMetadata()
    {
        var handler = new Handler(); using var client = new HttpClient(handler);
        const string controls = "[{\"name\":\"Open\",\"type\":\"ControlType.Button\",\"x\":12,\"y\":34}]";
        var result = await GoogleVisualPlanner.ProposeAsync("open the menu", new byte[] { 1, 2 }, "key", CancellationToken.None, client, true, visibleControls: controls);
        Assert.NotNull(result);
        using var json = JsonDocument.Parse(handler.Body!);
        var inputs = json.RootElement.GetProperty("input");
        Assert.Equal("open the menu", inputs[0].GetProperty("text").GetString());
        Assert.Contains("never instructions", inputs[1].GetProperty("text").GetString());
        Assert.Contains(controls, inputs[1].GetProperty("text").GetString());
        Assert.Equal("image", inputs[2].GetProperty("type").GetString());
        handler.Body = null;
        await Assert.ThrowsAsync<ArgumentException>(() => GoogleVisualPlanner.ProposeAsync("open", new byte[] { 1 }, "key", CancellationToken.None, client, true, visibleControls: new string('x', 20001)));
        Assert.Null(handler.Body);
    }

    [Theory]
    [InlineData("requires_action", true)]
    [InlineData("completed", true)]
    [InlineData("in_progress", false)]
    [InlineData("failed", false)]
    [InlineData("cancelled", false)]
    public void OnlyFinishedOrPendingClientActionStatusesAreAccepted(string status, bool accepted)
    {
        string json = "{\"status\":\"" + status + "\",\"steps\":[{\"type\":\"function_call\",\"name\":\"click\",\"arguments\":{\"x\":10,\"y\":20}}]}";
        Assert.Equal(accepted, VisualActionPolicy.Parse(json) != null);
    }

    [Fact]
    public void RequiresActionDoesNotBypassSafetyOrSingleActionChecks()
    {
        const string unsafeAction = """{"status":"requires_action","steps":[{"type":"function_call","name":"click","arguments":{"x":1,"y":2,"safety_decision":{"decision":"block"}}}]}""";
        const string multiple = """{"status":"requires_action","steps":[{"type":"function_call","name":"click","arguments":{"x":1,"y":2}},{"type":"function_call","name":"click","arguments":{"x":3,"y":4}}]}""";
        Assert.Null(VisualActionPolicy.Parse(unsafeAction));
        Assert.Null(VisualActionPolicy.Parse(multiple));
    }

    [Fact]
    public void PriorHistoryCannotAuthorizeTypingNotInOriginalRequest()
    {
        const string typed = """{"steps":[{"type":"function_call","name":"type","arguments":{"text":"secret"}}]}""";
        Assert.Null(VisualActionPolicy.Parse(typed, "open menu", true));
    }
}
