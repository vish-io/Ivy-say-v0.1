using System.Text;

namespace IvySay;

// Coalesces provider fragments into whole-word submissions without changing their text.
// An incomplete word and a trailing UTF-16 high surrogate stay buffered across deltas.
internal sealed class DirectStreamBuffer
{
    private const int MaxSubmission = 256;
    private readonly StringBuilder pending = new();
    private readonly Func<string, Task> submit;
    public DirectStreamBuffer(Func<string, Task> submit) => this.submit = submit;

    public async Task AppendAsync(string fragment)
    {
        pending.Append(fragment);
        await DrainAsync(false);
    }
    public Task FinishAsync() => DrainAsync(true);

    private async Task DrainAsync(bool finish)
    {
        while (pending.Length > 0)
        {
            int limit = Math.Min(pending.Length, MaxSubmission);
            int boundary = 0;
            for (int i = 0; i < limit; i++) if (char.IsWhiteSpace(pending[i])) boundary = i + 1;
            int length = boundary > 0 ? boundary : finish || pending.Length > MaxSubmission ? limit : 0;
            if (length == 0) return;
            // Never submit half a surrogate pair, even at a provider or size boundary.
            if (char.IsHighSurrogate(pending[length - 1]))
            {
                if (length == pending.Length && finish) throw new InvalidOperationException("The formatting stream ended with incomplete Unicode text.");
                length--;
            }
            if (length == 0) return;
            for (int i = 0; i < length; i++)
            {
                if (char.IsHighSurrogate(pending[i]))
                {
                    if (i + 1 >= length || !char.IsLowSurrogate(pending[i + 1])) throw new InvalidOperationException("The formatting stream contained invalid Unicode text.");
                    i++;
                }
                else if (char.IsLowSurrogate(pending[i])) throw new InvalidOperationException("The formatting stream contained invalid Unicode text.");
            }
            string text = pending.ToString(0, length);
            // Remove before calling: a partial OS submission must never be retried.
            pending.Remove(0, length);
            await submit(text);
        }
    }
}
