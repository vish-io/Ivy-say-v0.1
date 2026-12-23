using IvySay;
using Xunit;

namespace IvySay.Tests;

public class PreRollPlaybackTests
{
    [Fact]
    public void PreRollIsNeverPassedToPlaybackButNormalAudioIsUnchanged()
    {
        byte[] wav = { 1, 2, 3, 4 };
        Assert.Null(PlaybackPrivacy.ForWindow(wav, true));
        Assert.Same(wav, PlaybackPrivacy.ForWindow(wav, false));
    }

    [Fact]
    public void RetryPreservesActualPreRollProvenanceWithoutChangingRetention()
    {
        byte[] wav = { 1, 2, 3, 4 };
        var failed = new FailedDictation(wav, new Preferences(), "", IntPtr.Zero, IntPtr.Zero, 0,
            null, "model", RetryFailureCategory.Network, DateTimeOffset.UtcNow, preRollUsed: true);
        var store = new FailedAudioStore();
        Assert.Equal(FailedAudioKeep.Kept, store.Keep(failed));
        var retry = store.Live(DateTimeOffset.UtcNow)!;
        Assert.True(retry.PreRollUsed);
        Assert.Same(wav, retry.Audio);
        Assert.Null(PlaybackPrivacy.ForWindow(retry.Audio, retry.PreRollUsed));
        store.Clear();
        Assert.False(store.HasAudio);
    }

    [Fact]
    public void BothComparisonPathsAndReviewUseThePrivacyDecisionAndRetriesSkipHistory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "IvySay", "MainWindow.xaml.cs"))) directory = directory.Parent;
        Assert.NotNull(directory);
        string source = File.ReadAllText(Path.Combine(directory!.FullName, "IvySay", "MainWindow.xaml.cs"));
        Assert.Equal(3, source.Split("PlaybackPrivacy.ForWindow(wav, preRollUsed)").Length - 1);
        Assert.Equal(2, source.Split("preferences.HistoryEnabled && !isSnippet && !retried").Length - 1);
        Assert.Contains("savedPreRollUsed: failed.PreRollUsed", source);
        Assert.Contains("failed.PreRollUsed, failed.CaptureLimited, failed.CaptureInterrupted) == RetryOffer.None", source);
        Assert.Contains("savedCaptureLimited: failed.CaptureLimited", source);
        Assert.Contains("savedCaptureInterrupted: failed.CaptureInterrupted", source);
    }
}
