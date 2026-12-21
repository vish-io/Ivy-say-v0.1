using IvySay;
using Xunit;

namespace IvySay.Tests;

public class PreRollBufferTests
{
    [Fact]
    public void EvictsOldestAndCapsAtHalfSecond()
    {
        var buffer = new PreRollBuffer();
        byte[] audio = Enumerable.Range(0, 24000).Select(i => (byte)(i % 251)).ToArray();
        buffer.Append(audio[..8000], 8000);
        buffer.Append(audio[8000..16000], 8000);
        buffer.Append(audio[16000..], 8000);
        Assert.Equal(16000, buffer.Count);
        using var output = new MemoryStream();
        Assert.Equal(16000, buffer.ConsumeInto(output));
        Assert.Equal(audio[8000..], output.ToArray());
        Assert.Equal(0, buffer.Count);
    }

    [Fact]
    public void LargeCallbackKeepsOnlyItsTailAndClearDiscardsIt()
    {
        var buffer = new PreRollBuffer();
        byte[] audio = Enumerable.Range(0, 20000).Select(i => (byte)(i % 251)).ToArray();
        buffer.Append(audio, audio.Length);
        using var output = new MemoryStream();
        buffer.ConsumeInto(output);
        Assert.Equal(audio[4000..], output.ToArray());
        buffer.Append(audio, audio.Length);
        buffer.Clear();
        using var empty = new MemoryStream();
        Assert.Equal(0, buffer.ConsumeInto(empty));
        Assert.Empty(empty.ToArray());
    }
}
