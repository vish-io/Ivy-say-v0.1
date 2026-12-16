using IvySay;
using Xunit;

public class StreamingPcmBufferTests
{
    [Fact] public async Task StreamsOrderedChunksAndEndsWhenCompleted()
    {
        using var stream = new StreamingPcmBuffer();
        var read = Task.Run(() => { var buffer = new byte[2]; var result = new List<byte>(); int n; while ((n = stream.Read(buffer, 0, buffer.Length)) > 0) result.AddRange(buffer.Take(n)); return result.ToArray(); });
        stream.Append(new byte[] { 1, 2, 3, 4 }); stream.Append(new byte[] { 5, 6 }); stream.Complete();
        Assert.Equal(new byte[] { 1, 2, 3, 4, 5, 6 }, await read.WaitAsync(TimeSpan.FromSeconds(3)));
        Assert.Throws<InvalidOperationException>(() => stream.Append(new byte[] { 0, 0 }));
    }
    [Fact] public async Task DisposeReleasesBlockedReader()
    {
        var stream = new StreamingPcmBuffer();
        var waiting = Task.Run(() => stream.Read(new byte[4], 0, 4));
        stream.Dispose(); Assert.Equal(0, await waiting.WaitAsync(TimeSpan.FromSeconds(3)));
    }
}
