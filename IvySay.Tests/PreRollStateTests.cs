using IvySay;
using Xunit;

namespace IvySay.Tests;

public class PreRollStateTests
{
    private static PreRollState Ready()
    {
        var state = new PreRollState();
        state.SetEnabled(true);
        state.DeviceOpened();
        return state;
    }

    [Fact]
    public void PrependConsumesBufferAndTooShortRequiresNewAudio()
    {
        var state = Ready();
        byte[] audio = Enumerable.Range(0, 16000).Select(i => (byte)(i % 251)).ToArray();
        state.AddIdleAudio(audio, audio.Length);
        using var capture = new MemoryStream();
        Assert.Equal(16000, state.BeginCapture(capture));
        Assert.Equal(audio, capture.ToArray());
        Assert.Equal(0, state.Count);
        Assert.False(PreRollState.HasMinimumNewAudio((int)capture.Length, 16000, 3200));
        state.AddIdleAudio(audio, audio.Length);
        Assert.Equal(0, state.Count);
        capture.Write(new byte[3200]);
        Assert.True(PreRollState.HasMinimumNewAudio((int)capture.Length, 16000, 3200));
        var wav = WavEncoder.Encode16KhzMono(capture.ToArray());
        Assert.Equal(audio, wav[44..(44 + audio.Length)]);
        state.EndCapture();
        Assert.False(state.Active);
        state.Resume();
        Assert.True(state.Active);
    }

    [Fact]
    public void DisabledOrClosedKeeperNeverBuffers()
    {
        var state = new PreRollState();
        byte[] audio = new byte[16000];
        state.SetEnabled(true);
        state.AddIdleAudio(audio, audio.Length);
        Assert.Equal(0, state.Count);
        state.DeviceOpened();
        state.SetEnabled(false);
        state.AddIdleAudio(audio, audio.Length);
        Assert.Equal(0, state.Count);
        using var capture = new MemoryStream();
        Assert.Equal(0, state.BeginCapture(capture));
    }

    [Fact]
    public void PauseDiscardExitDeviceChangeAndDisableClearImmediately()
    {
        var state = Ready();
        byte[] audio = new byte[100];
        void Fill() { state.AddIdleAudio(audio, audio.Length); Assert.Equal(audio.Length, state.Count); }
        Fill(); state.SetPaused(true); Assert.Equal(0, state.Count);
        state.SetPaused(false); Fill(); state.EndCapture(); Assert.Equal(0, state.Count);
        Fill(); state.DeviceClosed(); Assert.Equal(0, state.Count);
        state.DeviceOpened(); Fill(); state.SetEnabled(false); Assert.Equal(0, state.Count);
        state.SetEnabled(true); Fill(); state.Suspend(); Assert.Equal(0, state.Count);
        state.AddIdleAudio(audio, audio.Length); Assert.Equal(0, state.Count);
        state.Resume(); Fill(); state.Clear(); Assert.Equal(0, state.Count);
        Fill(); state.DeviceOpened(); Assert.Equal(0, state.Count);
    }
}
