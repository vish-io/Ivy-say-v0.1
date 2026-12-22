using System.Globalization;
using System.Text;
using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace IvySay;

// UI Automation is best effort: providers can refuse or change asynchronously. We only retain
// a range after confirming the exact text and caret; unsupported fields fall back to copying.
// Never persist field contents, log them, or read password fields.
internal static class UndoSelection
{
    internal sealed record Snapshot(IntPtr Window, IntPtr Control, uint ProcessId, int[] RuntimeId, TextPatternRange Range, string Inserted);

    private static (AutomationElement Element, TextPattern Pattern)? Focused(IntPtr window, IntPtr control, uint pid)
    {
        if (window == IntPtr.Zero || control == IntPtr.Zero || pid == 0 || Native.GetForegroundWindow() != window ||
            Native.FocusedControl(window) != control || Native.CaptureForeground().ProcessId != pid) return null;
        var element = AutomationElement.FocusedElement;
        if (element == null || element.Current.ProcessId != pid || !element.Current.IsEnabled ||
            element.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty, true) is not bool password || password ||
            !element.TryGetCurrentPattern(TextPattern.Pattern, out object raw)) return null;
        return (element, (TextPattern)raw);
    }

    internal static Snapshot? Capture(IntPtr window, IntPtr control, uint pid, string inserted)
    {
        if (string.IsNullOrEmpty(inserted)) return null;
        var focus = Focused(window, control, pid);
        if (focus == null) return null;
        var (element, pattern) = focus.Value;
        int[] id = element.GetRuntimeId();
        var selected = pattern.GetSelection();
        if (selected.Length != 1 || selected[0].CompareEndpoints(TextPatternRangeEndpoint.Start, selected[0], TextPatternRangeEndpoint.End) != 0) return null;
        // Providers disagree about the unit used for surrogate pairs and combining marks.
        // Try bounded candidates and accept only an exact match; never guess a deletion count.
        var lengths = new[] { new StringInfo(inserted).LengthInTextElements, inserted.EnumerateRunes().Count(), inserted.Length }.Distinct();
        foreach (int length in lengths)
        {
            var range = selected[0].Clone();
            range.MoveEndpointByUnit(TextPatternRangeEndpoint.Start, TextUnit.Character, -length);
            if (!string.Equals(range.GetText(inserted.Length + 1), inserted, StringComparison.Ordinal)) continue;
            var current = Focused(window, control, pid);
            if (current == null || !current.Value.Element.GetRuntimeId().SequenceEqual(id)) return null;
            var caret = current.Value.Pattern.GetSelection();
            if (caret.Length != 1 || caret[0].CompareEndpoints(TextPatternRangeEndpoint.Start, caret[0], TextPatternRangeEndpoint.End) != 0 ||
                range.CompareEndpoints(TextPatternRangeEndpoint.End, caret[0], TextPatternRangeEndpoint.End) != 0) return null;
            return new Snapshot(window, control, pid, id, range.Clone(), inserted);
        }
        return null;
    }

    // This changes selection only after the remembered range, text, caret and field still match.
    // Call on a worker. Never automatically retry after selection/replacement has started.
    internal static bool SelectVerified(Snapshot snapshot, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var focus = Focused(snapshot.Window, snapshot.Control, snapshot.ProcessId);
        if (focus == null || !focus.Value.Element.GetRuntimeId().SequenceEqual(snapshot.RuntimeId)) return false;
        var caret = focus.Value.Pattern.GetSelection();
        if (caret.Length != 1 || caret[0].CompareEndpoints(TextPatternRangeEndpoint.Start, caret[0], TextPatternRangeEndpoint.End) != 0 ||
            snapshot.Range.CompareEndpoints(TextPatternRangeEndpoint.End, caret[0], TextPatternRangeEndpoint.End) != 0 ||
            !string.Equals(snapshot.Range.GetText(snapshot.Inserted.Length + 1), snapshot.Inserted, StringComparison.Ordinal)) return false;
        token.ThrowIfCancellationRequested();
        snapshot.Range.Select();
        return SelectedMatches(snapshot);
    }

    internal static bool SelectedMatches(Snapshot snapshot)
    {
        var focus = Focused(snapshot.Window, snapshot.Control, snapshot.ProcessId);
        if (focus == null || !focus.Value.Element.GetRuntimeId().SequenceEqual(snapshot.RuntimeId)) return false;
        var selected = focus.Value.Pattern.GetSelection();
        return selected.Length == 1 &&
            selected[0].CompareEndpoints(TextPatternRangeEndpoint.Start, snapshot.Range, TextPatternRangeEndpoint.Start) == 0 &&
            selected[0].CompareEndpoints(TextPatternRangeEndpoint.End, snapshot.Range, TextPatternRangeEndpoint.End) == 0 &&
            string.Equals(selected[0].GetText(snapshot.Inserted.Length + 1), snapshot.Inserted, StringComparison.Ordinal);
    }
}
