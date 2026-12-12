using IvySay;
using Xunit;

namespace IvySay.Tests;

/// <summary>
/// The microphone that "works, then fails after a few minutes" is an endpoint Windows powered
/// down because nothing had it open. The keeper's whole job is to keep it open, so the things
/// worth pinning are the decisions it makes around that: which device it holds, that it does
/// not churn handles, and that failing to hold one is never treated as a dictation failure.
/// </summary>
public class MicrophoneKeeperTests
{
    [Fact]
    public void ResolvesTheSameDeviceADictationWould()
    {
        // The warm handle must be the input the user actually chose, otherwise the first press
        // still opens a cold device and the whole exercise is pointless.
        var devices = new IReadOnlyList<MicrophoneDevice> { new(0, "Speakers"), new(1, "Headset Mic") };
        var chosen = MicrophoneSelection.Resolve(devices, "Headset Mic");
        Assert.Equal(1, chosen.DeviceNumber);
        Assert.False(chosen.FellBack);

        // An unplugged saved device resolves to WAVE_MAPPER, so the keeper warms the default.
        var missing = MicrophoneSelection.Resolve(devices, "Gone Headset");
        Assert.Equal(-1, missing.DeviceNumber);
        Assert.True(missing.FellBack);
    }

    [Fact]
    public void AKeeperThatCannotOpenIsNotADictationFailure()
    {
        // There is no recording endpoint in CI, so Start must report "not held" rather than
        // throw: dictation still opens its own handle on demand and the user sees nothing
        // until they actually try to dictate.
        using var keeper = new MicrophoneKeeper();
        bool started = keeper.Start(null);
        Assert.False(keeper.IsRunning);
        // Whichever way CI behaves, the contract is the same: no exception escaped, and the
        // detail is a sentence from the classifier, never driver text.
        if (!started) Assert.False(string.IsNullOrWhiteSpace(keeper.Detail));
        keeper.EnsureRunning(null); // Must also never throw.
        keeper.Stop();
        keeper.Stop(); // Idempotent.
    }

    [Fact]
    public void DisposeStopsTheHandleAndIgnoresFurtherWork()
    {
        var keeper = new MicrophoneKeeper();
        keeper.Stop();
        keeper.Dispose();
        Assert.False(keeper.Start(null));
        Assert.False(keeper.IsRunning);
    }
}
