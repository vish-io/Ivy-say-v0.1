using IvySay;
using Xunit;

public class HistoryPolicyTests
{
    [Fact] public void HistoryDefaultsToOneWeekAndStaysOnForOldPreferences()
    {
        // History is encrypted per Windows account and is the only recovery path for a
        // dictation that failed to insert, so it ships enabled with the shortest retention.
        foreach (var p in new[] { new Preferences(), Preferences.ParseExisting("{}") })
        { Assert.True(p.HistoryEnabled); Assert.True(p.HistoryAudioEnabled); Assert.Equal(7, p.HistoryDays); }
        Assert.Equal(30, Preferences.ParseExisting("{\"HistoryDays\":999}").HistoryDays);
    }

    [Fact] public void SavedHistoryChoicesSurvive()
    {
        var p = Preferences.ParseExisting("{\"HistoryEnabled\":false,\"HistoryAudioEnabled\":false,\"HistoryDays\":90}");
        Assert.False(p.HistoryEnabled); Assert.False(p.HistoryAudioEnabled); Assert.Equal(90, p.HistoryDays);
    }
    [Fact] public void RetentionBoundsAndEligibility()
    {
        var now = new DateTimeOffset(2026, 1, 31, 0, 0, 0, TimeSpan.Zero);
        Assert.False(HistoryPolicy.Expired(now.AddDays(-7), now, 7));
        Assert.True(HistoryPolicy.Expired(now.AddDays(-7).AddSeconds(-1), now, 7));
        Assert.True(HistoryPolicy.Expired(now.AddMinutes(6), now, 30));
        Assert.False(HistoryPolicy.Eligible("", "output", null));
        Assert.False(HistoryPolicy.Eligible("raw", "", null));
        Assert.False(HistoryPolicy.Eligible(new string('a', HistoryPolicy.MaxTextChars + 1), "out", null));
        Assert.False(HistoryPolicy.Eligible("raw", "out", new byte[43]));
        Assert.False(HistoryPolicy.Eligible("raw", "out", new byte[HistoryPolicy.MaxWavBytes + 1]));
        Assert.True(HistoryPolicy.Eligible("raw", "out", null));
        Assert.True(HistoryPolicy.Eligible("raw", "out", new byte[44]));
    }
}
