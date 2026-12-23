using System.Net;
using System.Net.Http;
using IvySay;
using Xunit;

namespace IvySay.Tests;

public class ServiceRecoveryTests
{
    [Theory]
    [InlineData(401, "API key")]
    [InlineData(403, "permissions")]
    [InlineData(408, "timed out")]
    [InlineData(429, "limit")]
    [InlineData(413, "too large")]
    [InlineData(500, "temporarily unavailable")]
    public void ServiceErrorsExplainTheSafeNextStepWithoutProviderContent(int status, string expected)
    {
        var exception = new HttpRequestException("secret response body", null, (HttpStatusCode)status);
        string text = FailureDetails.Explain(exception, "Transcription");
        Assert.Contains(expected, text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secret response body", text);
    }

    [Theory]
    [InlineData(1, "Connection failed")]
    [InlineData(4, "limit")]
    [InlineData(5, "unavailable")]
    [InlineData(6, "unreadable")]
    public void OfferExplainsReasonAndOriginalExpiry(int categoryValue, string expected)
    {
        var expires = new DateTimeOffset(2026, 1, 1, 12, 34, 0, TimeSpan.Zero);
        string text = RetryCopy.Detail((RetryFailureCategory)categoryValue, expires);
        Assert.Contains(expected, text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(expires.ToLocalTime().ToString("t"), text);
        Assert.Contains("sends it again", text);
        Assert.Contains("memory", text);
    }
}
