using IvySay;
using Xunit;

public class ForegroundChangeSignalTests
{
    [Fact] public async Task DoesNotLoseEventsBetweenCaptureAndWait()
    {
        var signal = new ForegroundChangeSignal();
        long old = signal.Version; signal.Pulse();
        Assert.Equal(old + 1, await signal.WaitAsync(old, CancellationToken.None));
        var waiting = signal.WaitAsync(signal.Version, CancellationToken.None);
        Assert.False(waiting.IsCompleted); signal.Pulse();
        Assert.Equal(old + 2, await waiting.WaitAsync(TimeSpan.FromSeconds(2)));
    }
    [Fact] public async Task CancellationDoesNotSuppressFutureEvents()
    {
        var signal = new ForegroundChangeSignal(); using var cancel = new CancellationTokenSource();
        var waiting = signal.WaitAsync(signal.Version, cancel.Token); cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        var next = signal.WaitAsync(signal.Version, CancellationToken.None); signal.Pulse();
        Assert.Equal(1, await next.WaitAsync(TimeSpan.FromSeconds(2)));
    }
}
