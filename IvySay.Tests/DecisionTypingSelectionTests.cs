using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using IvySay;
using Xunit;

public class DecisionTypingSelectionTests
{
    [Fact]
    public void BoundariesPreserveExactTextWithoutFourWordOrTenWordLimit()
    {
        const string request = "type this has more  than four words please into the title field now";
        var words = SpokenTextCandidates.Build(request);
        Assert.True(words.Length > 10);
        Assert.Equal("this has more  than four words please", SpokenTextCandidates.Extract(request, words, 1, 7));
        Assert.Null(SpokenTextCandidates.Extract(request, words, 7, 1));
        Assert.Null(SpokenTextCandidates.Extract(request, words, 0, words.Length));
        Assert.Null(SpokenTextCandidates.Extract("different text", words, 0, 1));
        var multiline = "type hello\nworld\tgoodbye into title";
        var multiWords = SpokenTextCandidates.Build(multiline);
        Assert.Equal("hello\nworld\tgoodbye", SpokenTextCandidates.Extract(multiline, multiWords, 1, 3));
        Assert.Empty(SpokenTextCandidates.Build("type hello\0world"));
        Assert.Empty(SpokenTextCandidates.Build("type hello into title press enter"));
        Assert.Empty(SpokenTextCandidates.Build(new string('a', 201)));
        var confirmation = SpokenTextCandidates.Build("type yes into title");
        Assert.Equal("yes", SpokenTextCandidates.Extract("type yes into title", confirmation, 1, 1));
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
    private static object Answer(int count, int selected, double confidence = .99)
    {
        var probabilities = Enumerable.Range(0, count).ToDictionary(i => "item" + i, i => i == selected ? 0.99 : 0.0);
        probabilities["none"] = 0.01;
        return new { choice = "item" + selected, confidence, probabilities };
    }
    private static string Reply(int fields, int words, int first, int last, double confidence = .99) =>
        JsonSerializer.Serialize(new { answers = new { field = Answer(fields, 0), first = Answer(words, first, confidence), last = Answer(words, last), scope = new { noul = 0.99 } } });

    [Fact]
    public async Task FieldAndLongTextBoundariesAreSelectedInOneRequest()
    {
        const string goal = "type this has more  than four words please into the title field now";
        var words = SpokenTextCandidates.Build(goal);
        var handler = new Handler { Reply = Reply(1, words.Length, 1, 7) };
        using var client = new HttpClient(handler);
        var fields = new[] { new DecisionTypingSelection.Field("Title", 50, 60) };
        var result = await DecisionTypingSelection.SelectAsync(goal, new byte[] { 1, 2 }, fields, "key", CancellationToken.None, client);
        Assert.Equal(new DecisionTypingSelection.Selection(0, "this has more  than four words please"), result);
        Assert.Contains("image/png", handler.Body);
        Assert.Contains("first", handler.Body);
        Assert.Contains("last", handler.Body);
        Assert.Contains("scope", handler.Body);
    }
    [Fact]
    public async Task InvalidOrAmbiguousChoicesCannotProduceText()
    {
        const string goal = "type hello into title";
        var words = SpokenTextCandidates.Build(goal);
        var handler = new Handler { Reply = Reply(1, words.Length, 2, 1) };
        using var client = new HttpClient(handler);
        var fields = new[] { new DecisionTypingSelection.Field("Title", 0, 0) };
        Assert.Null(await DecisionTypingSelection.SelectAsync(goal, new byte[] { 1 }, fields, "key", CancellationToken.None, client));
        handler.Reply = Reply(1, words.Length, 1, 1, .40);
        Assert.Null(await DecisionTypingSelection.SelectAsync(goal, new byte[] { 1 }, fields, "key", CancellationToken.None, client));
        handler.Reply = "{}";
        Assert.Null(await DecisionTypingSelection.SelectAsync(goal, new byte[] { 1 }, fields, "key", CancellationToken.None, client));
        handler.Body = null;
        Assert.Null(await DecisionTypingSelection.SelectAsync("type hello into title press enter", new byte[] { 1 }, fields, "key", CancellationToken.None, client));
        Assert.Null(handler.Body);
    }
}
