namespace IvySay;

// Monotonic version prevents a foreground event between capture and wait from being lost.
internal sealed class ForegroundChangeSignal
{
    private readonly object sync = new();
    private long version;
    private TaskCompletionSource<long> next = NewSource();
    private static TaskCompletionSource<long> NewSource() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal long Version { get { lock (sync) return version; } }
    internal void Pulse()
    {
        TaskCompletionSource<long> previous; long value;
        lock (sync) { value = ++version; previous = next; next = NewSource(); }
        previous.TrySetResult(value);
    }
    internal Task<long> WaitAsync(long seen, CancellationToken token)
    {
        Task<long> task;
        lock (sync) task = seen != version ? Task.FromResult(version) : next.Task;
        return task.WaitAsync(token);
    }
}
