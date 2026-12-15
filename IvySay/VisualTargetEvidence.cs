using System.Windows;
using System.Windows.Automation;

namespace IvySay;

// Local UI Automation is untrusted and may be absent or hang. Never send these properties to
// a provider or speak them as an instruction. An identity is evidence, not proof of intent.
internal static class VisualTargetEvidence
{
    private static HybridTargetIdentity.Element Read(AutomationElement element, WindowActionTarget target, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var c = element.Current;
        if (c.ProcessId != target.ProcessId || !c.IsEnabled || c.IsOffscreen || c.IsPassword)
            throw new InvalidOperationException("The accessible target is protected, unavailable, or outside the original app.");
        int[] id = element.GetRuntimeId();
        if (id.Length == 0) throw new InvalidOperationException("The accessible target has no stable identity.");
        token.ThrowIfCancellationRequested();
        var rect = c.BoundingRectangle;
        var bounds = new HybridTargetIdentity.Bounds(rect.X, rect.Y, rect.Width, rect.Height);
        if (!bounds.Valid) throw new InvalidOperationException("The accessible target has no reliable bounds.");
        return new(c.ProcessId, id, c.ControlType.ProgrammaticName, bounds);
    }
    private static AutomationElement At(int x, int y) => AutomationElement.FromPoint(new Point(x, y))
        ?? throw new InvalidOperationException("No accessible control at the proposed point.");
    internal static HybridTargetIdentity.Snapshot Observe(WindowActionTarget target, VisualClick action, System.Drawing.Rectangle bounds, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!target.CanInteract() || Native.GetForegroundWindow() != target.Handle) throw new InvalidOperationException("The original window changed.");
        HybridTargetIdentity.Element primary;
        HybridTargetIdentity.Element? destination = null;
        if (action.HasPoint)
        {
            var point = VisualActionPolicy.Point(action, bounds.Left, bounds.Top, bounds.Width, bounds.Height);
            primary = Read(At(point.X, point.Y), target, token);
            if (action.Kind == "drag_and_drop")
            {
                var end = VisualActionPolicy.Point(action with { X = action.EndX, Y = action.EndY }, bounds.Left, bounds.Top, bounds.Width, bounds.Height);
                destination = Read(At(end.X, end.Y), target, token);
            }
        }
        else
        {
            var focused = AutomationElement.FocusedElement ?? throw new InvalidOperationException("The focused accessible control is unavailable.");
            primary = Read(focused, target, token);
            if (action.Kind == "type" && focused.Current.ControlType != ControlType.Edit)
                throw new InvalidOperationException("The focused control is not a text field.");
        }
        token.ThrowIfCancellationRequested();
        if (!target.CanInteract() || Native.GetForegroundWindow() != target.Handle) throw new InvalidOperationException("The original window changed.");
        return new(primary, destination);
    }
}
