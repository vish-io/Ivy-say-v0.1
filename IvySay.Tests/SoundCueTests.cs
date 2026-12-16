using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace IvySay.Tests;

/// <summary>
/// The only sound the app makes is the cue that the microphone is live. An "off" tone played
/// after listening has stopped reads as a failure even when the words landed, so the start cue
/// is the whole audio contract: one call site, at listening start, and nothing else.
/// </summary>
public class SoundCueTests
{
    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "IvySay", "MainWindow.xaml.cs")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found");
    }

    [Fact]
    public void OnlyTheStartOfListeningPlaysASound()
    {
        string source = File.ReadAllText(Path.Combine(RepoRoot(), "IvySay", "MainWindow.xaml.cs"));
        var calls = Regex.Matches(source, @"StatusSounds\.\w+\(").Select(m => m.Value).ToArray();
        Assert.Equal(new[] { "StatusSounds.PlayStartAsync(", "StatusSounds.PlayStart(", "StatusSounds.PlayStartAsync(" }, calls);
        int replyMethod = source.IndexOf("private async Task<ActionReply?> RecordActionReplyAsync(", StringComparison.Ordinal);
        int replyMic = source.IndexOf("await input.StartAsync(token);", replyMethod, StringComparison.Ordinal);
        int replyCue = source.IndexOf("StatusSounds.PlayStartAsync(", replyMethod, StringComparison.Ordinal);
        int replyReady = source.IndexOf("Listening now:", replyMethod, StringComparison.Ordinal);
        Assert.True(replyMethod > 0 && replyMic > replyMethod && replyCue > replyMic && replyReady > replyCue, "The reply cue must follow microphone startup and precede the listening status");
        // Actions waits for its cue and excludes it before starting speech timing.
        int mic = source.IndexOf("await recorder.StartAsync(lifetime.Token);", StringComparison.Ordinal);
        int localCue = source.IndexOf("StatusSounds.PlayStartAsync(settingsSnapshot.StatusSounds", mic, StringComparison.Ordinal);
        int localOffset = source.IndexOf("actionAudioOffset = recorder!.CapturedBytes", localCue, StringComparison.Ordinal);
        int start = source.IndexOf("listeningStartedAt = Stopwatch.StartNew();", localOffset, StringComparison.Ordinal);
        Assert.True(mic > 0 && localCue > mic && localOffset > localCue && start > localOffset, "Actions must exclude the start cue");
    }

    [Fact]
    public void TheCueTakesNoOutcomeFrequency()
    {
        // One sound for "on": the old failure/success variants took a frequency each. The cue
        // takes only the on/off flag now, so there is no outcome sound left to call.
        string sounds = File.ReadAllText(Path.Combine(RepoRoot(), "IvySay", "StatusSounds.cs"));
        Assert.Contains("PlayStart(bool enabled)", sounds);
        Assert.DoesNotContain("int frequency", sounds);
        Assert.DoesNotContain("Play(bool enabled, int frequency)", sounds);
    }
}
