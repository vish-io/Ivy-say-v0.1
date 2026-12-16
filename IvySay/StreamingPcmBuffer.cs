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
    private long position;
    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    // System.Speech wraps input in an IStream and reads Length when attaching it,
    // then consults Position on every read even for a non-seekable stream. The live
    // stream has no known final length; a large sentinel prevents premature EOF.
    // Read still returns zero as soon as Complete drains the queue.
    public override long Length => long.MaxValue;
    public override long Position { get => Interlocked.Read(ref position); set => throw new NotSupportedException(); }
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
        Interlocked.Add(ref position, take);
        return take;
    }
    protected override void Dispose(bool disposing) { Complete(); base.Dispose(disposing); }
    public override void Flush() { }
    // SAPI probes the current position through IStream.Seek before it starts.
    // No movement is allowed: this is still a single-consumer live stream.
    public override long Seek(long offset, SeekOrigin origin)
    {
        long currentPosition = Position;
        if ((origin == SeekOrigin.Current && offset == 0) || (origin == SeekOrigin.Begin && offset == currentPosition)) return currentPosition;
        throw new NotSupportedException($"Live audio cannot seek: {origin}, {offset}, at {currentPosition}.");
    }
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
