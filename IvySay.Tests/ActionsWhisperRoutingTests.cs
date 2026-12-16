using Xunit;

public class ActionsWhisperRoutingTests
{
    private static string Source(string file)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "IvySay", file))) directory = directory.Parent;
        return File.ReadAllText(Path.Combine(directory!.FullName, "IvySay", file));
    }

    [Fact]
    public void RequestsAndRepliesUseWhisperWithoutLiveFixedGrammarStop()
    {
        string source = Source("MainWindow.xaml.cs");
        Assert.DoesNotContain("ActionAudioControl.Recognize(", source);
        Assert.DoesNotContain("StartProcessingStopAsync(", source);
        Assert.DoesNotContain("new LocalActionSpeech(", source);
        Assert.Contains("chunkSession.FinishAsync(transcriptionAudio)", source);
        Assert.Contains("TranscribeActionReplyAsync(recorded.Audio", source);
        Assert.Contains("ActionVoiceControl.Parse(raw)", source);
    }

    [Fact]
    public void FormerLocalUsersMustOptInBeforeWhisperCanStart()
    {
        string source = Source("MainWindow.xaml.cs");
        int guard = source.IndexOf("if (actionSettings.IvyActionsLocalSpeech)", StringComparison.Ordinal);
        int start = source.IndexOf("actionsRecording = true;", guard, StringComparison.Ordinal);
        Assert.True(guard >= 0 && start > guard);
        Assert.Contains("return;", source[guard..start]);
        Assert.Contains("p.IvyActionsLocalSpeech = false", Source("GardenWindow.xaml.cs"));
        Assert.Contains("sent to Groq Whisper", Source("ActionSetupDialog.cs"));
    }
}
