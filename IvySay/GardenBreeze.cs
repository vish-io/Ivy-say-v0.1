using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;

namespace IvySay;

// Decorative only: these tendrils do not imply a word count or record user activity.
// Motion is suspended while hidden or when Windows asks for reduced motion/high contrast.
public sealed class GardenBreeze : FrameworkElement
{
    private readonly Stopwatch clock = new();
    private bool rendering;
    private double lastFrame = -1, phase;
    private static readonly Pen Stem = new(new SolidColorBrush(Color.FromArgb(130, 77, 112, 78)), 1.15);
    private static readonly Brush Leaf = new SolidColorBrush(Color.FromArgb(105, 91, 137, 89));
    private static readonly Brush Petal = new SolidColorBrush(Color.FromArgb(100, 158, 121, 174));

    public GardenBreeze()
    {
        Loaded += (_, _) => { SystemParameters.StaticPropertyChanged += PreferencesChanged; UpdateMotion(); };
        Unloaded += (_, _) => { SystemParameters.StaticPropertyChanged -= PreferencesChanged; StopMotion(); };
        IsVisibleChanged += (_, _) => UpdateMotion();
    }
    private void PreferencesChanged(object? sender, PropertyChangedEventArgs e) => UpdateMotion();
    private void UpdateMotion()
    {
        if (!IsLoaded || !IsVisible || !SystemParameters.ClientAreaAnimation || SystemParameters.HighContrast)
        { StopMotion(); phase = 0; InvalidateVisual(); return; }
        if (rendering) return;
        rendering = true; clock.Restart(); lastFrame = -1;
        CompositionTarget.Rendering += Animate;
    }
    private void StopMotion()
    {
        if (rendering) CompositionTarget.Rendering -= Animate;
        rendering = false; clock.Stop();
    }
    private void Animate(object? sender, EventArgs e)
    {
        double now = clock.Elapsed.TotalSeconds;
        if (now - lastFrame < 1d / 20) return;
        lastFrame = now; phase = now; InvalidateVisual();
    }
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        // The artwork is deliberately independent of the user's progress. The painted canopy
        // stays in place; only these few translucent foreground tendrils sway in the breeze.
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight)));
        double scale = Math.Min(ActualWidth / 650, ActualHeight / 390);
        dc.PushTransform(new ScaleTransform(scale, scale));
        double width = ActualWidth / scale;
        DrawTendril(dc, width * .17, 0, 88, -1, phase);
        DrawTendril(dc, width * .34, 0, 60, 1, phase + 1.4);
        DrawTendril(dc, width * .74, 0, 68, -1, phase + 2.7);
        DrawTendril(dc, width * .91, 0, 96, 1, phase + 4.2);
        dc.Pop(); dc.Pop();
    }
    private static void DrawTendril(DrawingContext dc, double x, double y, double length, int direction, double time)
    {
        double sway = Math.Sin(time * .45) * 2.5;
        var path = new StreamGeometry();
        using (var g = path.Open())
        {
            g.BeginFigure(new Point(x, y), false, false);
            g.BezierTo(new Point(x + direction * 8, y + length * .35), new Point(x - direction * 5 + sway, y + length * .7), new Point(x + sway, y + length), true, false);
        }
        path.Freeze(); dc.DrawGeometry(null, Stem, path);
        for (int i = 0; i < 4; i++)
        {
            double t = .28 + i * .18, side = i % 2 == 0 ? 1 : -1;
            double px = x + sway * t + side * 5, py = y + length * t;
            dc.PushTransform(new RotateTransform(side * 38, px, py));
            dc.DrawEllipse(Leaf, null, new Point(px, py), 3.2, 7);
            dc.Pop();
        }
        dc.DrawEllipse(Petal, null, new Point(x + sway, y + length), 3.3, 4.6);
    }
}
