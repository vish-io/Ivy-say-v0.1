using System.Net;
using System.Net.Http;
using System.Text;
using IvySay;
using Xunit;

public class DecisionWindowSelectionTests
{
    private const string Valid = """
        {"answers":{"candidate":{"choice":"item0","confidence":0.98,"probabilities":{"item0":0.97,"item1":0.02,"none":0.01}},"scope":{"noul":0.98}}}
        """;
    private sealed class Handler : HttpMessageHandler
    {
        internal string? Body;
        internal string Reply = Valid;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Body = await request.Content!.ReadAsStringAsync(token);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Reply, Encoding.UTF8, "application/json") };
        }
    }
    [Fact]
    public async Task DecisionIncludesAvailableActionsScreenshotAndScope()
    {
        var handler = new Handler();
        using var client = new HttpClient(handler);
        Assert.Equal(0, await DecisionWindowSelection.SelectAsync("minimize the window", new byte[] { 1, 2, 3 }, new[] { "minimize", "maximize" }, "key", CancellationToken.None, client));
        Assert.Contains("image/png", handler.Body);
        Assert.Contains("scope", handler.Body);
        Assert.Contains("none", handler.Body);
        Assert.Contains("minimize", handler.Body);
    }
    [Fact]
    public async Task UnknownActionsAndUncertainRepliesFailClosed()
    {
        var handler = new Handler();
        using var client = new HttpClient(handler);
        Assert.Null(await DecisionWindowSelection.SelectAsync("close", new byte[] { 1 }, new[] { "close" }, "key", CancellationToken.None, client));
        Assert.Null(handler.Body);
        handler.Reply = Valid.Replace("0.98", "0.4");
        Assert.Null(await DecisionWindowSelection.SelectAsync("minimize", new byte[] { 1 }, new[] { "minimize", "maximize" }, "key", CancellationToken.None, client));
        handler.Reply = "{}";
        Assert.Null(await DecisionWindowSelection.SelectAsync("minimize", new byte[] { 1 }, new[] { "minimize", "maximize" }, "key", CancellationToken.None, client));
    }
}
