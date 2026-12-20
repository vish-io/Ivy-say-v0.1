using IvySay;
using Xunit;

public class PreRollBufferTests
{
    [Fact]
    public void RetainsOnlyTheNewestHalfSecondAndDrainsOnce()
    {
        var ring = new PreRollBuffer();
        var data = Enumerable.Range(0, 20000).Select(i => (byte)(i % 251)).ToArray();
        ring.Append(data.AsSpan(0, 8000));
        ring.Append(data.AsSpan(8000));
        Assert.Equal(PreRollBuffer.Capacity, ring.Count);
        Assert.Equal(data[^PreRollBuffer.Capacity..], ring.Drain());
        Assert.Equal(0, ring.Count);
        Assert.Empty(ring.Drain());
    }
    [Fact]
    public void ClearingAndOversizedInputAreBounded()
    {
        var ring = new PreRollBuffer();
        var data = Enumerable.Range(0, 20001).Select(i => (byte)(i % 251)).ToArray();
        ring.Append(data);
        Assert.Equal(data.AsSpan(4000, PreRollBuffer.Capacity).ToArray(), ring.Drain());
        ring.Append(new byte[] { 1, 2, 3, 4 });
        ring.Clear();
        Assert.Empty(ring.Drain());
    }
    [Fact]
    public void OptInDefaultsOff() => Assert.False(new Preferences().PreRollEnabled);
}
