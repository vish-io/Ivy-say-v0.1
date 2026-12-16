using System.Net;
using System.Net.Http;
using System.Text;
using Xunit;

namespace IvySay.Tests;

public class GoogleDecisionsTests
{
    private sealed class Handler : HttpMessageHandler
    {
        internal string? Body;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Body = await request.Content!.ReadAsStringAsync(token);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"answers\":{\"screen\":{\"noul\":0.97}}}", Encoding.UTF8, "application/json") };
        }
    }
    [Fact]
    public async Task RoutingSendsTextAndParsesProbability()
    {
        var handler = new Handler();
        using var client = new HttpClient(handler);
        Assert.Equal(.97, await GoogleDecisions.IsScreenQuestionAsync("Is the window open?", "key", CancellationToken.None, client));
        Assert.Contains("Is the window open?", handler.Body);
        Assert.Contains("gemini-decision-1", handler.Body);
        Assert.DoesNotContain("image/png", handler.Body);
    }
    [Fact]
    public async Task InvalidRequestDoesNotSend()
    {
        var handler = new Handler();
        using var client = new HttpClient(handler);
        Assert.Null(await GoogleDecisions.IsScreenQuestionAsync(new string('a', 201), "key", CancellationToken.None, client));
        Assert.Null(handler.Body);
    }
}
