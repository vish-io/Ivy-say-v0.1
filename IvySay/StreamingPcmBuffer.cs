using System.Collections.Concurrent;
using System.IO;

namespace IvySay;

// Single producer / single consumer stream for 16 kHz PCM. Completion or disposal
// wakes a blocked recognizer; audio never touches disk or the network here.
internal sealed class StreamingPcmBuffer : Stream
{
    private readonly BlockingCollection<byte[]> chunks = new(new ConcurrentQueue<byte[]>(), 256);
    private byte[]? current;
    private int offset;
    private int completed;
    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    internal void Append(byte[] bytes)
    {
        if (bytes.Length == 0) return;
        if ((bytes.Length & 1) != 0) throw new ArgumentException("PCM must contain whole samples.");
        if (Volatile.Read(ref completed) != 0 || !chunks.TryAdd(bytes)) throw new InvalidOperationException("Local recognition cannot keep up with audio capture.");
    }
    internal void Complete()
    {
        if (Interlocked.Exchange(ref completed, 1) == 0) chunks.CompleteAdding();
    }
    public override int Read(byte[] buffer, int start, int count)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        if (start < 0 || count < 0 || start > buffer.Length - count) throw new ArgumentOutOfRangeException();
        if (count == 0) return 0;
        while (current == null || offset == current.Length)
        {
            if (!chunks.TryTake(out current, Timeout.Infinite)) return 0;
            offset = 0;
        }
        int take = Math.Min(count, current.Length - offset);
        Buffer.BlockCopy(current, offset, buffer, start, take); offset += take;
        return take;
    }
    protected override void Dispose(bool disposing) { Complete(); base.Dispose(disposing); }
    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
