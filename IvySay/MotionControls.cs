using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace IvySay;

// Animate the visual surface, never the button's hit target. Keyboard and mouse share feedback.
internal static class MotionButton
{
    public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached("Enabled", typeof(bool), typeof(MotionButton), new PropertyMetadata(false, Changed));
    public static void SetEnabled(DependencyObject d, bool value) => d.SetValue(EnabledProperty, value);
    public static bool GetEnabled(DependencyObject d) => (bool)d.GetValue(EnabledProperty);
    private static void Changed(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Button button) return;
        if ((bool)e.NewValue)
        {
            button.PreviewMouseLeftButtonDown += Down; button.PreviewMouseLeftButtonUp += Up;
            button.MouseLeave += Leave; button.LostKeyboardFocus += LostFocus;
            button.PreviewKeyDown += KeyDown; button.PreviewKeyUp += KeyUp;
            button.IsEnabledChanged += EnabledChanged;
        }
        else
        {
            button.PreviewMouseLeftButtonDown -= Down; button.PreviewMouseLeftButtonUp -= Up;
            button.MouseLeave -= Leave; button.LostKeyboardFocus -= LostFocus;
            button.PreviewKeyDown -= KeyDown; button.PreviewKeyUp -= KeyUp;
            button.IsEnabledChanged -= EnabledChanged;
            Set(button, false);
        }
    }
    private static FrameworkElement? Surface(Button button) => button.Template?.FindName("Surface", button) as FrameworkElement
        ?? button.Template?.FindName("Row", button) as FrameworkElement ?? button.Template?.FindName("Card", button) as FrameworkElement;
    private static void Set(Button button, bool pressed)
    {
        var surface = Surface(button); if (surface == null) return;
        surface.RenderTransformOrigin = new Point(.5, .5);
        if (pressed && button.IsEnabled) Lively.PressScale(surface); else Lively.ReleaseScale(surface);
    }
    private static void Down(object s, MouseButtonEventArgs e) => Set((Button)s, true);
    private static void Up(object s, MouseButtonEventArgs e) => Set((Button)s, false);
    private static void Leave(object s, MouseEventArgs e) => Set((Button)s, false);
    private static void LostFocus(object s, KeyboardFocusChangedEventArgs e) => Set((Button)s, false);
    private static void KeyDown(object s, KeyEventArgs e) { if (!e.IsRepeat && e.Key is Key.Space or Key.Enter) Set((Button)s, true); }
    private static void KeyUp(object s, KeyEventArgs e) { if (e.Key is Key.Space or Key.Enter) Set((Button)s, false); }
    private static void EnabledChanged(object s, DependencyPropertyChangedEventArgs e) { if (!(bool)e.NewValue) Set((Button)s, false); }
}

// WPF's old checkbox storyboard only animated on: on -> off left a stale thumb. Both
// directions now settle correctly, including repeated toggles and reduced motion.
internal static class MotionSwitch
{
    public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached("Enabled", typeof(bool), typeof(MotionSwitch), new PropertyMetadata(false, Changed));
    public static void SetEnabled(DependencyObject d, bool value) => d.SetValue(EnabledProperty, value);
    public static bool GetEnabled(DependencyObject d) => (bool)d.GetValue(EnabledProperty);
    private static void Changed(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not CheckBox box) return;
        if ((bool)e.NewValue) { box.Loaded += Loaded; box.Checked += Toggle; box.Unchecked += Toggle; box.Indeterminate += Toggle; }
        else { box.Loaded -= Loaded; box.Checked -= Toggle; box.Unchecked -= Toggle; box.Indeterminate -= Toggle; }
    }
    private static void Loaded(object s, RoutedEventArgs e) => Update((CheckBox)s, false);
    private static void Toggle(object s, RoutedEventArgs e) { if (ReferenceEquals(e.OriginalSource, s)) Update((CheckBox)s, true); }
    private static void Update(CheckBox box, bool animate)
    {
        if (box.Template?.FindName("ThumbShift", box) is not TranslateTransform shift) return;
        double target = box.IsChecked == true ? 20 : 0;
        double from = shift.X;
        shift.BeginAnimation(TranslateTransform.XProperty, null);
        shift.X = target;
        if (animate && box.IsLoaded && Lively.MotionAllowed && Math.Abs(from - target) > .01)
            shift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(from, target, TimeSpan.FromMilliseconds(MotionSpec.ReleaseMs))
            { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop });
    }
}
