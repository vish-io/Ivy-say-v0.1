using System.Windows.Automation;

namespace IvySay;

// UI Automation is local. Screen text is untrusted and never interpreted as instructions.
// The provider may be buggy or hang; the caller uses a timeout and cancellation before invoke.
internal static class AccessibleControlActions
{
    internal sealed record Candidate(string Name, UiActionKind Kind, int[] RuntimeId, string? Text = null, System.Windows.Rect Bounds = default);
    internal enum Outcome { Verified, AlreadyDone, Unverified }

    private static AutomationElement Find(WindowActionTarget window, UiActionRequest request, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!window.CanInteract()) throw new InvalidOperationException("The original app window changed.");
        var root = AutomationElement.FromHandle(window.Handle) ?? throw new InvalidOperationException("The app does not expose accessible controls.");
        var kind = request.Kind switch { UiActionKind.Press => ControlType.Button, UiActionKind.Select => ControlType.TabItem, UiActionKind.Type => ControlType.Edit, _ => ControlType.CheckBox };
        var condition = new AndCondition(new PropertyCondition(AutomationElement.NameProperty, request.Name, PropertyConditionFlags.IgnoreCase), new PropertyCondition(AutomationElement.ControlTypeProperty, kind));
        var found = root.FindAll(TreeScope.Descendants, condition);
        token.ThrowIfCancellationRequested();
        AutomationElement? selected = null;
        foreach (AutomationElement element in found)
        {
            token.ThrowIfCancellationRequested();
            var current = element.Current;
            if (current.ProcessId != window.ProcessId || !current.IsEnabled || current.IsOffscreen || current.IsPassword) continue;
            if (selected != null) throw new InvalidOperationException("More than one matching control is visible. Nothing was pressed.");
            selected = element;
        }
        return selected ?? throw new InvalidOperationException("I couldn't find one enabled, visible matching control in the original app.");
    }
    internal static Candidate Observe(WindowActionTarget window, UiActionRequest request, CancellationToken token)
    {
        var element = Find(window, request, token);
        bool supported = request.Kind switch {
            UiActionKind.Press => element.TryGetCurrentPattern(InvokePattern.Pattern, out _),
            UiActionKind.Select => element.TryGetCurrentPattern(SelectionItemPattern.Pattern, out _),
            UiActionKind.Type => element.TryGetCurrentPattern(ValuePattern.Pattern, out object value) && !((ValuePattern)value).Current.IsReadOnly,
            _ => element.TryGetCurrentPattern(TogglePattern.Pattern, out _)
        };
        if (!supported) throw new InvalidOperationException("That control does not support the requested action.");
        token.ThrowIfCancellationRequested();
        return new Candidate(element.Current.Name, request.Kind, element.GetRuntimeId(), request.Text, element.Current.BoundingRectangle);
    }
    internal static Outcome Execute(WindowActionTarget window, Candidate candidate, CancellationToken token)
    {
        var element = Find(window, new UiActionRequest(candidate.Kind, candidate.Name, candidate.Text), token);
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
            try { return value.Current.Value == candidate.Text ? Outcome.Verified : Outcome.Unverified; } catch { return Outcome.Unverified; }
        }
        if (candidate.Kind == UiActionKind.Press)
        {
            if (!element.TryGetCurrentPattern(InvokePattern.Pattern, out object pattern)) throw new InvalidOperationException("The button changed.");
            token.ThrowIfCancellationRequested();
            ((InvokePattern)pattern).Invoke();
            return Outcome.Unverified; // Returning from Invoke does not prove the application's outcome.
        }
        if (candidate.Kind == UiActionKind.Select)
        {
            if (!element.TryGetCurrentPattern(SelectionItemPattern.Pattern, out object pattern)) throw new InvalidOperationException("The tab changed.");
            var selection = (SelectionItemPattern)pattern;
            if (selection.Current.IsSelected) return Outcome.AlreadyDone;
            token.ThrowIfCancellationRequested(); selection.Select();
            try { return selection.Current.IsSelected ? Outcome.Verified : Outcome.Unverified; } catch { return Outcome.Unverified; }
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
