namespace IvySay;

// Only locally observed action types are retained, not labels, provider text,
// typed text, screenshot data or inferred success. The original goal is separate.
internal static class VisualTaskHistory
{
    internal const int MaxEntries = VisualActionPolicy.MaximumSteps - 1;
    internal static bool Valid(IReadOnlyList<string> actions) => actions.Count <= MaxEntries &&
        actions.All(action => action is "click" or "double_click" or "triple_click" or "move" or "right_click" or "middle_click" or "drag_and_drop" or "scroll" or "type" or "press_key" or "hotkey");
    internal static string Describe(IReadOnlyList<string> actions)
    {
        if (!Valid(actions)) throw new ArgumentException("Invalid visual history.");
        return "Prior input requests sent in this task (none of their outcomes are verified): " + string.Join(", ", actions) + ". Reassess the current screenshot; do not assume these requests succeeded.";
    }
}
