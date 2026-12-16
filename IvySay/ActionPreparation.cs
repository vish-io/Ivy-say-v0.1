using System.Diagnostics;
using System.Security.Cryptography;
using Forms = System.Windows.Forms;

namespace IvySay;

// Read-only warm observation. It never leaves the device and never authorizes input.
// A stuck accessibility provider holds the single preparation lane until it returns.
internal static class ActionPreparation
{
    internal sealed record Snapshot(System.Drawing.Rectangle Desktop, IntPtr Window, byte[] ImageHash, HybridTargetIdentity.Element? WindowIdentity);
    private static readonly SemaphoreSlim lane = new(1, 1);
    internal static Task<Snapshot?> Start(WindowActionTarget? target, Func<bool> captureAllowed, ActionLatencyMetrics metrics, CancellationToken token)
    {
        if (!lane.Wait(0)) return Task.FromResult<Snapshot?>(null);
        return Task.Run(() => {
            var watch = Stopwatch.StartNew();
            try
            {
                token.ThrowIfCancellationRequested();
                if (!captureAllowed()) return null;
                var desktop = Forms.SystemInformation.VirtualScreen;
                byte[] image = ActionScreen.CaptureDesktop();
                token.ThrowIfCancellationRequested();
                HybridTargetIdentity.Element? identity = null;
                if (target != null && target.CanInteract())
                {
                    try { identity = WindowVisualIdentity.Observe(target, token); }
                    catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                    catch { /* The normal execution path will make its own fresh checks. */ }
                }
                if (!captureAllowed() || Forms.SystemInformation.VirtualScreen != desktop) return null;
                return new Snapshot(desktop, target?.Handle ?? IntPtr.Zero, SHA256.HashData(image), identity);
            }
            catch { return null; }
            finally { metrics.Add("Local preparation", watch.Elapsed.TotalMilliseconds); lane.Release(); }
        }, CancellationToken.None);
    }
    internal static bool MateriallyDifferent(Snapshot before, Snapshot after) => before.Desktop != after.Desktop || before.Window != after.Window ||
        (before.WindowIdentity != null && after.WindowIdentity != null && !HybridTargetIdentity.Matches(before.WindowIdentity, after.WindowIdentity));
}
