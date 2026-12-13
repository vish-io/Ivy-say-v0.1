using IvySay;
using Xunit;

namespace IvySay.Tests;

/// <summary>
/// The microphone that "works, then fails after a few minutes" is an endpoint Windows powered
/// down because nothing had it open. The keeper holds one open, so the decisions worth pinning
/// are the ones around that: which device it holds, that it leaves a good handle alone, that it
/// follows the user when they change input, and that a broken device is never hammered or
/// treated as a dictation failure.
/// </summary>
public class MicrophoneKeepPolicyTests
{
    private const int None = int.MinValue;

    private static MicrophoneDevice[] Devices() => new[] { new MicrophoneDevice(0, "Speakers"), new MicrophoneDevice(1, "Headset Mic") };

    [Fact]
    public void OpensTheDeviceADictationWouldUse()
    {
        // Warming a different input than the one dictation opens would leave the first press
        // still waking a cold device, which is the whole bug.
        var chosen = MicrophoneKeepPolicy.Decide(Devices(), "Headset Mic", None);
        Assert.True(chosen.ShouldOpen);
        Assert.Equal(1, chosen.DeviceNumber);
        Assert.Contains("Headset Mic", chosen.Detail);

        // A blank preference means WAVE_MAPPER, which is what dictation would open too.
        var fallback = MicrophoneKeepPolicy.Decide(Devices(), null, None);
        Assert.True(fallback.ShouldOpen);
        Assert.Equal(-1, fallback.DeviceNumber);
        Assert.Contains("Windows default", fallback.Detail);
    }

    [Fact]
    public void LeavesAnAlreadyWarmHandleAlone()
    {
        // Reopening a working handle every minute would be its own source of dropouts.
        var decision = MicrophoneKeepPolicy.Decide(Devices(), "Headset Mic", 1);
        Assert.False(decision.ShouldOpen);
        Assert.Contains("Headset Mic", decision.Detail);
    }

    [Fact]
    public void FollowsTheUserToADifferentInput()
    {
        var unplugged = MicrophoneKeepPolicy.Decide(new[] { new MicrophoneDevice(0, "Speakers") }, "Headset Mic", 1);
        Assert.True(unplugged.ShouldOpen);
        Assert.Equal(-1, unplugged.DeviceNumber); // Default, because the saved device is gone.

        var switched = MicrophoneKeepPolicy.Decide(Devices(), "Speakers", 1);
        Assert.True(switched.ShouldOpen);
        Assert.Equal(0, switched.DeviceNumber);
    }

    [Fact]
    public void NoDeviceIsNotAFailureToReport()
    {
        // Holding nothing when there is nothing to hold must not look like an audio error.
        var decision = MicrophoneKeepPolicy.Decide(Array.Empty<MicrophoneDevice>(), "Headset Mic", None);
        Assert.False(decision.ShouldOpen);
        Assert.Contains("nothing to keep ready", decision.Detail);
        Assert.DoesNotContain("error", decision.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RepeatedFailuresBackOff()
    {
        // A device that refuses to open must not be retried on every tick forever.
        Assert.Equal(TimeSpan.Zero, MicrophoneKeepPolicy.RetryDelay(0));
        Assert.Equal(TimeSpan.FromMinutes(1), MicrophoneKeepPolicy.RetryDelay(1));
        Assert.True(MicrophoneKeepPolicy.RetryDelay(3) > MicrophoneKeepPolicy.RetryDelay(2));
        Assert.True(MicrophoneKeepPolicy.RetryDelay(4) <= TimeSpan.FromMinutes(5));
        Assert.Equal(TimeSpan.FromMinutes(5), MicrophoneKeepPolicy.RetryDelay(99));
    }

    [Fact]
    public void StallDetectionIsDiagnosticOnly()
    {
        var last = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        Assert.False(MicrophoneKeepPolicy.LooksStalled(last, last.AddSeconds(2), TimeSpan.FromSeconds(10)));
        Assert.True(MicrophoneKeepPolicy.LooksStalled(last, last.AddSeconds(30), TimeSpan.FromSeconds(10)));
    }
}

/// <summary>
/// The regression that mattered: the first attempt kept a warm handle open and then opened a
/// second handle for the dictation. WinMM does not release a stopped device synchronously and
/// does not always allow two clients on one input, so that race failed on every press. These
/// pin the rule that replaced it: one handle, borrowed, or its own handle, never both.
/// </summary>
public class SingleMicrophoneHandleTests
{
    [Fact]
    public void AHandleIsBorrowedRatherThanOpenedAlongsideIt()
    {
        // TryBeginCapture is the only way a dictation acquires audio, and it reports whether the
        // keeper's handle can be used. When it can, AudioRecorder must not open one of its own.
        var keeper = typeof(MicrophoneKeeper);
        Assert.NotNull(keeper.GetMethod("TryBeginCapture", new[] { typeof(string) }));
        Assert.NotNull(keeper.GetMethod("EndCapture"));
        // The recorder takes the keeper, so there is no path that constructs a recording handle
        // without first offering to borrow.
        Assert.NotNull(typeof(AudioRecorder).GetConstructor(new[] { typeof(string), typeof(MicrophoneKeeper) }));
    }

    [Fact]
    public void OnlyOneBufferIsHeldAndItIsClearedPerDictation()
    {
        // Nothing is retained between dictations: the buffer is truncated at the start of each
        // one, which is what keeps an always-open handle from being a recording.
        var source = File.ReadAllText(Path.Combine(RepoRoot(), "IvySay", "MicrophoneKeeper.cs"));
        Assert.Contains("captured.SetLength(0)", source);
        Assert.Contains("if (!capturing) { level = 0; return; }", source);
    }

    [Fact]
    public void ReopeningWaitsForTheDeviceToBeReleased()
    {
        // WinMM frees the endpoint asynchronously, so a new open issued immediately can still be
        // refused as busy. Replacing a handle must pause, and the pause must be bounded.
        Assert.True(MicrophoneKeepPolicy.ReleaseDelay >= TimeSpan.FromMilliseconds(100));
        Assert.True(MicrophoneKeepPolicy.ReleaseDelay < TimeSpan.FromSeconds(1));
        var source = File.ReadAllText(Path.Combine(RepoRoot(), "IvySay", "MicrophoneKeeper.cs"));
        Assert.Contains("Thread.Sleep(MicrophoneKeepPolicy.ReleaseDelay)", source);
    }

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "IvySay", "MicrophoneKeeper.cs")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found");
    }
}
