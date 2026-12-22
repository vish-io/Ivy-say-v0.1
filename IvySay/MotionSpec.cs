namespace IvySay;

// Purpose-based motion tokens: movement is feedback, never a prerequisite for an action.
internal static class MotionSpec
{
    // The cadence every hand-drawn surface paces itself to. WPF already delivers one
    // CompositionTarget.Rendering callback per presented frame; this is the floor that keeps a
    // scene from being redrawn on a 144 Hz monitor more than twice as often as the eye can read
    // the movement, while still matching a 60 Hz display. It is one number instead of a 1d/30
    // literal in each view, so the Bud and the Garden cannot drift onto different clocks.
    internal const double FrameSeconds = 1d / 60;

    internal const int PressMs = 90, ReleaseMs = 180, StateMs = 160, MenuMs = 180, PageMs = 240, DialogMs = 220;
    internal const double PressScale = 0.975, PageDistance = 10, PanelDistance = 6;

    // A progress bar is a value, not an entrance: it should travel at a readable speed even when
    // the page around it snapped into place. Kept out of the entrance durations above for that
    // reason, instead of being a 520 buried in Lively.Progress.
    internal const int ProgressMs = 520;

    // The one success cue. A short outward peak followed by a longer settle reads as a breath;
    // two equal halves read as a bounce. The peak is deliberately a fraction over 1 and no more.
    internal const int SuccessMs = 320, SuccessPeakMs = 110;
    internal const double SuccessScale = 1.06;

    // The Bud grows between states instead of swapping artwork. Long enough to read as growth,
    // short enough that the state word beside it never feels behind.
    internal const int BudMs = 240;

    // The Garden's three entrance layers start together and each later one takes a fixed step
    // longer, so the heading settles first and the statistics last. One rhythm, three lengths;
    // three unrelated durations would read as three different animations.
    internal const int GardenEntranceMs = 300, GardenEntranceStaggerMs = 130;

    // The resting mark breathes; it must not blink. The full cycle is twice this, and the floor
    // is shallow enough that the mark stays legible at the bottom of the breath.
    internal const int IdlePulseMs = 1300;
    internal const double IdlePulseMin = 0.55;

    internal static bool Allowed(bool windowsAnimations, bool highContrast) => windowsAnimations && !highContrast;
}
