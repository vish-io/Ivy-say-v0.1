namespace IvySay;

// Local action metadata: a provider can choose an option, but cannot choose its operation.
internal static class ControlActionLabels
{
    internal static string DecisionAction(UiActionKind kind) => kind switch {
        UiActionKind.Press => "press", UiActionKind.Select => "select",
        UiActionKind.Check => "check", UiActionKind.Uncheck => "uncheck",
        UiActionKind.OpenLink => "open_link", UiActionKind.SelectItem => "select_list_item",
        UiActionKind.ExpandCombo => "expand_combo_box", UiActionKind.CollapseCombo => "collapse_combo_box",
        UiActionKind.ExpandTreeItem => "expand_tree_item", UiActionKind.CollapseTreeItem => "collapse_tree_item",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };
    internal static string Verb(UiActionKind kind) => kind switch {
        UiActionKind.Press => "press", UiActionKind.Select or UiActionKind.SelectItem => "select",
        UiActionKind.OpenLink => "open", UiActionKind.Check => "check", UiActionKind.Uncheck => "uncheck",
        UiActionKind.ExpandCombo or UiActionKind.ExpandTreeItem => "expand",
        UiActionKind.CollapseCombo or UiActionKind.CollapseTreeItem => "collapse",
        UiActionKind.Type => "replace the contents of", _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };
    internal static string Type(UiActionKind kind) => kind switch {
        UiActionKind.Press => "button", UiActionKind.Select => "tab", UiActionKind.OpenLink => "link",
        UiActionKind.SelectItem => "list item", UiActionKind.Type => "text field",
        UiActionKind.ExpandCombo or UiActionKind.CollapseCombo => "combo box",
        UiActionKind.ExpandTreeItem or UiActionKind.CollapseTreeItem => "tree item",
        UiActionKind.Check or UiActionKind.Uncheck => "checkbox", _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };
}
