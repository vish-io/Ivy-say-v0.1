using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace IvySay;

// Selection is captured without touching the clipboard. A provider must expose one text range,
// a non-password state, and the same focused element at both capture and insertion time.
internal static class CommandSelection
{
    internal sealed record Snapshot(int[] RuntimeId, string Text, TextPatternRange Range, AutomationElement Element);
    internal sealed record SelectionPreview(string Text, double Left, double Top, double Right, double Bottom);
    // A read-only look used by the selection bubble. It reads only the focused field's selected
    // text and its screen bounds, does not clone or retain the UIA range, and refuses passwords,
    // terminals and selections too large to be a useful command.
    internal static SelectionPreview? Peek(IntPtr window, uint process)
    {
        if (window == IntPtr.Zero || process == 0 || Native.GetForegroundWindow() != window) return null;
        var element = AutomationElement.FocusedElement;
        if (element == null || element.Current.ProcessId != process || !element.Current.IsEnabled ||
            element.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty, true) is not bool password || password ||
            IsReadOnly(element) || !element.TryGetCurrentPattern(TextPattern.Pattern, out var raw)) return null;
        var ranges = ((TextPattern)raw).GetSelection();
        if (ranges.Length != 1) return null;
        string text = ranges[0].GetText(2001);
        if (text.Length > 2000 || string.IsNullOrWhiteSpace(text) || InsertionGuard.HasUnsafeCharacters(text) ||
            ranges[0].CompareEndpoints(TextPatternRangeEndpoint.Start, ranges[0], TextPatternRangeEndpoint.End) == 0) return null;
        var rectangles = ranges[0].GetBoundingRectangles();
        if (rectangles == null || rectangles.Length == 0) return null;
        double left = double.MaxValue, top = double.MaxValue, right = double.MinValue, bottom = double.MinValue;
        foreach (System.Windows.Rect rect in rectangles)
        {
            if (!double.IsFinite(rect.Left) || !double.IsFinite(rect.Top) || !double.IsFinite(rect.Width) ||
                !double.IsFinite(rect.Height) || rect.Width <= 0 || rect.Height <= 0) continue;
            left = Math.Min(left, rect.Left); top = Math.Min(top, rect.Top);
            right = Math.Max(right, rect.Right); bottom = Math.Max(bottom, rect.Bottom);
        }
        return left == double.MaxValue ? null : new SelectionPreview(text, left, top, right, bottom);
    }
    // Some providers expose editability through ValuePattern. When they do, a read-only field is
    // not a place Ask Ivy can write, so it should neither collect a selection nor show the bubble.
    private static bool IsReadOnly(AutomationElement element)
    {
        try
        {
            return element.TryGetCurrentPattern(ValuePattern.Pattern, out object raw)
                && ((ValuePattern)raw).Current.IsReadOnly;
        }
        catch { return false; }
    }

    internal static Snapshot? Capture(IntPtr window, uint process)
    {
        if (window == IntPtr.Zero || process == 0 || Native.GetForegroundWindow() != window) return null;
        var element = AutomationElement.FocusedElement;
        if (element == null || element.Current.ProcessId != process || !element.Current.IsEnabled ||
            element.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty, true) is not bool password || password ||
            IsReadOnly(element) || !element.TryGetCurrentPattern(TextPattern.Pattern, out var raw)) return null;
        var ranges = ((TextPattern)raw).GetSelection();
        if (ranges.Length != 1) return null;
        string text = ranges[0].GetText(16001);
        if (text.Length > 16000 || string.IsNullOrWhiteSpace(text) || InsertionGuard.HasUnsafeCharacters(text) ||
            ranges[0].CompareEndpoints(TextPatternRangeEndpoint.Start, ranges[0], TextPatternRangeEndpoint.End) == 0 ||
            Native.GetForegroundWindow() != window) return null;
        return new Snapshot(element.GetRuntimeId(), text, ranges[0].Clone(), element);
    }
    // Browser and Electron fields do not always expose the editable element as the Win32 focused
    // child. Asking the captured UIA element to take focus is the supported way to restore it
    // without dropping any of the element, text or range checks in Verify.
    internal static void Focus(IntPtr window, uint process, Snapshot snapshot)
    {
        try
        {
            // UIA can block. Recheck inside the worker, not only before it was queued: never
            // redirect focus after the user has switched to a different window or process.
            if (window == IntPtr.Zero || process == 0 || Native.GetForegroundWindow() != window ||
                Native.CaptureForeground().ProcessId != process || snapshot.Element.Current.ProcessId != process ||
                !snapshot.Element.Current.IsEnabled ||
                snapshot.Element.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty, true) is not bool password || password ||
                IsReadOnly(snapshot.Element)) return;
            // Do not pull focus away from a different editable field the user may have chosen
            // in the same window. A browser's non-editable host is not evidence of a new editor.
            var focused = AutomationElement.FocusedElement;
            if (focused != null && focused.Current.ProcessId == process && focused.Current.IsEnabled &&
                !focused.GetRuntimeId().SequenceEqual(snapshot.RuntimeId))
            {
                bool knownWritable = focused.TryGetCurrentPattern(ValuePattern.Pattern, out object value) &&
                    !((ValuePattern)value).Current.IsReadOnly;
                bool editControl = focused.Current.ControlType == ControlType.Edit &&
                    focused.TryGetCurrentPattern(TextPattern.Pattern, out _) && !IsReadOnly(focused);
                if (knownWritable || editControl) return;
            }
            if (Native.GetForegroundWindow() != window || Native.CaptureForeground().ProcessId != process) return;
            snapshot.Element.SetFocus();
        }
        catch { /* Verification still decides whether to insert. */ }
    }
    internal static bool Verify(IntPtr window, uint process, Snapshot original)
    {
        var current = Capture(window, process);
        return current != null && current.RuntimeId.SequenceEqual(original.RuntimeId) && current.Text == original.Text &&
            current.Range.CompareEndpoints(TextPatternRangeEndpoint.Start, original.Range, TextPatternRangeEndpoint.Start) == 0 &&
            current.Range.CompareEndpoints(TextPatternRangeEndpoint.End, original.Range, TextPatternRangeEndpoint.End) == 0;
    }
}
