namespace IvySay;

// One process-wide input lane. A timed-out UIA provider can keep running, so the
// lane remains occupied until the worker actually returns, not until the UI stops
// waiting. Never queue an old approval behind another action: a busy lane refuses.
internal sealed class ActionExecutionGate
{
    internal static readonly ActionExecutionGate Shared = new();
    private readonly SemaphoreSlim lane = new(1, 1);

    // Consume inside the non-queueing lane, immediately before the worker begins.
    internal Task<T> RunApprovedAsync<T>(ActionApprovalCoordinator coordinator, ActionApprovalCoordinator.Lease lease, Func<T> operation, CancellationToken token) =>
        RunAsync(() => { token.ThrowIfCancellationRequested(); if (!coordinator.Consume(lease)) throw new InvalidOperationException("The action approval expired or is no longer valid. No input was sent."); return operation(); }, token);

    internal Task RunApprovedAsync(ActionApprovalCoordinator coordinator, ActionApprovalCoordinator.Lease lease, Action operation, CancellationToken token) =>
        RunApprovedAsync(coordinator, lease, () => { operation(); return true; }, token);

    internal Task<T> RunApprovedAsync<T>(ActionApprovalCoordinator coordinator, ActionApprovalCoordinator.Lease lease, Func<CancellationToken, Task<T>> operation, CancellationToken token) =>
        RunAsync(ct => { ct.ThrowIfCancellationRequested(); if (!coordinator.Consume(lease)) throw new InvalidOperationException("The action approval expired or is no longer valid. No input was sent."); return operation(ct); }, token);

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
