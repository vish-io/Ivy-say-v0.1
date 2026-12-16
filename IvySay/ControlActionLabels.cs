namespace IvySay;

// Local action metadata: a provider can choose an option, but cannot choose its operation.
internal static class ControlActionLabels
{
    internal static string DecisionAction(UiActionKind kind) => kind switch {
        UiActionKind.Press => "press", UiActionKind.Select => "select",
        UiActionKind.Check => "check", UiActionKind.Uncheck => "uncheck",
        UiActionKind.OpenLink => "open_link", UiActionKind.SelectItem => "select_list_item",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };
    internal static string Verb(UiActionKind kind) => kind switch {
        UiActionKind.Press => "press", UiActionKind.Select or UiActionKind.SelectItem => "select",
        UiActionKind.OpenLink => "open", UiActionKind.Check => "check", UiActionKind.Uncheck => "uncheck",
        UiActionKind.Type => "replace the contents of", _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };
    internal static string Type(UiActionKind kind) => kind switch {
        UiActionKind.Press => "button", UiActionKind.Select => "tab", UiActionKind.OpenLink => "link",
        UiActionKind.SelectItem => "list item", UiActionKind.Type => "text field",
        UiActionKind.Check or UiActionKind.Uncheck => "checkbox", _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };
}
