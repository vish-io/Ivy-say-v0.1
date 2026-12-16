using System.Net;
using System.Net.Http;
using System.Text;
using IvySay;
using Xunit;

public class DecisionTaskbarSelectionTests
{
    private const string Valid = """
        {"answers":{"candidate":{"choice":"item0","confidence":0.98,"probabilities":{"item0":0.97,"item1":0.02,"none":0.01}},"scope":{"noul":0.98}}}
        """;
    [Fact]
    public void OnlyValidConfidentCompleteSelectionIsAccepted()
    {
        Assert.Equal(0, DecisionTaskbarSelection.Parse(Valid, 2));
        Assert.Null(DecisionTaskbarSelection.Parse(Valid.Replace("item0\",\"confidence", "none\",\"confidence"), 2));
        Assert.Null(DecisionTaskbarSelection.Parse(Valid.Replace("0.98", "0.30"), 2));
        Assert.Null(DecisionTaskbarSelection.Parse(Valid.Replace("0.97", "0.60"), 2));
        Assert.Null(DecisionTaskbarSelection.Parse(Valid.Replace(",\"none\":0.01", ""), 2));
        Assert.Null(DecisionTaskbarSelection.Parse(Valid, 1));
        Assert.Null(DecisionTaskbarSelection.Parse("{}", 2));
    }
    private sealed class Handler : HttpMessageHandler
    {
        internal string? Body;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Body = await request.Content!.ReadAsStringAsync(token);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Valid, Encoding.UTF8, "application/json") };
        }
    }
    [Fact]
    public async Task SelectionBatchesScopeScreenshotAndDynamicCandidates()
    {
        var handler = new Handler();
        using var client = new HttpClient(handler);
        var options = new[] { new DecisionTaskbarSelection.Option("Example Editor", 21, 90), new DecisionTaskbarSelection.Option("Browser", 40, 90) };
        Assert.Equal(0, await DecisionTaskbarSelection.SelectAsync("open editor", new byte[] { 1, 2, 3 }, options, "key", CancellationToken.None, client));
        Assert.Contains("Example Editor", handler.Body);
        Assert.Contains("image/png", handler.Body);
        Assert.Contains("scope", handler.Body);
        Assert.Contains("none", handler.Body);
    }
}
