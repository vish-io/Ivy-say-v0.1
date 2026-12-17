using System.Windows.Automation;

namespace IvySay;

// UI Automation is local. Screen text is untrusted and never interpreted as instructions.
// The provider may be buggy or hang; the caller uses a timeout and cancellation before invoke.
internal static class AccessibleControlActions
{
    internal sealed record Candidate(string Name, UiActionKind Kind, int[] RuntimeId, string? Text = null, System.Windows.Rect Bounds = default);
    internal enum Outcome { Verified, AlreadyDone, Unverified }

    private static AutomationElement Find(WindowActionTarget window, UiActionRequest request, CancellationToken token, int[]? expectedId = null)
    {
        token.ThrowIfCancellationRequested();
        if (!window.CanInteract()) throw new InvalidOperationException("The original app window changed.");
        var root = AutomationElement.FromHandle(window.Handle) ?? throw new InvalidOperationException("The app does not expose accessible controls.");
        var kind = request.Kind switch { UiActionKind.Press => ControlType.Button, UiActionKind.Select => ControlType.TabItem, UiActionKind.OpenLink => ControlType.Hyperlink, UiActionKind.SelectItem => ControlType.ListItem, UiActionKind.ExpandCombo or UiActionKind.CollapseCombo => ControlType.ComboBox, UiActionKind.ExpandTreeItem or UiActionKind.CollapseTreeItem => ControlType.TreeItem, UiActionKind.Type => ControlType.Edit, UiActionKind.Check or UiActionKind.Uncheck => ControlType.CheckBox, _ => throw new ArgumentOutOfRangeException(nameof(request)) };
        var condition = new AndCondition(new PropertyCondition(AutomationElement.NameProperty, request.Name, PropertyConditionFlags.IgnoreCase), new PropertyCondition(AutomationElement.ControlTypeProperty, kind));
        var found = root.FindAll(TreeScope.Descendants, condition);
        token.ThrowIfCancellationRequested();
        AutomationElement? selected = null;
        foreach (AutomationElement element in found)
        {
            token.ThrowIfCancellationRequested();
            var current = element.Current;
            if (current.ProcessId != window.ProcessId || !current.IsEnabled || current.IsOffscreen || current.IsPassword) continue;
            if (expectedId != null && !AccessibleRuntimeIdentity.Matches(expectedId, element.GetRuntimeId())) continue;
            if (selected != null) throw new InvalidOperationException("More than one matching control is visible. Nothing was pressed.");
            selected = element;
        }
        return selected ?? throw new InvalidOperationException("I couldn't find one enabled, visible matching control in the original app.");
    }
    // Candidate metadata is not shared unless the user separately permits it.
    // This intentionally excludes editable fields; no text is read or generated here.
    internal static List<Candidate> EnumerateCandidates(WindowActionTarget window, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!window.CanInteract()) throw new InvalidOperationException("The original app window changed.");
        var root = AutomationElement.FromHandle(window.Handle) ?? throw new InvalidOperationException("The app does not expose controls.");
        var types = new OrCondition(new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.CheckBox),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Hyperlink),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ComboBox),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TreeItem));
        var found = root.FindAll(TreeScope.Descendants, types);
        var result = new List<Candidate>();
        foreach (AutomationElement element in found)
        {
            token.ThrowIfCancellationRequested();
            var info = element.Current; string name = info.Name ?? "";
            if (info.ProcessId != window.ProcessId || !info.IsEnabled || info.IsOffscreen || info.IsPassword || name.Length is < 1 or > 60 || name.Any(char.IsControl)) continue;
            var rect = info.BoundingRectangle;
            var bounds = new HybridTargetIdentity.Bounds(rect.X, rect.Y, rect.Width, rect.Height);
            var id = element.GetRuntimeId();
            if (!bounds.Valid || id.Length == 0) continue;
            if (info.ControlType == ControlType.Button && element.TryGetCurrentPattern(InvokePattern.Pattern, out _)) result.Add(new(name, UiActionKind.Press, id, null, rect));
            else if (info.ControlType == ControlType.TabItem && element.TryGetCurrentPattern(SelectionItemPattern.Pattern, out _)) result.Add(new(name, UiActionKind.Select, id, null, rect));
            else if (info.ControlType == ControlType.Hyperlink && element.TryGetCurrentPattern(InvokePattern.Pattern, out _)) result.Add(new(name, UiActionKind.OpenLink, id, null, rect));
            else if (info.ControlType == ControlType.ListItem && element.TryGetCurrentPattern(SelectionItemPattern.Pattern, out _)) result.Add(new(name, UiActionKind.SelectItem, id, null, rect));
            else if ((info.ControlType == ControlType.ComboBox || info.ControlType == ControlType.TreeItem) &&
                     element.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out object expansion) &&
                     ExpansionPolicy.IsActionable((int)((ExpandCollapsePattern)expansion).Current.ExpandCollapseState))
            {
                bool combo = info.ControlType == ControlType.ComboBox;
                result.Add(new(name, combo ? UiActionKind.ExpandCombo : UiActionKind.ExpandTreeItem, id, null, rect));
                result.Add(new(name, combo ? UiActionKind.CollapseCombo : UiActionKind.CollapseTreeItem, id, null, rect));
            }
            else if (info.ControlType == ControlType.CheckBox && element.TryGetCurrentPattern(TogglePattern.Pattern, out _))
            {
                result.Add(new(name, UiActionKind.Check, id, null, rect));
                result.Add(new(name, UiActionKind.Uncheck, id, null, rect));
            }
            if (result.Count > ControlCandidateBatching.MaximumOptions) throw new InvalidOperationException("Too many eligible controls for a complete decision.");
        }
        token.ThrowIfCancellationRequested();
        if (!window.CanInteract()) throw new InvalidOperationException("The original app changed.");
        return result;
    }
    // Non-password, writable UIA fields only. Never read current values.
    internal static List<Candidate> EnumerateTextFields(WindowActionTarget window, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!window.CanInteract()) throw new InvalidOperationException("The original app window changed.");
        var root = AutomationElement.FromHandle(window.Handle) ?? throw new InvalidOperationException("The app does not expose fields.");
        var found = root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));
        var result = new List<Candidate>();
        foreach (AutomationElement element in found)
        {
            token.ThrowIfCancellationRequested();
            var info = element.Current; string name = info.Name ?? "";
            if (info.ProcessId != window.ProcessId || !info.IsEnabled || info.IsOffscreen || info.IsPassword || name.Length is < 1 or > 60 || name.Any(char.IsControl) ||
                !element.TryGetCurrentPattern(ValuePattern.Pattern, out object pattern) || ((ValuePattern)pattern).Current.IsReadOnly) continue;
            var rect = info.BoundingRectangle;
            var bounds = new HybridTargetIdentity.Bounds(rect.X, rect.Y, rect.Width, rect.Height);
            var id = element.GetRuntimeId();
            if (!bounds.Valid || id.Length == 0) continue;
            result.Add(new Candidate(name, UiActionKind.Type, id, null, rect));
            if (result.Count > 40) throw new InvalidOperationException("Too many eligible fields for a complete decision.");
        }
        token.ThrowIfCancellationRequested();
        if (!window.CanInteract()) throw new InvalidOperationException("The original app changed.");
        return result;
    }
    internal static bool SameCandidate(Candidate a, Candidate b) => a.Kind == b.Kind && string.Equals(a.Name, b.Name, StringComparison.Ordinal) &&
        a.RuntimeId.SequenceEqual(b.RuntimeId) && new HybridTargetIdentity.Bounds(a.Bounds.X, a.Bounds.Y, a.Bounds.Width, a.Bounds.Height)
        .Near(new HybridTargetIdentity.Bounds(b.Bounds.X, b.Bounds.Y, b.Bounds.Width, b.Bounds.Height));

    internal static Candidate Observe(WindowActionTarget window, UiActionRequest request, CancellationToken token, Candidate? expected = null)
    {
        if (expected != null && (expected.Kind != request.Kind || !string.Equals(expected.Name, request.Name, StringComparison.Ordinal))) throw new InvalidOperationException("The selected control changed.");
        var element = Find(window, request, token, expected?.RuntimeId);
        bool supported = request.Kind switch {
            UiActionKind.Press or UiActionKind.OpenLink => element.TryGetCurrentPattern(InvokePattern.Pattern, out _),
            UiActionKind.Select or UiActionKind.SelectItem => element.TryGetCurrentPattern(SelectionItemPattern.Pattern, out _),
            UiActionKind.ExpandCombo or UiActionKind.CollapseCombo or UiActionKind.ExpandTreeItem or UiActionKind.CollapseTreeItem =>
                element.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out object expansion) && ExpansionPolicy.IsActionable((int)((ExpandCollapsePattern)expansion).Current.ExpandCollapseState),
            UiActionKind.Type => element.TryGetCurrentPattern(ValuePattern.Pattern, out object value) && !((ValuePattern)value).Current.IsReadOnly,
            _ => element.TryGetCurrentPattern(TogglePattern.Pattern, out _)
        };
        if (!supported) throw new InvalidOperationException("That control does not support the requested action.");
        token.ThrowIfCancellationRequested();
        return new Candidate(element.Current.Name, request.Kind, element.GetRuntimeId(), request.Text, element.Current.BoundingRectangle);
    }
    internal static bool IsFocusedField(WindowActionTarget window, Candidate candidate, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (candidate.Kind != UiActionKind.Type || Native.GetForegroundWindow() != window.Handle) return false;
        var focused = AutomationElement.FocusedElement;
        return focused != null && focused.Current.ProcessId == window.ProcessId && focused.GetRuntimeId().SequenceEqual(candidate.RuntimeId) &&
            focused.TryGetCurrentPattern(ValuePattern.Pattern, out object pattern) &&
            !((ValuePattern)pattern).Current.IsReadOnly && ((ValuePattern)pattern).Current.Value == candidate.Text;
    }
    // Focus and insert without replacing the entire field. Never submit or send shortcuts.
    internal static void InsertIntoField(WindowActionTarget window, Candidate candidate, Func<bool> enabled, CancellationToken token)
    {
        if (candidate.Kind != UiActionKind.Type || string.IsNullOrEmpty(candidate.Text)) throw new InvalidOperationException("Missing text or field.");
        var field = Find(window, new UiActionRequest(UiActionKind.Type, candidate.Name, candidate.Text), token, candidate.RuntimeId);
        var bounds = field.Current.BoundingRectangle;
        if (!new HybridTargetIdentity.Bounds(candidate.Bounds.X, candidate.Bounds.Y, candidate.Bounds.Width, candidate.Bounds.Height)
            .Near(new HybridTargetIdentity.Bounds(bounds.X, bounds.Y, bounds.Width, bounds.Height)) ||
            !field.TryGetCurrentPattern(ValuePattern.Pattern, out object obj) || ((ValuePattern)obj).Current.IsReadOnly)
            throw new InvalidOperationException("The field changed.");
        if (!enabled() || Native.GetForegroundWindow() != window.Handle) throw new InvalidOperationException("The original app changed.");
        field.SetFocus();
        void Validate()
        {
            token.ThrowIfCancellationRequested();
            var focused = AutomationElement.FocusedElement;
            if (!enabled() || !window.CanInteract() || Native.GetForegroundWindow() != window.Handle || focused == null ||
                focused.Current.IsPassword || !focused.Current.IsEnabled || focused.Current.IsOffscreen || focused.Current.ProcessId != window.ProcessId ||
                !focused.GetRuntimeId().SequenceEqual(candidate.RuntimeId))
                throw new InvalidOperationException("The field or focus changed; some text may have been inserted.");
        }
        Validate();
        Native.TypeText(candidate.Text, window.Handle, IntPtr.Zero, validateTarget: Validate);
    }

    internal static Outcome Execute(WindowActionTarget window, Candidate candidate, CancellationToken token, bool focusAfterTyping = false)
    {
        var element = Find(window, new UiActionRequest(candidate.Kind, candidate.Name, candidate.Text), token, candidate.RuntimeId);
        var currentBounds = element.Current.BoundingRectangle;
        var previousBounds = new HybridTargetIdentity.Bounds(candidate.Bounds.X, candidate.Bounds.Y, candidate.Bounds.Width, candidate.Bounds.Height);
        var observedBounds = new HybridTargetIdentity.Bounds(currentBounds.X, currentBounds.Y, currentBounds.Width, currentBounds.Height);
        if (!element.GetRuntimeId().SequenceEqual(candidate.RuntimeId) || !previousBounds.Near(observedBounds) || !window.CanInteract())
            throw new InvalidOperationException("The control or app changed after confirmation. Nothing was pressed.");
        token.ThrowIfCancellationRequested();
        if (candidate.Kind == UiActionKind.Type)
        {
            if (string.IsNullOrEmpty(candidate.Text) || !element.TryGetCurrentPattern(ValuePattern.Pattern, out object valueObject)) throw new InvalidOperationException("The text field changed.");
            var value = (ValuePattern)valueObject;
            if (value.Current.IsReadOnly || element.Current.IsPassword) throw new InvalidOperationException("This field is protected or read-only.");
            token.ThrowIfCancellationRequested(); value.SetValue(candidate.Text);
            try
            {
                if (value.Current.Value != candidate.Text) return Outcome.Unverified;
                if (focusAfterTyping)
                {
                    token.ThrowIfCancellationRequested();
                    element.SetFocus();
                    if (!IsFocusedField(window, candidate, token)) return Outcome.Unverified;
                }
                return Outcome.Verified;
            }
            catch { return Outcome.Unverified; }
        }
        if (candidate.Kind is UiActionKind.Press or UiActionKind.OpenLink)
        {
            if (!element.TryGetCurrentPattern(InvokePattern.Pattern, out object pattern)) throw new InvalidOperationException("The button changed.");
            token.ThrowIfCancellationRequested();
            ((InvokePattern)pattern).Invoke();
            return Outcome.Unverified; // Returning from Invoke does not prove the application's outcome.
        }
        if (candidate.Kind is UiActionKind.Select or UiActionKind.SelectItem)
        {
            if (!element.TryGetCurrentPattern(SelectionItemPattern.Pattern, out object pattern)) throw new InvalidOperationException("The tab changed.");
            var selection = (SelectionItemPattern)pattern;
            if (selection.Current.IsSelected) return Outcome.AlreadyDone;
            token.ThrowIfCancellationRequested(); selection.Select();
            try { return selection.Current.IsSelected ? Outcome.Verified : Outcome.Unverified; } catch { return Outcome.Unverified; }
        }
        if (candidate.Kind is UiActionKind.ExpandCombo or UiActionKind.CollapseCombo or UiActionKind.ExpandTreeItem or UiActionKind.CollapseTreeItem)
        {
            if (!element.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out object expansionObject)) throw new InvalidOperationException("The control changed.");
            var expansion = (ExpandCollapsePattern)expansionObject;
            bool expand = candidate.Kind is UiActionKind.ExpandCombo or UiActionKind.ExpandTreeItem;
            var state = expansion.Current.ExpandCollapseState;
            if (!ExpansionPolicy.IsActionable((int)state)) throw new InvalidOperationException("The control state is unclear. Nothing was changed.");
            var desiredState = expand ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;
            if (state == desiredState) return Outcome.AlreadyDone;
            token.ThrowIfCancellationRequested();
            if (expand) expansion.Expand(); else expansion.Collapse();
            try { return expansion.Current.ExpandCollapseState == desiredState ? Outcome.Verified : Outcome.Unverified; } catch { return Outcome.Unverified; }
        }
        if (!element.TryGetCurrentPattern(TogglePattern.Pattern, out object toggleObject)) throw new InvalidOperationException("The checkbox changed.");
        var toggle = (TogglePattern)toggleObject;
        var desired = candidate.Kind == UiActionKind.Check ? ToggleState.On : ToggleState.Off;
        if (toggle.Current.ToggleState == desired) return Outcome.AlreadyDone;
        if (toggle.Current.ToggleState == ToggleState.Indeterminate) throw new InvalidOperationException("The checkbox state is unclear. Nothing was changed.");
        token.ThrowIfCancellationRequested(); toggle.Toggle();
        try { return toggle.Current.ToggleState == desired ? Outcome.Verified : Outcome.Unverified; } catch { return Outcome.Unverified; }
    }
}
