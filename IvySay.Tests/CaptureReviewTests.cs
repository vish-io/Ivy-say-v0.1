using IvySay;
using Xunit;

namespace IvySay.Tests;

public class CaptureReviewTests
{
    [Fact]
    public void CutOffWithMissingChunksStillExplainsMarkers()
    {
        string? message = CaptureReview.Explanation(true, false, true, true);
        Assert.NotNull(message);
        Assert.Contains("memory limit", message);
        Assert.Contains("missing or uncertain", message);
    }

    [Fact]
    public void CompleteCaptureNeedsNoSpecialReview() =>
        Assert.Null(CaptureReview.Explanation(false, false, false, false));

    [Theory]
    [InlineData(true, false, false, false, "memory limit")]
    [InlineData(false, true, false, false, "memory limit")]
    [InlineData(false, false, true, false, "may be incomplete")]
    [InlineData(false, false, false, true, "marked sections")]
    public void IncompleteCaptureIsNeverPresentedAsFullyInserted(bool safety, bool bytes, bool interrupted, bool chunks, string expected)
    {
        string? message = CaptureReview.Explanation(safety, bytes, interrupted, chunks);
        Assert.NotNull(message);
        Assert.Contains(expected, message);
        Assert.Contains("Nothing was inserted", message);
    }
}
