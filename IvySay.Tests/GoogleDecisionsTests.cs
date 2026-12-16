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
    private const string ValidRoute = """
        {"answers":{"route":{"type":"choice","choice":"screen_question","confidence":0.98,"probabilities":{"screen_question":0.96,"app":0.01,"window":0.01,"control":0.01,"typing":0.00,"keyboard":0.00,"other":0.01}},"only_question":{"type":"noul","noul":0.98}}}
        """;
    [Fact]
    public void BatchedDecisionRequiresAgreementAndCompleteDistribution()
    {
        Assert.True(GoogleDecisions.ScreenQuestionDecision(ValidRoute));
        Assert.False(GoogleDecisions.ScreenQuestionDecision(ValidRoute.Replace("0.98", "0.40")));
        Assert.False(GoogleDecisions.ScreenQuestionDecision(ValidRoute.Replace("0.96", "0.70")));
        Assert.False(GoogleDecisions.ScreenQuestionDecision(ValidRoute.Replace("\"choice\":\"screen_question\"", "\"choice\":\"other\"")));
        Assert.False(GoogleDecisions.ScreenQuestionDecision(ValidRoute.Replace(",\"other\":0.01", "")));
        Assert.False(GoogleDecisions.ScreenQuestionDecision("{}"));
    }
    [Fact]
    public void ConfidentControlRouteRequiresCompleteDistribution()
    {
        string control = ValidRoute.Replace("\"choice\":\"screen_question\"", "\"choice\":\"control\"")
            .Replace("\"screen_question\":0.96", "\"screen_question\":0.01")
            .Replace("\"control\":0.01", "\"control\":0.96");
        Assert.Equal("control", GoogleDecisions.ParseRoute(control));
        Assert.Null(GoogleDecisions.ParseRoute(control.Replace("0.96", "0.30")));
    }
    [Fact]
    public void ConfidentWindowRouteRequiresCompleteDistribution()
    {
        string window = ValidRoute.Replace("\"choice\":\"screen_question\"", "\"choice\":\"window\"")
            .Replace("\"screen_question\":0.96", "\"screen_question\":0.01")
            .Replace("\"window\":0.01", "\"window\":0.96");
        Assert.Equal("window", GoogleDecisions.ParseRoute(window));
        Assert.Null(GoogleDecisions.ParseRoute(window.Replace("0.96", "0.30")));
    }
    [Fact]
    public void ConfidentTypingRouteRequiresCompleteDistribution()
    {
        string typing = ValidRoute.Replace("\"choice\":\"screen_question\"", "\"choice\":\"typing\"")
            .Replace("\"screen_question\":0.96", "\"screen_question\":0.00")
            .Replace("\"typing\":0.00", "\"typing\":0.96");
        Assert.Equal("typing", GoogleDecisions.ParseRoute(typing));
    }
    [Fact]
    public void ConfidentKeyboardRouteRequiresCompleteDistribution()
    {
        string keyboard = ValidRoute.Replace("\"choice\":\"screen_question\"", "\"choice\":\"keyboard\"")
            .Replace("\"screen_question\":0.96", "\"screen_question\":0.00")
            .Replace("\"keyboard\":0.00", "\"keyboard\":0.96");
        Assert.Equal("keyboard", GoogleDecisions.ParseRoute(keyboard));
        Assert.Null(GoogleDecisions.ParseRoute(keyboard.Replace("0.96", "0.30")));
    }
    [Fact]
    public async Task BatchedRouteSendsIndependentQuestionsAndRejectsMalformedResponse()
    {
        var handler = new Handler();
        using var client = new HttpClient(handler);
        Assert.Null(await GoogleDecisions.ClassifyRequestAsync("Is the window open?", "key", CancellationToken.None, client));
        Assert.Contains("only_question", handler.Body);
        Assert.Contains("screen_question", handler.Body);
        Assert.Contains("\"choice\"", handler.Body);
    }
}
