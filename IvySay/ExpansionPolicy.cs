namespace IvySay;

// UI Automation ExpandCollapseState: Collapsed=0, Expanded=1,
// PartiallyExpanded=2, LeafNode=3. Unknown and transient states fail closed.
internal static class ExpansionPolicy
{
    internal static bool IsActionable(int state) => state is 0 or 1;
}
