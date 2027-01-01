using System.Globalization;
using System.Linq;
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

    public static Result TrySelect(IntPtr window, uint processId, string inserted, UndoFocusSnapshot? focus = null)
    {
        try
        {
            if (window == IntPtr.Zero || processId == 0 || inserted.Length == 0) return Result.Unsupported;
            var element = Resolve(window, processId, focus);
            if (element == null) return Result.Unsupported;
            EnsureFocus(element);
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
    public static string? ReadBefore(IntPtr window, uint processId, int units, UndoFocusSnapshot? focus = null)
    {
        try
        {
            if (window == IntPtr.Zero || processId == 0 || units <= 0) return null;
            var element = Resolve(window, processId, focus);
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
            int readWindow = Math.Min(units, UndoTextEdit.MaxReadCharacters);
            range.MoveEndpointByUnit(TextPatternRangeEndpoint.Start, TextUnit.Character, -readWindow);
            return range.GetText(readWindow + 1);
        }
        catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or NotSupportedException
            or ArgumentException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // Used only after a failed deletion: put the caret after any selection left behind so repair
    // text is appended at the end of the original insertion, not typed over a live selection.
    public static void CollapseSelection(IntPtr window, uint processId, UndoFocusSnapshot? focus = null)
    {
        try
        {
            if (window == IntPtr.Zero || processId == 0) return;
            var element = Resolve(window, processId, focus);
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

    // Some browser fields accept Unicode typing and ValuePattern writes but ignore every
    // synthesized editing key. Setting the field's value to exactly the same value with the
    // remembered insertion removed (or replaced) is a different route from Backspace and does
    // not use a keyboard. The write is accepted only when TextPattern (when available) shows the
    // new value; otherwise the ValuePattern read-back is the only evidence we have.
    public static bool TryRemoveValue(IntPtr window, uint processId, string inserted, UndoFocusSnapshot? focus = null) =>
        TryReplaceValue(window, processId, inserted, "", focus);

    public static bool TryReplaceValue(IntPtr window, uint processId, string inserted, string replacementText, UndoFocusSnapshot? focus = null)
    {
        try
        {
            if (window == IntPtr.Zero || processId == 0 || inserted.Length == 0) return false;
            var element = Resolve(window, processId, focus);
            if (element == null) return false;
            EnsureFocus(element);
            if (element.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty, true) is not bool password || password)
                return false;
            var valueElement = ValueHost(element) ?? DescendantValueHost(element, inserted);
            if (valueElement == null) return false;
            if (!valueElement.TryGetCurrentPattern(ValuePattern.Pattern, out object valueObject)) return false;
            var valuePattern = (ValuePattern)valueObject;
            if (valuePattern.Current.IsReadOnly) return false;
            string value = valuePattern.Current.Value;
            if (string.IsNullOrEmpty(value)) return false;

            string? candidate = null;
            int at = -1;
            string? prefixText = CaretPrefix(element) ?? CaretPrefix(valueElement);
            // Prefer the actual caret: finding the last matching suffix of the whole value can
            // remove the wrong copy when the same words happen to end the field.
            if (prefixText is { } prefix)
            {
                if (prefix.EndsWith(inserted, StringComparison.Ordinal)) candidate = inserted;
                else
                {
                    string trimmed = inserted.TrimEnd();
                    if (trimmed.Length != inserted.Length && prefix.EndsWith(trimmed, StringComparison.Ordinal)) candidate = trimmed;
                }
                if (candidate != null)
                {
                    at = prefix.Length - candidate.Length;
                    if (at < 0 || at + candidate.Length > value.Length ||
                        !string.Equals(value.Substring(at, candidate.Length), candidate, StringComparison.Ordinal))
                        at = -1;
                }
            }
            if (candidate == null && value.EndsWith(inserted, StringComparison.Ordinal))
            {
                candidate = inserted;
                at = value.Length - candidate.Length;
            }
            if (candidate == null)
            {
                string trimmed = inserted.TrimEnd();
                if (trimmed.Length != inserted.Length && value.EndsWith(trimmed, StringComparison.Ordinal))
                {
                    candidate = trimmed;
                    at = value.Length - candidate.Length;
                }
            }
            if (candidate == null || at < 0) return false;

            string replacement = value.Remove(at, candidate.Length);
            if (replacementText.Length > 0) replacement = replacement.Insert(at, replacementText);
            valuePattern.SetValue(replacement);
            for (int attempt = 0; attempt < 15; attempt++)
            {
                if (attempt > 0) Thread.Sleep(100);
                string? document = DocumentText(element);
                if (document != null && (document == replacement || document.TrimEnd() == replacement.TrimEnd())) return true;
                string? valueDocument = DocumentText(valueElement);
                if (valueDocument != null && (valueDocument == replacement || valueDocument.TrimEnd() == replacement.TrimEnd())) return true;
                if (document == null && valueDocument == null && valuePattern.Current.Value == replacement)
                {
                    // No TextPattern is available, so this is the provider's own report. It is
                    // the best evidence this field offers; a failed write is rolled back.
                    return true;
                }
            }

            try { valuePattern.SetValue(value); } catch { }
            return false;
        }
        catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or NotSupportedException
            or ArgumentException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // Write the exact whole-field state undo has already computed. This is the repair of last
    // resort after a partial Backspace batch: unlike another deletion it cannot run past the
    // insertion, and unlike a caret write it does not depend on where the caret landed.
    public static bool TrySetValue(IntPtr window, uint processId, string target, UndoFocusSnapshot? focus = null)
    {
        try
        {
            if (window == IntPtr.Zero || processId == 0) return false;
            var element = Resolve(window, processId, focus);
            if (element == null) return false;
            EnsureFocus(element);
            if (element.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty, true) is not bool password || password)
                return false;
            var valueElement = ValueHost(element);
            if (valueElement == null || !valueElement.TryGetCurrentPattern(ValuePattern.Pattern, out object valueObject)) return false;
            var valuePattern = (ValuePattern)valueObject;
            if (valuePattern.Current.IsReadOnly) return false;
            string original = valuePattern.Current.Value;
            if (string.Equals(original, target, StringComparison.Ordinal)) return true;
            valuePattern.SetValue(target);
            for (int attempt = 0; attempt < 15; attempt++)
            {
                if (attempt > 0) Thread.Sleep(100);
                string? document = DocumentText(element);
                if (document != null && document == target) return true;
                string? valueDocument = DocumentText(valueElement);
                if (valueDocument != null && valueDocument == target) return true;
                if (document == null && valueDocument == null && valuePattern.Current.Value == target) return true;
            }
            try { valuePattern.SetValue(original); } catch { }
            return false;
        }
        catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or NotSupportedException
            or ArgumentException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static AutomationElement? DescendantValueHost(AutomationElement element, string inserted)
    {
        try
        {
            var hosts = element.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.IsValuePatternAvailableProperty, true));
            foreach (AutomationElement host in hosts)
            {
                try
                {
                    var pattern = (ValuePattern)host.GetCurrentPattern(ValuePattern.Pattern);
                    string value = pattern.Current.Value;
                    string trimmed = inserted.TrimEnd();
                    if (value.EndsWith(inserted, StringComparison.Ordinal) ||
                        (trimmed.Length > 0 && value.EndsWith(trimmed, StringComparison.Ordinal))) return host;
                }
                catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or NotSupportedException
                    or ArgumentException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException) { }
            }
        }
        catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or NotSupportedException
            or ArgumentException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException) { }
        return null;
    }

    private static string? CaretPrefix(AutomationElement element)
    {
        try
        {
            if (!element.TryGetCurrentPattern(TextPattern.Pattern, out object patternObject)) return null;
            var pattern = (TextPattern)patternObject;
            var selection = pattern.GetSelection();
            if (selection.Length != 1) return null;
            var caret = selection[0];
            if (caret.CompareEndpoints(TextPatternRangeEndpoint.Start, caret, TextPatternRangeEndpoint.End) != 0) return null;
            var prefix = pattern.DocumentRange.Clone();
            prefix.MoveEndpointByRange(TextPatternRangeEndpoint.End, caret, TextPatternRangeEndpoint.Start);
            string text = prefix.GetText(-1);
            return text.Length <= 100_000 ? text : null;
        }
        catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or NotSupportedException
            or ArgumentException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string? DocumentText(AutomationElement element)
    {
        try
        {
            if (!element.TryGetCurrentPattern(TextPattern.Pattern, out object patternObject)) return null;
            string text = ((TextPattern)patternObject).DocumentRange.GetText(-1);
            return text.Length <= 100_000 ? text : null;
        }
        catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or NotSupportedException
            or ArgumentException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // A cheap check before trying a whole-value removal. The write is the fastest route for a
    // paragraph, but only worth attempting when the resolved field actually exposes a writable
    // value; otherwise the held-key runs handle it.
    public static bool CanWriteValue(IntPtr window, uint processId, UndoFocusSnapshot? focus = null)
    {
        try
        {
            if (window == IntPtr.Zero || processId == 0) return false;
            var element = Resolve(window, processId, focus);
            if (element == null) return false;
            var host = ValueHost(element);
            if (host == null || !host.TryGetCurrentPattern(ValuePattern.Pattern, out object valueObject)) return false;
            var pattern = (ValuePattern)valueObject;
            return !pattern.Current.IsReadOnly && !string.IsNullOrEmpty(pattern.Current.Value);
        }
        catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or NotSupportedException
            or ArgumentException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // The field's whole text, independent of where the caret is. A deletion can land while the
    // caret range becomes unreadable; this is the evidence that keeps a successful removal from
    // being reported as "Nothing undone".
    public static string? ReadDocument(IntPtr window, uint processId, string inserted, UndoFocusSnapshot? focus = null)
    {
        try
        {
            if (window == IntPtr.Zero || processId == 0) return null;
            var element = Resolve(window, processId, focus);
            if (element == null) return null;
            var host = ValueHost(element);
            if (host != null)
            {
                if (host.TryGetCurrentPattern(ValuePattern.Pattern, out object hostValue) &&
                    ((ValuePattern)hostValue).Current.Value is { Length: > 0 } hostText) return hostText;
                if (DocumentText(host) is { } hostDocument) return hostDocument;
            }
            if (element.TryGetCurrentPattern(ValuePattern.Pattern, out object elementValue) &&
                ((ValuePattern)elementValue).Current.Value is { Length: > 0 } elementText) return elementText;
            if (DocumentText(element) is { } text) return text;
            return null;
        }
        catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or NotSupportedException
            or ArgumentException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // Record the exact field at insertion time. Undo can then find it again even when the
    // browser's focus has moved to its frame or to the pill.
    public static UndoFocusSnapshot? CaptureFocus(IntPtr window, uint processId)
    {
        try
        {
            var element = Focused(window, processId);
            if (element == null) return null;
            int[]? id = element.GetRuntimeId();
            if (id == null || id.Length == 0) return null;
            var bounds = element.Current.BoundingRectangle;
            int width = bounds.IsEmpty ? 0 : Math.Max(0, (int)bounds.Width);
            int height = bounds.IsEmpty ? 0 : Math.Max(0, (int)bounds.Height);
            return new UndoFocusSnapshot(id, element.Current.ControlType.Id, element.Current.Name ?? "",
                bounds.IsEmpty ? 0 : (int)bounds.Left, bounds.IsEmpty ? 0 : (int)bounds.Top, width, height);
        }
        catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or NotSupportedException
            or ArgumentException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // Prefer the recorded field, then the accessibility tree by runtime id, then the recorded
    // screen position. Falling back to whatever happens to be focused is what made undo act on
    // the browser frame instead of the input that received the words.
    private static AutomationElement? Resolve(IntPtr window, uint processId, UndoFocusSnapshot? snapshot)
    {
        var current = Focused(window, processId);
        if (snapshot == null) return current;
        if (current != null && Matches(current, snapshot)) return current;
        try
        {
            var root = AutomationElement.FromHandle(window);
            if (root != null)
            {
                var condition = new PropertyCondition(AutomationElement.RuntimeIdProperty, snapshot.RuntimeId);
                var found = root.FindFirst(TreeScope.Descendants, condition);
                if (found != null) return found;
            }
        }
        catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or NotSupportedException
            or ArgumentException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException) { }
        if (snapshot.Width > 0 && snapshot.Height > 0)
        {
            try
            {
                var at = AutomationElement.FromPoint(new System.Windows.Point(
                    snapshot.Left + snapshot.Width / 2.0, snapshot.Top + snapshot.Height / 2.0));
                if (at != null)
                {
                    var typed = at;
                    for (int i = 0; i < 4 && typed != null; i++)
                    {
                        if (typed.Current.ControlType.Id == snapshot.ControlType) return typed;
                        typed = TreeWalker.RawViewWalker.GetParent(typed);
                    }
                    if (at.TryGetCurrentPattern(TextPattern.Pattern, out _)) return at;
                }
            }
            catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or NotSupportedException
                or ArgumentException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException) { }
        }
        return current ?? SafeRoot(window);
    }

    private static AutomationElement? SafeRoot(IntPtr window)
    {
        try { return AutomationElement.FromHandle(window); }
        catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or NotSupportedException
            or ArgumentException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool Matches(AutomationElement element, UndoFocusSnapshot snapshot)
    {
        try
        {
            int[]? id = element.GetRuntimeId();
            return id != null && id.SequenceEqual(snapshot.RuntimeId);
        }
        catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or NotSupportedException
            or ArgumentException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // A text field can expose ValuePattern on the input while TextPattern lives on the document
    // child. Walk up a few levels so either half can be used.
    private static AutomationElement? ValueHost(AutomationElement element)
    {
        AutomationElement? current = element;
        for (int i = 0; i < 5 && current != null; i++)
        {
            try
            {
                if (current.TryGetCurrentPattern(ValuePattern.Pattern, out _)) return current;
                current = TreeWalker.RawViewWalker.GetParent(current);
            }
            catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or NotSupportedException
                or ArgumentException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
            {
                return null;
            }
        }
        return null;
    }

    private static void EnsureFocus(AutomationElement element)
    {
        try
        {
            element.SetFocus();
            Thread.Sleep(50);
        }
        catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or NotSupportedException
            or ArgumentException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException) { }
    }

    // Chromium's accessibility element can live in a renderer process while the top-level window
    // belongs to the browser process. Comparing only ProcessId made every UI Automation route
    // look unsupported in exactly the browser fields this undo is for. Accept the focused element
    // when it is either the recorded process or a descendant of the recorded top-level window.
    private static readonly HashSet<IntPtr> accessibilityWarmed = new();
    private static AutomationElement? Focused(IntPtr window, uint processId)
    {
        if (Native.GetForegroundWindow() != window) return null;
        Native.EnableAccessibility(window);
        // Chromium builds the renderer accessibility tree just after the probe; the first query
        // can otherwise still return only the browser frame. Only the first look pays the wait.
        bool firstLook;
        lock (accessibilityWarmed) firstLook = accessibilityWarmed.Add(window);
        if (firstLook) Thread.Sleep(30);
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
