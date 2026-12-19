namespace IvySay;

// Purpose-based motion tokens: movement is feedback, never a prerequisite for an action.
internal static class MotionSpec
{
    internal const int PressMs = 90, ReleaseMs = 180, StateMs = 160, MenuMs = 180, PageMs = 240, DialogMs = 220;
    internal const double PressScale = 0.975, PageDistance = 10, PanelDistance = 6;
    internal static bool Allowed(bool windowsAnimations, bool highContrast) => windowsAnimations && !highContrast;
}
