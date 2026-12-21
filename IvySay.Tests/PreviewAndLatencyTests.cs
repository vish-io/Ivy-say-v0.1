using IvySay;
using Xunit;

public class PreviewAndLatencyTests
{
    [Fact]
    public void PreviewIsBoundedAndRemovesControlsWithoutSplittingEmoji()
    {
        Assert.Equal("abc def", DraftPreview.Tail("abc\n\u202edef"));
        Assert.Equal("🙂a", DraftPreview.Tail("hello🙂a", 3));
        Assert.Equal("a", DraftPreview.Tail("hello🙂a", 2));
        Assert.Equal("", DraftPreview.Tail("abc", 0));
        Assert.Equal(80, DraftPreview.Tail(new string('x', 200)).Length);
    }

    [Fact]
    public void PercentilesUseOnlyValidLocalSamples()
    {
        Assert.Null(LatencySummary.From(Array.Empty<long>()));
        var summary = LatencySummary.From(new long[] { -1, 30, 10, 20, 40, 3_600_001 })!.Value;
        Assert.Equal(4, summary.Count);
        Assert.Equal(20, summary.P50);
        Assert.Equal(40, summary.P95);
    }
}
