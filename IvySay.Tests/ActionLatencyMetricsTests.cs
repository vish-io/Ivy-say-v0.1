using IvySay;
using Xunit;

public class ActionLatencyMetricsTests
{
    [Fact] public void NearestRankPercentilesAndSampleCountAreExplicit()
    {
        var m = new ActionLatencyMetrics();
        foreach (var value in new[] { 5d, 1, 3, 2, 4 }) m.Add("stage", value);
        Assert.Equal(3, ActionLatencyMetrics.Percentile(new[] { 5d, 1, 3, 2, 4 }, .5));
        Assert.Equal(5, ActionLatencyMetrics.Percentile(new[] { 5d, 1, 3, 2, 4 }, .95));
        Assert.Equal(5, ActionLatencyMetrics.Percentile(new[] { 5d, 1, 3, 2, 4 }, .99));
        Assert.Contains("n=5", m.Report());
        Assert.Contains("not representative", m.Report());
    }
    [Fact] public void TimingsExcludeTaskContentAndReportAttemptBoundaries()
    {
        var metrics = new ActionLatencyMetrics(); var task = new ActionLatencySession(metrics);
        task.SpeechEnded(); task.TranscriptReady(); task.ProposalReady(); task.Approved(); task.Dispatch(); task.Complete();
        var report = metrics.Report();
        Assert.Contains("Speech end → transcript", report);
        Assert.Contains("Approval → dispatch start", report);
        Assert.Contains("Speech end → task end", report);
    }
}
