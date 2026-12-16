using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using IvySay;
using Xunit;

public class DecisionTypingSelectionTests
{
    [Fact]
    public void SpansAreExactBoundedAndNeverContainApprovalWords()
    {
        string request = "type hello world into title";
        string[] spans = SpokenTextCandidates.Build(request);
        Assert.Contains("hello world", spans);
        Assert.All(spans, value => Assert.Contains(value, request, StringComparison.Ordinal));
        Assert.DoesNotContain(SpokenTextCandidates.Build("type yes into title"), value => value.Contains("yes", StringComparison.OrdinalIgnoreCase));
        Assert.Empty(SpokenTextCandidates.Build("one two three four five six seven eight nine ten eleven"));
        Assert.Empty(SpokenTextCandidates.Build("type hello\nworld"));
        Assert.Empty(SpokenTextCandidates.Build("type hello into title press enter"));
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
    private static object Answer(int count, int selected)
    {
        var probabilities = Enumerable.Range(0, count).ToDictionary(i => "item" + i, i => i == selected ? 0.99 : 0.0);
        probabilities["none"] = 0.01;
        return new { choice = "item" + selected, confidence = 0.99, probabilities };
    }
    [Fact]
    public async Task ExactTextAndFieldAreChosenInOneRequest()
    {
        const string goal = "type hello world into title";
        string[] spans = SpokenTextCandidates.Build(goal);
        int textIndex = Array.IndexOf(spans, "hello world");
        var handler = new Handler { Reply = JsonSerializer.Serialize(new { answers = new { field = Answer(1, 0), text = Answer(spans.Length, textIndex), scope = new { noul = 0.99 } } }) };
        using var client = new HttpClient(handler);
        var fields = new[] { new DecisionTypingSelection.Field("Title", 50, 60) };
        var result = await DecisionTypingSelection.SelectAsync(goal, new byte[] { 1, 2 }, fields, spans, "key", CancellationToken.None, client);
        Assert.Equal(new DecisionTypingSelection.Selection(0, textIndex), result);
        Assert.Contains("image/png", handler.Body);
        Assert.Contains("hello world", handler.Body);
        Assert.Contains("scope", handler.Body);
        handler.Reply = handler.Reply.Replace("0.99", "0.10");
        Assert.Null(await DecisionTypingSelection.SelectAsync(goal, new byte[] { 1 }, fields, spans, "key", CancellationToken.None, client));
    }
    [Fact]
    public async Task InventedTextIsNotSent()
    {
        var handler = new Handler { Reply = "{}" };
        using var client = new HttpClient(handler);
        Assert.Null(await DecisionTypingSelection.SelectAsync("type hello into title", new byte[] { 1 }, new[] { new DecisionTypingSelection.Field("Title", 0, 0) }, new[] { "fabricated" }, "key", CancellationToken.None, client));
        Assert.Null(handler.Body);
    }
}
