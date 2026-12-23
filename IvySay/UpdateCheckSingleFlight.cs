namespace IvySay;

// All callers await the same in-flight check, including a manual check that
// arrives during startup. Completion and errors are shared with every caller.
internal sealed class UpdateCheckSingleFlight
{
    private readonly object gate = new();
    private Task? current;

    internal Task Run(Func<Task> operation)
    {
        TaskCompletionSource completion;
        lock (gate)
        {
            if (current is { IsCompleted: false }) return current;
            completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
            current = completion.Task;
        }
        _ = CompleteAsync(operation, completion);
        return completion.Task;
    }
    private static async Task CompleteAsync(Func<Task> operation, TaskCompletionSource completion)
    {
        try { await operation(); completion.TrySetResult(); }
        catch (OperationCanceledException ex) { completion.TrySetCanceled(ex.CancellationToken); }
        catch (Exception ex) { completion.TrySetException(ex); }
    }
}
