using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace IvySay;

// Selection is captured without touching the clipboard. A provider must expose one text range,
// a non-password state, and the same focused element at both capture and insertion time.
internal static class CommandSelection
{
    internal sealed record Snapshot(int[] RuntimeId, string Text, TextPatternRange Range);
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
        if (rectangles == null || rectangles.Length < 4) return null;
        double left = double.MaxValue, top = double.MaxValue, right = double.MinValue, bottom = double.MinValue;
        for (int i = 0; i + 3 < rectangles.Length; i += 4)
        {
            double x = rectangles[i], y = rectangles[i + 1], width = rectangles[i + 2], height = rectangles[i + 3];
            if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(width) || !double.IsFinite(height) || width <= 0 || height <= 0) continue;
            left = Math.Min(left, x); top = Math.Min(top, y); right = Math.Max(right, x + width); bottom = Math.Max(bottom, y + height);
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
        if (text.Length > 16000 || InsertionGuard.HasUnsafeCharacters(text) || Native.GetForegroundWindow() != window) return null;
        return new Snapshot(element.GetRuntimeId(), text, ranges[0].Clone());
    }
    internal static bool Verify(IntPtr window, uint process, Snapshot original)
    {
        var current = Capture(window, process);
        return current != null && current.RuntimeId.SequenceEqual(original.RuntimeId) && current.Text == original.Text &&
            current.Range.CompareEndpoints(TextPatternRangeEndpoint.Start, original.Range, TextPatternRangeEndpoint.Start) == 0 &&
            current.Range.CompareEndpoints(TextPatternRangeEndpoint.End, original.Range, TextPatternRangeEndpoint.End) == 0;
    }
}
