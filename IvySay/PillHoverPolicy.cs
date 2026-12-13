namespace IvySay;

// Whether the mouse is close enough to the resting bar to offer the full pill.
//
// The resting bar is 34 x 10 px. That is deliberately tiny, and correspondingly awkward to hit:
// a user who wants the status, the stop button or the menu has to land on a sliver of pixels at
// the top edge of the screen. Rather than make the bar bigger, it grows back to its full size
// when the pointer comes near it, and returns to the bar when the pointer leaves.
//
// Two details matter for this to feel right rather than twitchy:
//   1. The trigger area is larger than the bar and is measured in screen pixels, so the same
//      margin works on every display scale.
//   2. Hysteresis: a wider area engages, a slightly wider area holds. Without it, a pointer
//      resting exactly on the boundary would flip the pill back and forth every tick.
internal static class PillHoverPolicy
{
    // How close the pointer must come, in device-independent pixels, to open the pill.
    public const double EngageMargin = 28;
    // How far it must travel away again before the pill rests. The difference is the hysteresis.
    public const double ReleaseMargin = 40;

    // The bar plus the engage margin, as a screen-space rectangle centred on the bar.
    internal static (double Left, double Top, double Right, double Bottom) Zone(
        double surfaceLeft, double surfaceTop, double width, double height, double margin) =>
        (surfaceLeft - margin, surfaceTop - margin, surfaceLeft + width + margin, surfaceTop + height + margin);

    // True when the pointer is inside the engage zone. engaged selects which margin applies, so
    // the same geometry serves both the engage and the release test.
    internal static bool IsNear(double pointerX, double pointerY, double surfaceLeft, double surfaceTop,
        double width, double height, bool engaged)
    {
        double margin = engaged ? ReleaseMargin : EngageMargin;
        var zone = Zone(surfaceLeft, surfaceTop, width, height, margin);
        return pointerX >= zone.Left && pointerX <= zone.Right && pointerY >= zone.Top && pointerY <= zone.Bottom;
    }

    // Should the pill be open, given that the pointer is (or is not) near the resting bar.
    //
    // expanded: what the app already wants (a dictation, a status, a problem) — hover can only
    // ever add to that, never collapse something the user needs to read.
    internal static bool ShouldExpand(bool expanded, bool pointerNear, bool pillHidden) =>
        expanded || (pointerNear && !pillHidden);
}
