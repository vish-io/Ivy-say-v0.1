using System.Globalization;
using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace IvySay;

// UI Automation helpers for quick undo. A web editor is free to ignore a synthesized Backspace
// (some do), and then undo typed the raw words after the tidy sentence instead of replacing it.
// These helpers read the text before the caret, select exactly the remembered insertion, and
// collapse any selection left behind, so the caller can prove a removal before reporting success.
internal static class UndoTextTarget
{
    internal enum Result { Selected, Unsupported, Changed }

    public static Result TrySelect(IntPtr window, uint processId, string inserted)
    {
        try
        {
            if (window == IntPtr.Zero || processId == 0 || inserted.Length == 0) return Result.Unsupported;
            var element = Focused(window, processId);
            if (element == null) return Result.Unsupported;
            if (element.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty, true) is not bool password || password)
                return Result.Unsupported;
            if (!element.TryGetCurrentPattern(TextPattern.Pattern, out object patternObject)) return Result.Unsupported;
            var pattern = (TextPattern)patternObject;
            var selection = pattern.GetSelection();
            if (selection.Length != 1) return Result.Unsupported;
            var caret = selection[0];
            if (caret.CompareEndpoints(TextPatternRangeEndpoint.Start, caret, TextPatternRangeEndpoint.End) != 0)
                return Result.Unsupported;

            int units = new StringInfo(inserted).LengthInTextElements;
            bool sawText = false;
            // Browsers sometimes trim the trailing separator Ivy inserted. Try the exact length
            // first, then one character less so the same words are still replaceable.
            for (int trim = 0; trim <= (inserted.EndsWith(' ') ? 1 : 0); trim++)
            {
                var range = caret.Clone();
                range.MoveEndpointByUnit(TextPatternRangeEndpoint.Start, TextUnit.Character, -(units - trim));
                string text = range.GetText(inserted.Length + 8);
                if (text.Length > 0) sawText = true;
                if (text != inserted && text != inserted.TrimEnd()) continue;
                range.Select();
                // Selecting can cross into the browser's UI thread and land a moment later.
                // Poll briefly instead of deciding from the first read; a false negative here
                // sent the caller down the keyboard path that the browser was ignoring.
                for (int attempt = 0; attempt < 5; attempt++)
                {
                    if (attempt > 0) Thread.Sleep(30);
                    var selected = pattern.GetSelection();
                    if (selected.Length == 1 &&
                        selected[0].CompareEndpoints(TextPatternRangeEndpoint.Start, range, TextPatternRangeEndpoint.Start) == 0 &&
                        selected[0].CompareEndpoints(TextPatternRangeEndpoint.End, range, TextPatternRangeEndpoint.End) == 0)
                        return Result.Selected;
                }
                // Do not leave a selection behind for the fallback: it would make the first
                // Backspace delete the whole selection and the rest delete more text.
                try { caret.Select(); } catch { }
                return Result.Unsupported;
            }
            // An empty read usually means this provider does not expose text at the caret, not
            // that the user deleted the insertion. Let the scan-coded Backspace path decide.
            return sawText ? Result.Changed : Result.Unsupported;
        }
        catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or NotSupportedException
            or ArgumentException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            return Result.Unsupported;
        }
    }

    // The text immediately before the caret, used to prove that a deletion really landed and
    // that nothing beyond the remembered insertion was touched. Null means this field cannot be
    // read safely, so undo must not retype anything blindly.
    public static string? ReadBefore(IntPtr window, uint processId, int units)
    {
        try
        {
            if (window == IntPtr.Zero || processId == 0 || units <= 0) return null;
            var element = Focused(window, processId);
            if (element == null) return null;
            if (element.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty, true) is not bool password || password)
                return null;
            if (!element.TryGetCurrentPattern(TextPattern.Pattern, out object patternObject)) return null;
            var pattern = (TextPattern)patternObject;
            var selection = pattern.GetSelection();
            if (selection.Length != 1) return null;
            var caret = selection[0];
            if (caret.CompareEndpoints(TextPatternRangeEndpoint.Start, caret, TextPatternRangeEndpoint.End) != 0) return null;
            var range = caret.Clone();
            range.MoveEndpointByUnit(TextPatternRangeEndpoint.Start, TextUnit.Character, -Math.Min(units, 4096));
            return range.GetText(Math.Min(units, 4096) + 1);
        }
        catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or NotSupportedException
            or ArgumentException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // Used only after a failed deletion: put the caret after any selection left behind so repair
    // text is appended at the end of the original insertion, not typed over a live selection.
    public static void CollapseSelection(IntPtr window, uint processId)
    {
        try
        {
            if (window == IntPtr.Zero || processId == 0) return;
            var element = Focused(window, processId);
            if (element == null) return;
            if (!element.TryGetCurrentPattern(TextPattern.Pattern, out object patternObject)) return;
            var pattern = (TextPattern)patternObject;
            var selection = pattern.GetSelection();
            if (selection.Length != 1) return;
            var caret = selection[0];
            if (caret.CompareEndpoints(TextPatternRangeEndpoint.Start, caret, TextPatternRangeEndpoint.End) == 0) return;
            var end = caret.Clone();
            end.MoveEndpointByRange(TextPatternRangeEndpoint.Start, caret, TextPatternRangeEndpoint.End);
            end.Select();
        }
        catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or NotSupportedException
            or ArgumentException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException) { }
    }

    // Chromium's accessibility element can live in a renderer process while the top-level window
    // belongs to the browser process. Comparing only ProcessId made every UI Automation route
    // look unsupported in exactly the browser fields this undo is for. Accept the focused element
    // when it is either the recorded process or a descendant of the recorded top-level window.
    private static AutomationElement? Focused(IntPtr window, uint processId)
    {
        if (Native.GetForegroundWindow() != window) return null;
        Native.EnableAccessibility(window);
        // Chromium builds the renderer accessibility tree just after the probe; the first query
        // can otherwise still return only the browser frame.
        Thread.Sleep(30);
        var element = AutomationElement.FocusedElement;
        if (element == null) return null;
        if (element.Current.ProcessId == processId) return element;
        try
        {
            var root = AutomationElement.FromHandle(window);
            int[]? rootId = root?.GetRuntimeId();
            var walker = TreeWalker.RawViewWalker;
            for (var current = element; current != null; current = walker.GetParent(current))
            {
                if (current.Current.NativeWindowHandle != 0 && new IntPtr(current.Current.NativeWindowHandle) == window) return element;
                if (rootId != null && current.GetRuntimeId().SequenceEqual(rootId)) return element;
            }
        }
        catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or NotSupportedException
            or ArgumentException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException) { }
        return null;
    }
}
