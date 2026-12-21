using System.IO;

namespace IvySay;

// A fixed-size PCM ring. Its owner serializes all access with the microphone lock.
internal sealed class PreRollBuffer
{
    internal const int Capacity = 16000; // 500 ms, 16 kHz, mono, 16-bit PCM
    private readonly byte[] data = new byte[Capacity];
    private int start;
    private int count;

    internal int Count => count;

    internal void Append(byte[] source, int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        if (length > source.Length) throw new ArgumentOutOfRangeException(nameof(length));
        if (length >= Capacity)
        {
            Buffer.BlockCopy(source, length - Capacity, data, 0, Capacity);
            start = 0;
            count = Capacity;
            return;
        }
        int excess = Math.Max(0, count + length - Capacity);
        start = (start + excess) % Capacity;
        count -= excess;
        int end = (start + count) % Capacity;
        int first = Math.Min(length, Capacity - end);
        Buffer.BlockCopy(source, 0, data, end, first);
        Buffer.BlockCopy(source, first, data, 0, length - first);
        count += length;
    }

    internal int ConsumeInto(Stream destination)
    {
        int written = count;
        int first = Math.Min(count, Capacity - start);
        destination.Write(data, start, first);
        destination.Write(data, 0, count - first);
        Clear();
        return written;
    }

    internal void Clear()
    {
        Array.Clear(data);
        start = 0;
        count = 0;
    }
}
