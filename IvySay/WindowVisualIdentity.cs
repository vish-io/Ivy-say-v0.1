using System.Windows.Automation;

namespace IvySay;

// Window accessibility metadata is read locally, not transmitted. A stable identity and
// matching image are evidence, not proof of the window's semantic identity.
internal static class WindowVisualIdentity
{
    internal static HybridTargetIdentity.Element Observe(WindowActionTarget window, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!window.CanInteract()) throw new InvalidOperationException("The original window changed.");
        var element = AutomationElement.FromHandle(window.Handle) ?? throw new InvalidOperationException("No accessible window.");
        var c = element.Current;
        var rect = c.BoundingRectangle;
        var bounds = new HybridTargetIdentity.Bounds(rect.X, rect.Y, rect.Width, rect.Height);
        var id = element.GetRuntimeId();
        if (c.ProcessId != window.ProcessId || c.ControlType != ControlType.Window || c.IsOffscreen || !bounds.Valid || id.Length == 0)
            throw new InvalidOperationException("The window identity is unavailable.");
        token.ThrowIfCancellationRequested();
        if (!window.CanInteract()) throw new InvalidOperationException("The original window changed.");
        return new HybridTargetIdentity.Element(c.ProcessId, id, "Window", bounds);
    }
}
