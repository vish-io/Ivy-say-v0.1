using IvySay;
using Xunit;

public class SessionCoordinatorTests
{
    [Fact] public void LifecycleBlocksOverlappingSessionsAndRecovers()
    {
        var ports = new FakePorts(); var s = new SessionCoordinator(ports, ports, ports);
        Assert.True(s.TryBegin()); Assert.True(s.Busy); Assert.False(s.TryBegin());
        s.Prepared(true); Assert.False(s.Busy); Assert.False(s.TryBegin());
        s.BeginProcessing(); Assert.True(s.Busy); Assert.False(s.TryBegin());
        s.Complete(); Assert.Equal(SessionCoordinator.Phase.Idle, s.State); Assert.True(s.TryBegin());
        s.Prepared(false); Assert.Equal(SessionCoordinator.Phase.Idle, s.State);
    }
    [Fact] public async Task ReleaseWaitHasTimeoutAndCanBeCancelled()
    {
        await Assert.ThrowsAsync<TimeoutException>(() => ShortcutReleaseWait.WaitAsync(() => true, () => { }, TimeSpan.FromMilliseconds(20), CancellationToken.None));
        using var cts = new CancellationTokenSource(); cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ShortcutReleaseWait.WaitAsync(() => true, () => { }, TimeSpan.FromSeconds(1), cts.Token));
        await ShortcutReleaseWait.WaitAsync(() => false, () => throw new Exception(), TimeSpan.FromSeconds(1), CancellationToken.None);
    }
    [Fact] public async Task UsesInjectedTranscriptionFormattingAndInsertion()
    {
        var ports = new FakePorts(); var s = new SessionCoordinator(ports, ports, ports);
        Assert.Equal("heard", await s.TranscribeAsync(Array.Empty<byte>(), false, "", "", "", "", CancellationToken.None));
        Assert.Equal("formatted", await s.FormatAsync("heard", "", "", _ => Task.CompletedTask, CancellationToken.None, null, null, null, null, null));
        Assert.Equal("[{\"find\":\"heard\",\"replace\":\"formatted\"}]", await s.FormatEditsAsync("heard", "", "", _ => Task.CompletedTask, CancellationToken.None, null, null, null, null, null));
        s.Insert("formatted", IntPtr.Zero, IntPtr.Zero); Assert.Equal("formatted", ports.Inserted);
    }
    private sealed class FakePorts : ITranscriber, IFormatter, ITextInserter
    {
        public string? Inserted;
        public Task<string> TranscribeAsync(byte[] a, bool b, string c, string d, string e, string f, CancellationToken t) => Task.FromResult("heard");
        public Task WarmAsync(string key, CancellationToken token) => Task.CompletedTask;
        public Task<string> FormatAsync(string text, string key, string model, Func<string, Task> delta, CancellationToken token, string? app, string? vocabulary, string? mode, string? style, string? nearby, string? snippetData = null, string? revoked = null) => Task.FromResult("formatted");
        public Task<string> FormatEditsAsync(string text, string key, string model, Func<string, Task> delta, CancellationToken token, string? app, string? vocabulary, string? mode, string? style, string? nearby, string? revoked = null) => Task.FromResult("[{\"find\":\"heard\",\"replace\":\"formatted\"}]");
        public void Insert(string text, IntPtr window, IntPtr control, Action<char>? accepted = null, Action? validate = null) { validate?.Invoke(); Inserted = text; }
    }
}
