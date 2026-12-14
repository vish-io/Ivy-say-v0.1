using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace IvySay;

// Selection is captured without touching the clipboard. A provider must expose one text range,
// a non-password state, and the same focused element at both capture and insertion time.
internal static class CommandSelection
{
    internal sealed record Snapshot(int[] RuntimeId, string Text, TextPatternRange Range);
    internal static Snapshot? Capture(IntPtr window, uint process)
    {
        if (window == IntPtr.Zero || process == 0 || Native.GetForegroundWindow() != window) return null;
        var element = AutomationElement.FocusedElement;
        if (element == null || element.Current.ProcessId != process ||
            element.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty, true) is not bool password || password ||
            !element.TryGetCurrentPattern(TextPattern.Pattern, out var raw)) return null;
        var ranges = ((TextPattern)raw).GetSelection();
        if (ranges.Length != 1) return null;
        string text = ranges[0].GetText(16001);
        if (text.Length > 16000 || Native.GetForegroundWindow() != window) return null;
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
