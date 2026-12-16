using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Automation;
using Forms = System.Windows.Forms;

namespace IvySay;

// Read-only observation, kept in memory until the request is finished. A stuck UIA
// provider occupies the single lane; it is never allowed to queue more observations.
internal static class ActionPreparation
{
    internal sealed record Snapshot(System.Drawing.Rectangle Desktop, IntPtr Window, byte[] Image, byte[] ImageHash, HybridTargetIdentity.Element? WindowIdentity, string? Controls);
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
                string? controls = null;
                if (target != null && target.CanInteract())
                {
                    try { identity = WindowVisualIdentity.Observe(target, token); controls = VisibleControls(target, token); }
                    catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                    catch { /* The normal execution path still makes fresh checks. */ }
                }
                token.ThrowIfCancellationRequested();
                if (!captureAllowed() || Forms.SystemInformation.VirtualScreen != desktop) return null;
                return new Snapshot(desktop, target?.Handle ?? IntPtr.Zero, image, SHA256.HashData(image), identity, controls);
            }
            catch { return null; }
            finally { metrics.Add("Local preparation", watch.Elapsed.TotalMilliseconds); lane.Release(); }
        }, CancellationToken.None);
    }

    // Bounded metadata only: no values, password controls, hidden controls, or automation
    // IDs. Names are untrusted and may include sensitive content. The caller must check
    // the separate control-name sharing permission before sending this to a provider.
    private static string? VisibleControls(WindowActionTarget target, CancellationToken token)
    {
        var root = AutomationElement.FromHandle(target.Handle);
        if (root == null) return null;
        var list = new List<object>();
        var queue = new Queue<AutomationElement>();
        queue.Enqueue(root);
        int visited = 0;
        while (queue.Count > 0 && visited < 120 && list.Count < 60)
        {
            token.ThrowIfCancellationRequested();
            var node = queue.Dequeue(); visited++;
            try
            {
                var info = node.Current;
                if (info.ProcessId != target.ProcessId || info.IsPassword || info.IsOffscreen) continue;
                var rect = info.BoundingRectangle;
                var name = info.Name ?? "";
                var type = info.ControlType?.ProgrammaticName ?? "";
                if (name.Length > 100) name = name[..100];
                if (name.Any(char.IsControl)) name = "";
                if (type.Length > 60) type = "";
                if (!rect.IsEmpty && double.IsFinite(rect.X) && double.IsFinite(rect.Y) && double.IsFinite(rect.Width) && double.IsFinite(rect.Height) && rect.Width > 0 && rect.Height > 0)
                    list.Add(new { name, type, x = Math.Round(rect.X), y = Math.Round(rect.Y), width = Math.Round(rect.Width), height = Math.Round(rect.Height), enabled = info.IsEnabled });
                var walker = TreeWalker.ControlViewWalker;
                var child = walker.GetFirstChild(node);
                while (child != null && queue.Count < 120)
                {
                    token.ThrowIfCancellationRequested();
                    queue.Enqueue(child);
                    child = walker.GetNextSibling(child);
                }
            }
            catch (ElementNotAvailableException) { }
        }
        return JsonSerializer.Serialize(list);
    }
    internal static bool MateriallyDifferent(Snapshot before, Snapshot after) => before.Desktop != after.Desktop || before.Window != after.Window ||
        (before.WindowIdentity != null && after.WindowIdentity != null && !HybridTargetIdentity.Matches(before.WindowIdentity, after.WindowIdentity));
}
