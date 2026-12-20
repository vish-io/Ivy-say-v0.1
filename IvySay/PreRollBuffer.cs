namespace IvySay;

// Caller synchronizes access. At 16 kHz, 16-bit mono, 16,000 bytes is 500 ms.
// This buffer is never written to disk; Drain returns only the prefix for a new recording.
internal sealed class PreRollBuffer
{
    internal const int Capacity = 16000;
    private readonly byte[] data = new byte[Capacity];
    private int start, count;
    internal int Count => count;
    internal void Append(ReadOnlySpan<byte> input)
    {
        if ((input.Length & 1) != 0) input = input[..^1]; // Keep PCM samples intact.
        if (input.Length >= Capacity)
        {
            input[^Capacity..].CopyTo(data);
            start = 0; count = Capacity; return;
        }
        foreach (byte value in input)
        {
            if (count == Capacity) { data[start] = value; start = (start + 1) % Capacity; }
            else { data[(start + count) % Capacity] = value; count++; }
        }
    }
    internal byte[] Drain()
    {
        var result = new byte[count];
        for (int i = 0; i < count; i++) result[i] = data[(start + i) % Capacity];
        Clear(); return result;
    }
    internal void Clear() { Array.Clear(data); start = count = 0; }
}
