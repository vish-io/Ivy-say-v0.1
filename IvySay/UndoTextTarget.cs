using System.Globalization;
using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace IvySay;

// Prefer an exact UI Automation replacement over counting backspaces. A web editor is free to
// ignore a synthesized Backspace (some do), and then undo typed the raw words after the tidy
// sentence instead of replacing it. When the focused field exposes its text, locate the exact
// remembered insertion immediately before the caret, select it, and let the caller type the raw
// words over the selection. When the field does not expose text, the caller keeps the plain
// backspace path.
internal static class UndoTextTarget
{
    internal enum Result { Selected, Unsupported, Changed }

    public static Result TrySelect(IntPtr window, uint processId, string inserted)
    {
        try
        {
            if (window == IntPtr.Zero || processId == 0 || inserted.Length == 0) return Result.Unsupported;
            if (Native.GetForegroundWindow() != window) return Result.Unsupported;
            var element = AutomationElement.FocusedElement;
            if (element == null || element.Current.ProcessId != processId) return Result.Unsupported;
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
                // UIA selection does not always reach the page's DOM selection. Only take the
                // selection path when UIA can read the same range back; otherwise fall back to
                // the scan-coded Backspace path.
                var selected = pattern.GetSelection();
                if (selected.Length != 1) return Result.Unsupported;
                if (selected[0].CompareEndpoints(TextPatternRangeEndpoint.Start, range, TextPatternRangeEndpoint.Start) != 0 ||
                    selected[0].CompareEndpoints(TextPatternRangeEndpoint.End, range, TextPatternRangeEndpoint.End) != 0)
                {
                    // Do not leave a selection behind for the fallback: it would make the first
                    // Backspace delete the whole selection and the rest delete more text.
                    try { caret.Select(); } catch { }
                    return Result.Unsupported;
                }
                return Result.Selected;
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
}
