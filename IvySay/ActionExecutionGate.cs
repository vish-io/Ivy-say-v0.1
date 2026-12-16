namespace IvySay;

// One process-wide input lane. A timed-out UIA provider can keep running, so the
// lane remains occupied until the worker actually returns, not until the UI stops
// waiting. Never queue an old approval behind another action: a busy lane refuses.
internal sealed class ActionExecutionGate
{
    internal static readonly ActionExecutionGate Shared = new();
    private readonly SemaphoreSlim lane = new(1, 1);

    internal async Task<T> RunAsync<T>(Func<T> operation, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!lane.Wait(0)) throw new InvalidOperationException("Another action is still finishing. No new input was sent.");
        try
        {
            token.ThrowIfCancellationRequested();
            return await Task.Run(operation, token).ConfigureAwait(false);
        }
        finally { lane.Release(); }
    }

    internal async Task RunAsync(Action operation, CancellationToken token)
    {
        await RunAsync(() => { operation(); return true; }, token).ConfigureAwait(false);
    }

    internal async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!lane.Wait(0)) throw new InvalidOperationException("Another action is still finishing. No new input was sent.");
        try
        {
            token.ThrowIfCancellationRequested();
            return await operation(token).ConfigureAwait(false);
        }
        finally { lane.Release(); }
    }
}
