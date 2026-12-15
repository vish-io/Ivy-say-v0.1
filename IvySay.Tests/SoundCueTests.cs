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
        Assert.Equal(new[] { "StatusSounds.PlayStart(", "StatusSounds.PlayStartAsync(" }, calls);
        int replyMethod = source.IndexOf("private async Task<byte[]?> RecordActionReplyAsync(", StringComparison.Ordinal);
        int replyMic = source.IndexOf("await input.StartAsync(token);", replyMethod, StringComparison.Ordinal);
        int replyCue = source.IndexOf("StatusSounds.PlayStartAsync(", replyMethod, StringComparison.Ordinal);
        int replyReady = source.IndexOf("Listening now:", replyMethod, StringComparison.Ordinal);
        Assert.True(replyMethod > 0 && replyMic > replyMethod && replyCue > replyMic && replyReady > replyCue, "The reply cue must follow microphone startup and precede the listening status");
        // And it is fired as the recording begins, beside the moment speech can start.
        int start = source.IndexOf("listeningStartedAt = Stopwatch.StartNew();", StringComparison.Ordinal);
        int play = source.IndexOf("StatusSounds.PlayStart(", StringComparison.Ordinal);
        Assert.True(start > 0 && play > start && play - start < 120, "The cue must play at listening start");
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
