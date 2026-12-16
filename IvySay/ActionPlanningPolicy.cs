namespace IvySay;

// The mode captured at task start can only become more restrictive during a task.
// A missing/unreadable settings snapshot must never enable a generative fallback.
internal static class ActionPlanningPolicy
{
    internal static bool MayUseGenerative(bool strictAtStart, bool settingsReadable, bool actionsEnabled, bool controlConsent, bool strictNow) =>
        !strictAtStart && settingsReadable && actionsEnabled && controlConsent && !strictNow;
}
