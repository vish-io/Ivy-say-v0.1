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
