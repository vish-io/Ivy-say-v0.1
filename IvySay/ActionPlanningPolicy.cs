namespace IvySay;

// The mode and fallback consent captured at task start can only become more
// restrictive. Legacy Actions consent does not authorize generative planning.
internal static class ActionPlanningPolicy
{
    internal static bool HasPlanner(bool strict, bool generative, bool capture, bool share, bool routing, bool googleKey) =>
        (!strict && generative) || (capture && share && routing && googleKey);

    internal static bool MayUseGenerative(bool strictAtStart, bool fallbackAtStart, bool settingsReadable, bool actionsEnabled, bool controlConsent, bool strictNow, bool fallbackNow) =>
        !strictAtStart && fallbackAtStart && settingsReadable && actionsEnabled && controlConsent && !strictNow && fallbackNow;
}
