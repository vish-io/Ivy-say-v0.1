using IvySay;
using Xunit;

public class ActionExecutionGateTests
{
    [Fact]
    public async Task SlowWorkerKeepsLaneUntilActuallyFinishedEvenIfCallerStopsWaiting()
    {
        var gate = new ActionExecutionGate();
        using var started = new ManualResetEventSlim();
        using var finish = new ManualResetEventSlim();
        using var cancel = new CancellationTokenSource();
        int sent = 0;
        var running = gate.RunAsync(() => {
            started.Set(); finish.Wait();
            cancel.Token.ThrowIfCancellationRequested();
            Interlocked.Increment(ref sent);
        }, cancel.Token);
        Assert.True(started.Wait(TimeSpan.FromSeconds(3)));
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running.WaitAsync(cancel.Token));
        await Assert.ThrowsAsync<InvalidOperationException>(() => gate.RunAsync(() => Interlocked.Increment(ref sent), CancellationToken.None));
        Assert.Equal(0, sent);
        finish.Set();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
        Assert.Equal(0, sent);
        await gate.RunAsync(() => Interlocked.Increment(ref sent), CancellationToken.None);
        Assert.Equal(1, sent);
    }
    [Fact]
    public async Task ConcurrentApprovalsAreRefusedRatherThanQueued()
    {
        var gate = new ActionExecutionGate();
        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        int sent = 0;
        var first = gate.RunAsync(async token => { started.SetResult(true); await finish.Task; return 10; }, CancellationToken.None);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(3));
        await Assert.ThrowsAsync<InvalidOperationException>(() => gate.RunAsync(() => Interlocked.Increment(ref sent), CancellationToken.None));
        finish.SetResult(true);
        Assert.Equal(10, await first);
        Assert.Equal(0, sent);
    }
    [Fact]
    public async Task CancellationAndExceptionsReleaseLaneWithoutDispatchingStaleWork()
    {
        var gate = new ActionExecutionGate();
        using var cancel = new CancellationTokenSource(); cancel.Cancel();
        bool dispatched = false;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => gate.RunAsync(() => { dispatched = true; }, cancel.Token));
        Assert.False(dispatched);
        await Assert.ThrowsAsync<InvalidOperationException>(() => gate.RunAsync((Action)(() => throw new InvalidOperationException("worker")), CancellationToken.None));
        Assert.Equal(42, await gate.RunAsync(() => 42, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => gate.RunAsync<int>(_ => Task.FromException<int>(new InvalidOperationException("async")), CancellationToken.None));
        Assert.Equal(43, await gate.RunAsync(() => 43, CancellationToken.None));
    }
}
