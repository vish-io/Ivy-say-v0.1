using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace IvySay;

// Native, purpose-led motion. The real state changes immediately; animations are optional.
// Owned transforms are composed with existing transforms, and interrupted transitions are
// replaced rather than queued. Disabling Windows animations or using high contrast makes all
// paths settle immediately at the final state.
internal static class Lively
{
    internal static bool? MotionOverride { get; set; } // deterministic UI tests only
    public static bool MotionAllowed => MotionOverride ?? MotionSpec.Allowed(SystemParameters.ClientAreaAnimation, SystemParameters.HighContrast);
    private sealed class MotionNode
    {
        public readonly TranslateTransform Shift = new();
        public readonly ScaleTransform Scale = new(1, 1);
        public readonly TransformGroup Group = new();
        public MotionNode(Transform original) { Group.Children.Add(original); Group.Children.Add(Scale); Group.Children.Add(Shift); }
    }
    private static readonly ConditionalWeakTable<UIElement, MotionNode> Nodes = new();
    private static MotionNode Node(UIElement element)
    {
        if (Nodes.TryGetValue(element, out var found) && ReferenceEquals(element.RenderTransform, found.Group)) return found;
        Nodes.Remove(element);
        var node = new MotionNode(element.RenderTransform ?? Transform.Identity);
        Nodes.Add(element, node);
        element.RenderTransform = node.Group;
        return node;
    }
    // Every UI transition shares the pill's curve. CubicEase EaseOut leaves its resting point at
    // full speed, which reads as a lurch on a 200 ms entrance; the pill had already moved to a
    // softer start, so the windows beside it were the last place still using the old curve.
    //
    // EasingFunctionBase applies the mode by reflecting EaseInCore, so this wrapper is the
    // identity that makes its public Ease(t) equal IslandEase.EaseOutSoft(t). Keeping one curve
    // means a page, a dialog, a menu and the pill cannot disagree about how motion feels.
    private sealed class SoftEase : EasingFunctionBase
    {
        protected override double EaseInCore(double normalizedTime) =>
            1 - IslandEase.EaseOutSoft(1 - Math.Clamp(normalizedTime, 0, 1));
        protected override Freezable CreateInstanceCore() => new SoftEase();
    }
    // Callers that start an animation of their own (the switch thumb, the success breath) use the
    // same instance shape rather than falling back to a different curve for one control.
    internal static EasingFunctionBase Easing() => new SoftEase();
    private static DoubleAnimation Tween(double from, double to, int ms) => new(from, to, TimeSpan.FromMilliseconds(ms))
    { EasingFunction = Easing(), FillBehavior = FillBehavior.Stop };
    private static void Fade(UIElement element, double from, int ms)
    {
        element.BeginAnimation(UIElement.OpacityProperty, null);
        element.Opacity = 1;
        if (MotionAllowed) element.BeginAnimation(UIElement.OpacityProperty, Tween(from, 1, ms));
    }
    private static void Shift(UIElement element, double x, double y, int ms)
    {
        var shift = Node(element).Shift;
        shift.BeginAnimation(TranslateTransform.XProperty, null); shift.BeginAnimation(TranslateTransform.YProperty, null);
        shift.X = shift.Y = 0;
        if (!MotionAllowed) return;
        shift.BeginAnimation(TranslateTransform.XProperty, Tween(x, 0, ms));
        shift.BeginAnimation(TranslateTransform.YProperty, Tween(y, 0, ms));
    }
    public static void Page(UIElement element, int direction)
    {
        Fade(element, .88, MotionSpec.PageMs);
        Shift(element, direction < 0 ? -MotionSpec.PageDistance : MotionSpec.PageDistance, 0, MotionSpec.PageMs);
    }
    public static void Panel(UIElement element) { Fade(element, .9, MotionSpec.DialogMs); Shift(element, 0, MotionSpec.PanelDistance, MotionSpec.DialogMs); }
    public static void Menu(UIElement element) { Fade(element, .9, MotionSpec.MenuMs); Shift(element, 0, -MotionSpec.PanelDistance, MotionSpec.MenuMs); }
    public static void State(UIElement element) { Fade(element, .78, MotionSpec.StateMs); Shift(element, 0, 3, MotionSpec.StateMs); }
    public static void MoveIndicator(TranslateTransform shift, double target, bool animate)
    {
        double from = shift.Y;
        shift.BeginAnimation(TranslateTransform.YProperty, null);
        shift.Y = target;
        if (animate && MotionAllowed && Math.Abs(from - target) > .01)
            shift.BeginAnimation(TranslateTransform.YProperty, Tween(from, target, MotionSpec.PageMs));
    }
    public static void Dialog(UIElement element)
    {
        Fade(element, .9, MotionSpec.DialogMs);
        Shift(element, 0, MotionSpec.PanelDistance, MotionSpec.DialogMs);
    }
    public static void PressScale(UIElement element, double to = MotionSpec.PressScale) => Scale(element, MotionAllowed ? to : 1, MotionSpec.PressMs);
    public static void ReleaseScale(UIElement element) => Scale(element, 1, MotionSpec.ReleaseMs);
    private static void Scale(UIElement element, double target, int duration)
    {
        var scale = Node(element).Scale;
        double fromX = scale.ScaleX, fromY = scale.ScaleY;
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, null); scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        scale.ScaleX = scale.ScaleY = target;
        if (!MotionAllowed) return;
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, Tween(fromX, target, duration));
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, Tween(fromY, target, duration));
    }
    // Layered entrance durations provide a gentle visual hierarchy without delaying usability.
    public static void GardenEntrance(UIElement element, int milliseconds)
    {
        Fade(element, .86, milliseconds);
        Shift(element, 0, 9, milliseconds);
    }
    public static void Progress(ScaleTransform scale, double target, bool animate)
    {
        double from = scale.ScaleX;
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        scale.ScaleX = target;
        if (animate && MotionAllowed && Math.Abs(from - target) > .001)
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, Tween(from, target, MotionSpec.ProgressMs));
    }
    public static void FadeIn(UIElement element, int milliseconds = MotionSpec.StateMs) => Fade(element, .88, milliseconds);
    public static void RiseIn(UIElement element) => Shift(element, 0, MotionSpec.PanelDistance, MotionSpec.DialogMs);
}
