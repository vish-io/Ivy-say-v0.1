namespace IvySay;
internal static class ShortcutReleaseWait
{
    public static async Task WaitAsync(Func<bool> held, Action waiting, TimeSpan timeout, CancellationToken token)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (held())
        {
            token.ThrowIfCancellationRequested();
            if (clock.Elapsed >= timeout) throw new TimeoutException("Shortcut keys did not appear to be released. No further text was sent.");
            waiting();
            await Task.Delay(30, token);
        }
        token.ThrowIfCancellationRequested();
    }
}
