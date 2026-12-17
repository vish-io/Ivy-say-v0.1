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
    public void PriorActionsSettingsDoNotEnableHandsFreeTyping()
    {
        var old = IvySay.Preferences.ParseExisting("{\"IvyActionsEnabled\":true,\"IvyWakeEnabled\":true}");
        Assert.False(old.IvyHandsFreeTypingEnabled);
        Assert.Contains("p.IvyHandsFreeTypingEnabled = true", Source("GardenWindow.xaml.cs"));
        Assert.Contains("Groq transcribes your request", Source("ActionSetupDialog.cs"));
    }
}
