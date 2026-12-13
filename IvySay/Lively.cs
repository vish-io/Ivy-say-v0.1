using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace IvySay;

// Small motion that makes a static UI feel inhabited: press-in on buttons, hover on cards.
//
// The rule this file exists to enforce is that animation is never a gate. Every method checks
// reduced-motion and high-contrast first, and the un-animated state is always the correct final
// state, so a user who turns animations off gets a calm, complete interface rather than a broken
// one. Nothing here changes layout, focus or hit-testing.
//
// Everything is a scale transform on a container that already exists, because scaling a frozen
// transform on a border is cheap enough to run on every hover without a visible cost.
internal static class Lively
{
    public static bool MotionAllowed => SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;

    // 0.97 on press is the smallest change the eye reliably reads as "it moved".
    public static void PressScale(UIElement element, double to = 0.97)
    {
        if (!MotionAllowed || element.RenderTransform is not ScaleTransform scale) return;
        var duration = TimeSpan.FromMilliseconds(90);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(to, duration) { EasingFunction = ease });
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(to, duration) { EasingFunction = ease });
    }

    public static void ReleaseScale(UIElement element)
    {
        if (element.RenderTransform is not ScaleTransform scale) return;
        if (!MotionAllowed) { scale.ScaleX = 1; scale.ScaleY = 1; return; }
        // A slight overshoot on release: it reads as spring, not as a bounce.
        var duration = TimeSpan.FromMilliseconds(220);
        var ease = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.25 };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, duration) { EasingFunction = ease });
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1, duration) { EasingFunction = ease });
    }

    // For a control that is about to be replaced by something else: it leaves quickly, so the
    // next thing can arrive without the two fighting for the same space.
    public static void FadeOut(UIElement element, Action? then = null)
    {
        if (!MotionAllowed) { element.Opacity = 0; then?.Invoke(); return; }
        var animation = new DoubleAnimation(0, TimeSpan.FromMilliseconds(120)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
        animation.Completed += (_, _) => then?.Invoke();
        element.BeginAnimation(UIElement.OpacityProperty, animation);
    }

    public static void FadeIn(UIElement element, int milliseconds = 180)
    {
        if (!MotionAllowed) { element.Opacity = 1; return; }
        element.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(milliseconds)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    // A gentle lift when a panel appears: 6px, never more. Anything further starts to feel slow.
    public static void RiseIn(UIElement element)
    {
        if (!MotionAllowed) return;
        var transform = element.RenderTransform as TranslateTransform ?? new TranslateTransform();
        if (element.RenderTransform != transform) element.RenderTransform = transform;
        transform.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(6, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    // Attaches press feedback and cursor to a button-like element in one line, for controls built
    // in code rather than XAML.
    public static void MakeTactile(UIElement element)
    {
        var scale = new ScaleTransform(1, 1);
        element.RenderTransform = scale;
        element.RenderTransformOrigin = new Point(0.5, 0.5);
        if (element is FrameworkElement framework) framework.Cursor = AppCursors.Hand;
        switch (element)
        {
            case System.Windows.Controls.Primitives.ButtonBase button:
                button.PreviewMouseLeftButtonDown += (_, _) => PressScale(element);
                button.PreviewMouseLeftButtonUp += (_, _) => ReleaseScale(element);
                button.MouseLeave += (_, _) => { if (button.IsPressed) ReleaseScale(element); };
                break;
            case System.Windows.Controls.Border border:
                border.MouseLeftButtonDown += (_, _) => PressScale(element);
                border.MouseLeftButtonUp += (_, _) => ReleaseScale(element);
                border.MouseLeave += (_, _) => ReleaseScale(element);
                break;
        }
    }
}
