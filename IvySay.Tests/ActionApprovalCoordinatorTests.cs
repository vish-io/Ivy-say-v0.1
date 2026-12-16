using IvySay;
using Xunit;

public class ActionApprovalCoordinatorTests
{
    [Fact]
    public void ApprovalIsSingleUseAndBoundToCurrentSessionAndStep()
    {
        long now = 100;
        var coordinator = new ActionApprovalCoordinator(() => now, 10);
        Assert.Null(coordinator.Propose());
        coordinator.Start();
        var first = coordinator.Propose()!;
        var second = coordinator.Propose()!;
        Assert.Null(coordinator.Approve(first));
        var lease = coordinator.Approve(second)!;
        Assert.Null(coordinator.Approve(second));
        Assert.True(coordinator.Consume(lease));
        Assert.False(coordinator.Consume(lease));
        var old = coordinator.Approve(coordinator.Propose()!)!;
        coordinator.Start();
        Assert.False(coordinator.Consume(old));
        Assert.Null(coordinator.Approve(second));
        var current = coordinator.Approve(coordinator.Propose()!)!;
        coordinator.Invalidate();
        Assert.False(coordinator.Consume(current));
    }

    [Fact]
    public void ExpiredOrClockReversedApprovalCannotExecute()
    {
        long now = 100;
        var c = new ActionApprovalCoordinator(() => now, 10); c.Start();
        var expired = c.Approve(c.Propose()!)!;
        now = 111;
        Assert.False(c.Consume(expired));
        now = 100;
        Assert.False(c.Consume(expired));
        var reversed = c.Approve(c.Propose()!)!;
        now = 99;
        Assert.False(c.Consume(reversed));
    }

    [Fact]
    public async Task InvalidationReplayAndCancellationCannotDispatch()
    {
        var gate = new ActionExecutionGate();
        var c = new ActionApprovalCoordinator(); c.Start();
        var lease = c.Approve(c.Propose()!)!;
        c.Invalidate();
        int inputs = 0;
        await Assert.ThrowsAsync<InvalidOperationException>(() => gate.RunApprovedAsync(c, lease, () => Interlocked.Increment(ref inputs), CancellationToken.None));
        Assert.Equal(0, inputs);
        c.Start();
        lease = c.Approve(c.Propose()!)!;
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => gate.RunApprovedAsync(c, lease, () => Interlocked.Increment(ref inputs), cancelled.Token));
        c.Invalidate();
        await Assert.ThrowsAsync<InvalidOperationException>(() => gate.RunApprovedAsync(c, lease, () => Interlocked.Increment(ref inputs), CancellationToken.None));
        Assert.Equal(0, inputs);
        c.Start();
        lease = c.Approve(c.Propose()!)!;
        await gate.RunApprovedAsync(c, lease, () => Interlocked.Increment(ref inputs), CancellationToken.None);
        await Assert.ThrowsAsync<InvalidOperationException>(() => gate.RunApprovedAsync(c, lease, () => Interlocked.Increment(ref inputs), CancellationToken.None));
        Assert.Equal(1, inputs);
    }

    [Fact]
    public async Task BusyLaneDoesNotQueueAnOldApproval()
    {
        var gate = new ActionExecutionGate();
        var c = new ActionApprovalCoordinator(); c.Start();
        var lease = c.Approve(c.Propose()!)!;
        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var busy = gate.RunAsync(async token => { started.SetResult(true); await release.Task; return true; }, CancellationToken.None);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(3));
        int inputs = 0;
        await Assert.ThrowsAsync<InvalidOperationException>(() => gate.RunApprovedAsync(c, lease, () => Interlocked.Increment(ref inputs), CancellationToken.None));
        c.Invalidate(); release.SetResult(true); await busy;
        Assert.Equal(0, inputs);
        await Assert.ThrowsAsync<InvalidOperationException>(() => gate.RunApprovedAsync(c, lease, () => Interlocked.Increment(ref inputs), CancellationToken.None));
        Assert.Equal(0, inputs);
    }
}
