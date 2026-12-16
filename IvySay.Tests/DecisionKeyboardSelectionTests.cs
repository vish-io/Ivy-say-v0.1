using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using IvySay;
using Xunit;

public class DecisionKeyboardSelectionTests
{
    [Theory]
    [InlineData("press control plus shift plus f12", "11|10|7B")]
    [InlineData("press ctrl+s", "11|53")]
    [InlineData("press vk_ad", "AD")]
    [InlineData("press enter", "0D")]
    [InlineData("press control plus enter", "11|0D")]
    [InlineData("hold left control and press page down", "A2|22")]
    [InlineData("press shift and F 12", "10|7B")]
    [InlineData("press control and press s", "11|53")]
    public void CandidatesAreBuiltFromExplicitKeyWords(string request, string encoded) =>
        Assert.Contains(SpokenKeyboardCandidates.Build(request), option => option.Encoded == encoded);

    [Theory]
    [InlineData("hold left control and press page down")]
    [InlineData("press control and press s")]
    public void ModifierHoldAndPressIsOneChord(string request) => Assert.True(ActionPlanner.SingleStepEligible(request));

    [Fact]
    public void EnterIsNotInferredAndLimitsAreFailClosed()
    {
        Assert.DoesNotContain(SpokenKeyboardCandidates.Build("submit the form"), option => option.Encoded.Split('|').Contains("0D"));
        Assert.DoesNotContain(SpokenKeyboardCandidates.Build("use enter"), option => option.Encoded.Split('|').Contains("0D"));
        Assert.Empty(SpokenKeyboardCandidates.Build(new string('a', 201)));
        Assert.Empty(SpokenKeyboardCandidates.Build("press\nenter"));
        Assert.NotEmpty(SpokenKeyboardCandidates.Build("press enter"));
        Assert.DoesNotContain(SpokenKeyboardCandidates.Build("do not press enter"), option => option.Encoded.Split('|').Contains("0D"));
        Assert.False(SpokenKeyboardCandidates.ExplicitEnter("type \"press enter\" into the field"));
        Assert.False(SpokenKeyboardCandidates.ExplicitEnter("don't press enter"));
    }
    private sealed class Handler : HttpMessageHandler
    {
        internal string? Body;
        internal required string Reply;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Body = await request.Content!.ReadAsStringAsync(token);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Reply, Encoding.UTF8, "application/json") };
        }
    }
    private static string Reply(int count, int selected, double scope = .99)
    {
        var probabilities = Enumerable.Range(0, count).ToDictionary(i => "item" + i, i => i == selected ? 0.99 : 0.0);
        probabilities["none"] = 0.01;
        return JsonSerializer.Serialize(new { answers = new { candidate = new { choice = "item" + selected, confidence = .99, probabilities }, scope = new { noul = scope } } });
    }
    [Fact]
    public async Task DecisionSelectsOnlyOriginalCandidatesAndRequiresScope()
    {
        const string goal = "press control plus shift plus f12";
        var options = SpokenKeyboardCandidates.Build(goal);
        int index = Array.FindIndex(options, x => x.Encoded == "11|10|7B");
        Assert.True(index >= 0);
        var handler = new Handler { Reply = Reply(options.Length, index) };
        using var client = new HttpClient(handler);
        Assert.Equal(index, await DecisionKeyboardSelection.SelectAsync(goal, new byte[] { 1 }, options, "key", CancellationToken.None, client));
        Assert.Contains("image/png", handler.Body);
        Assert.Contains("scope", handler.Body);
        Assert.Contains("none", handler.Body);
        handler.Reply = Reply(options.Length, index, .2);
        Assert.Null(await DecisionKeyboardSelection.SelectAsync(goal, new byte[] { 1 }, options, "key", CancellationToken.None, client));
        handler.Body = null;
        var fabricated = new[] { new SpokenKeyboardCandidates.Candidate("fake", "0D", "enter") };
        Assert.Null(await DecisionKeyboardSelection.SelectAsync(goal, new byte[] { 1 }, fabricated, "key", CancellationToken.None, client));
        Assert.Null(handler.Body);
    }
    [Fact]
    public async Task CompoundRequestsDoNotReachProvider()
    {
        const string goal = "open a window then press control s";
        var handler = new Handler { Reply = "{}" };
        using var client = new HttpClient(handler);
        Assert.Null(await DecisionKeyboardSelection.SelectAsync(goal, new byte[] { 1 }, SpokenKeyboardCandidates.Build(goal), "key", CancellationToken.None, client));
        Assert.Null(handler.Body);
    }
}
