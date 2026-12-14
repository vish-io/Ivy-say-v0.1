using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace IvySay;

// Two eyes share one transform: they always look in the same direction.
// The timer only chooses a new gaze occasionally; WPF performs the small transition.
public sealed class PillEyes : FrameworkElement
{
    private readonly TranslateTransform gaze = new();
    private readonly DispatcherTimer timer = new();

    public PillEyes()
    {
        RenderTransform = gaze;
        timer.Tick += (_, _) => LookSomewhere();
        Loaded += (_, _) => { SystemParameters.StaticPropertyChanged += MotionChanged; UpdateMotion(); };
        Unloaded += (_, _) => { SystemParameters.StaticPropertyChanged -= MotionChanged; Stop(); };
        IsVisibleChanged += (_, _) => UpdateMotion();
    }
    private void MotionChanged(object? sender, PropertyChangedEventArgs e) => UpdateMotion();
    private void UpdateMotion()
    {
        if (!IsLoaded || !IsVisible || !SystemParameters.ClientAreaAnimation || SystemParameters.HighContrast) { Stop(); return; }
        if (!timer.IsEnabled) { timer.Interval = TimeSpan.FromSeconds(1.5); timer.Start(); }
    }
    private void Stop()
    {
        timer.Stop();
        gaze.BeginAnimation(TranslateTransform.XProperty, null);
        gaze.BeginAnimation(TranslateTransform.YProperty, null);
        gaze.X = 0; gaze.Y = 0;
    }
    private void LookSomewhere()
    {
        if (!IsVisible || !SystemParameters.ClientAreaAnimation || SystemParameters.HighContrast) { Stop(); return; }
        double duration = Random.Shared.Next(260, 900);
        var ease = new SineEase { EasingMode = EasingMode.EaseInOut };
        gaze.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(Random.Shared.NextDouble() * 6 - 3, TimeSpan.FromMilliseconds(duration)) { EasingFunction = ease });
        gaze.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(Random.Shared.NextDouble() * 2.4 - 1.2, TimeSpan.FromMilliseconds(duration)) { EasingFunction = ease });
        timer.Interval = TimeSpan.FromMilliseconds(Random.Shared.Next(1100, 3200));
    }
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double mid = ActualWidth / 2, y = ActualHeight / 2;
        dc.DrawEllipse(Brushes.White, null, new Point(mid - 4.8, y), 2.42, 2.42);
        dc.DrawEllipse(Brushes.White, null, new Point(mid + 4.8, y), 2.42, 2.42);
    }
}
