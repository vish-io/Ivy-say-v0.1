using System.Windows;
using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace IvySay;

// Local UI Automation is untrusted and may be absent or hang. Never send these properties to
// a provider or speak them as an instruction. An identity is evidence, not proof of intent.
internal static class VisualTargetEvidence
{
    [StructLayout(LayoutKind.Sequential)] private struct POINT { internal int X, Y; internal POINT(int x, int y) { X = x; Y = y; } }
    [StructLayout(LayoutKind.Sequential)] private struct RECT { internal int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(POINT point);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window, uint flags);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out RECT rect);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    // A native window hit is weaker evidence than UIA: a custom surface can contain
    // many controls. The screenshot and user preview remain essential. Never use this
    // fallback for typing or keyboard focus, or when UIA identifies a protected target.
    private static HybridTargetIdentity.Element NativeHit(int x, int y, WindowActionTarget target, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        IntPtr hit = VisualSurface.Hit(x, y, target);
        if (hit == IntPtr.Zero || GetWindowThreadProcessId(hit, out uint pid) == 0 || pid == 0 || !GetWindowRect(hit, out var rect))
            throw new InvalidOperationException("The proposed point is not on the original window.");
        var bounds = new HybridTargetIdentity.Bounds(rect.Left, rect.Top, (double)rect.Right - rect.Left, (double)rect.Bottom - rect.Top);
        if (!bounds.Valid || x < rect.Left || x >= rect.Right || y < rect.Top || y >= rect.Bottom) throw new InvalidOperationException("The native hit target is unavailable.");
        long value = hit.ToInt64();
        string kind = GetAncestor(hit, 2) == target.Handle ? "NativeWindowHit" : "NativeShellHit";
        return new((int)pid, new[] { unchecked((int)value), unchecked((int)(value >> 32)) }, kind, bounds);
    }
    private sealed class MissingIdentityException : Exception { }
    private static HybridTargetIdentity.Element Read(AutomationElement element, WindowActionTarget target, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var c = element.Current;
        if (c.ProcessId != target.ProcessId || !c.IsEnabled || c.IsOffscreen || c.IsPassword)
            throw new InvalidOperationException("The accessible target is protected, unavailable, or outside the original app.");
        int[] id = element.GetRuntimeId();
        if (id.Length == 0) throw new MissingIdentityException();
        token.ThrowIfCancellationRequested();
        var rect = c.BoundingRectangle;
        var bounds = new HybridTargetIdentity.Bounds(rect.X, rect.Y, rect.Width, rect.Height);
        if (!bounds.Valid) throw new MissingIdentityException();
        return new(c.ProcessId, id, c.ControlType.ProgrammaticName, bounds);
    }
    private static HybridTargetIdentity.Element At(int x, int y, WindowActionTarget target, CancellationToken token)
    {
        IntPtr hit = VisualSurface.Hit(x, y, target);
        if (hit == IntPtr.Zero) throw new InvalidOperationException("The proposed point is outside the original app and Windows shell.");
        // Explorer's shell surfaces are separate from the original app; bind a native
        // hit plus screenshot rather than treating another process as this app's UIA.
        if (GetAncestor(hit, 2) != target.Handle) return NativeHit(x, y, target, token);
        AutomationElement? element;
        try { element = AutomationElement.FromPoint(new Point(x, y)); }
        catch (ElementNotAvailableException) { return NativeHit(x, y, target, token); }
        catch (COMException) { return NativeHit(x, y, target, token); }
        if (element == null) return NativeHit(x, y, target, token);
        try { return Read(element, target, token); }
        catch (ElementNotAvailableException) { return NativeHit(x, y, target, token); }
        catch (COMException) { return NativeHit(x, y, target, token); }
        catch (MissingIdentityException) { return NativeHit(x, y, target, token); }
    }
    internal static HybridTargetIdentity.Snapshot Observe(WindowActionTarget target, VisualClick action, System.Drawing.Rectangle bounds, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!target.CanInteract() || Native.GetForegroundWindow() != target.Handle) throw new InvalidOperationException("The original window changed.");
        HybridTargetIdentity.Element primary;
        HybridTargetIdentity.Element? destination = null;
        if (action.HasPoint)
        {
            var point = VisualActionPolicy.Point(action, bounds.Left, bounds.Top, bounds.Width, bounds.Height);
            primary = At(point.X, point.Y, target, token);
            if (action.Kind == "drag_and_drop")
            {
                var end = VisualActionPolicy.Point(action with { X = action.EndX, Y = action.EndY }, bounds.Left, bounds.Top, bounds.Width, bounds.Height);
                destination = At(end.X, end.Y, target, token);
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
