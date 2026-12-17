using Xunit;

public class ActionContextFlowTests
{
    [Fact]
    public void LocalSnapshotIsCapturedBeforeCueAndSentOnlyAfterTranscription()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "IvySay", "MainWindow.xaml.cs"))) directory = directory.Parent;
        string source = File.ReadAllText(Path.Combine(directory!.FullName, "IvySay", "MainWindow.xaml.cs"));
        int capture = source.IndexOf("actionPreparation = CaptureInitialActionContextAsync", StringComparison.Ordinal);
        int cue = source.IndexOf("StatusSounds.PlayStartAsync(settingsSnapshot.StatusSounds", capture, StringComparison.Ordinal);
        int transcript = source.IndexOf("chunkSession.FinishAsync(transcriptionAudio)", cue, StringComparison.Ordinal);
        int plan = source.IndexOf("await RunAiActionAsync(raw", transcript, StringComparison.Ordinal);
        Assert.True(capture >= 0 && cue > capture && transcript > cue && plan > transcript);
        string preparation = File.ReadAllText(Path.Combine(directory.FullName, "IvySay", "ActionPreparation.cs"));
        Assert.DoesNotContain("HttpClient", preparation);
        Assert.DoesNotContain("GoogleVisualPlanner", preparation);
        Assert.Contains("IvyControlCandidateConsent ? initial!.Controls : null", source);
        Assert.Contains("if (!target.ActivateForAction()) return null;", source);
        Assert.Contains("if (Native.GetForegroundWindow() != target.Handle) return null;", source);
        Assert.Contains("No words were transcribed. Try again", source);
        Assert.Contains("Visual assistance stopped while {visualStage}", source);
    }
}
