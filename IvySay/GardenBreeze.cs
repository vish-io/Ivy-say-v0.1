using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IvySay;

// A layered garden, not a single image. Milestones are deterministic and use the existing
// local word counter. Rendering is bounded, independent of the number of dictated words.
public sealed class GardenBreeze : FrameworkElement
{
    private readonly Stopwatch clock = new();
    private bool rendering, hasWords;
    private long words, previousWords;
    private double lastFrame = -1, phase, revealAt;
    private static readonly Brush Paper = new SolidColorBrush(Color.FromRgb(250, 248, 244));
    private static readonly Brush Ground = new SolidColorBrush(Color.FromArgb(80, 195, 212, 184));
    private static readonly Brush Leaf = new SolidColorBrush(Color.FromArgb(175, 106, 149, 102));
    private static readonly Brush LightLeaf = new SolidColorBrush(Color.FromArgb(150, 155, 184, 141));
    private static readonly Brush Purple = new SolidColorBrush(Color.FromArgb(190, 135, 105, 164));
    private static readonly Brush Pink = new SolidColorBrush(Color.FromArgb(160, 195, 143, 174));
    private static readonly Brush ButterflyBody = new SolidColorBrush(Color.FromRgb(85, 70, 92));
    private static readonly Pen Stem = new(new SolidColorBrush(Color.FromArgb(160, 92, 126, 87)), 1.4);
    private static readonly Pen Trellis = new(new SolidColorBrush(Color.FromArgb(85, 155, 153, 128)), 1.3);
    private static readonly ImageSource Blossom = Load("blossom.png");
    private static readonly ImageSource Sprig = Load("sprig.png");
    private static readonly ImageSource Petals = Load("petals.png");
    private static ImageSource Load(string name) => new BitmapImage(new Uri("pack://application:,,,/IvySay;component/Assets/Garden/" + name, UriKind.Absolute));

    public GardenBreeze()
    {
        Loaded += (_, _) => { SystemParameters.StaticPropertyChanged += PreferencesChanged; UpdateMotion(); };
        Unloaded += (_, _) => { SystemParameters.StaticPropertyChanged -= PreferencesChanged; StopMotion(); };
        IsVisibleChanged += (_, _) => UpdateMotion();
    }
    internal void SetWords(long value)
    {
        value = Math.Max(0, value);
        if (hasWords && value == words) return;
        previousWords = hasWords && value > words && rendering ? words : value;
        words = value; hasWords = true; revealAt = clock.Elapsed.TotalSeconds;
        InvalidateVisual();
    }
    private void PreferencesChanged(object? sender, PropertyChangedEventArgs e) => UpdateMotion();
    private void UpdateMotion()
    {
        if (!IsLoaded || !IsVisible || !SystemParameters.ClientAreaAnimation || SystemParameters.HighContrast)
        { StopMotion(); phase = 0; previousWords = words; InvalidateVisual(); return; }
        if (rendering) return;
        rendering = true; clock.Restart(); lastFrame = -1; previousWords = words;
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
        if (SystemParameters.HighContrast) return;
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
        dc.DrawRectangle(Paper, null, new Rect(0, 0, w, h));
        // An airy trellis and a few starter leaves are the garden's permanent frame.
        double unit = Math.Min(w, h);
        double spacing = Math.Max(38, unit * .11);
        for (double x = 0; x <= w; x += spacing) dc.DrawLine(Trellis, new Point(x, 0), new Point(x, h));
        for (double y = 0; y <= h; y += spacing) dc.DrawLine(Trellis, new Point(0, y), new Point(w, y));
        dc.DrawEllipse(Ground, null, new Point(w * .12, h * 1.05), w * .32, h * .18);
        dc.DrawEllipse(Ground, null, new Point(w * .91, h * 1.06), w * .31, h * .2);
        DrawVine(dc, w * .035, -5, h * .46, 1, phase);
        DrawVine(dc, w * .96, -5, h * .40, -1, phase + 1.8);
        int index = 0, fresh = 0;
        foreach (var item in GardenGrowth.Milestones)
        {
            if (item.Words > words) break;
            double reveal = 1;
            if (item.Words > previousWords && rendering)
                reveal = Math.Clamp((phase - revealAt - fresh++ * .18) / .7, 0, 1);
            if (reveal > 0)
            {
                double x = w * item.X, y = h * item.Y;
                double sway = Math.Sin(phase * .55 + index * 1.7) * 2.5;
                dc.PushOpacity(reveal);
                dc.PushTransform(new RotateTransform(item.Angle + sway, x, y));
                switch (item.Kind)
                {
                    case GardenKind.Vine: DrawVine(dc, x, y, unit * .23 * item.Size, index % 2 == 0 ? 1 : -1, phase + index); break;
                    case GardenKind.Flower: DrawPicture(dc, index % 3 == 0 ? Petals : Blossom, x, y, unit * item.Size, reveal); break;
                    case GardenKind.Sprig: DrawPicture(dc, Sprig, x, y, unit * item.Size, reveal); break;
                    case GardenKind.Butterfly: DrawButterfly(dc, x, y, unit * item.Size, phase + index * 2); break;
                }
                dc.Pop(); dc.Pop();
            }
            index++;
        }
        dc.Pop();
    }
    private static void DrawPicture(DrawingContext dc, ImageSource image, double x, double y, double size, double reveal)
    {
        // Rise into place from the stem, instead of appearing as a rectangular image.
        double height = size * (image.Height / image.Width);
        dc.PushTransform(new ScaleTransform(reveal, reveal, x, y));
        dc.DrawImage(image, new Rect(x - size / 2, y - height / 2, size, height));
        dc.Pop();
    }
    private static void DrawVine(DrawingContext dc, double x, double y, double length, int direction, double time)
    {
        double sway = Math.Sin(time * .5) * 3;
        var path = new StreamGeometry();
        using (var g = path.Open())
        {
            g.BeginFigure(new Point(x, y), false, false);
            g.BezierTo(new Point(x + direction * 16, y + length * .3), new Point(x - direction * 9 + sway, y + length * .7), new Point(x + sway, y + length), true, false);
        }
        path.Freeze(); dc.DrawGeometry(null, Stem, path);
        for (int i = 0; i < 6; i++)
        {
            double t = .2 + i * .14, side = i % 2 == 0 ? 1 : -1;
            double px = x + sway * t + side * 6, py = y + length * t;
            dc.PushTransform(new RotateTransform(side * 40, px, py));
            dc.DrawEllipse(i % 3 == 0 ? LightLeaf : Leaf, null, new Point(px, py), Math.Max(3, length * .032), Math.Max(6, length * .065));
            dc.Pop();
        }
    }
    private static void DrawButterfly(DrawingContext dc, double x, double y, double size, double time)
    {
        // Each butterfly follows a small independent path and opens/closes its wings.
        x += Math.Sin(time * .37) * size * .7;
        y += Math.Cos(time * .51) * size * .35;
        double wing = .55 + .45 * Math.Abs(Math.Sin(time * 3));
        dc.PushTransform(new RotateTransform(Math.Sin(time * .8) * 9, x, y));
        dc.DrawEllipse(Purple, null, new Point(x - size * .23 * wing, y - size * .12), size * .23 * wing, size * .25);
        dc.DrawEllipse(Pink, null, new Point(x - size * .19 * wing, y + size * .14), size * .16 * wing, size * .17);
        dc.DrawEllipse(Purple, null, new Point(x + size * .23 * wing, y - size * .12), size * .23 * wing, size * .25);
        dc.DrawEllipse(Pink, null, new Point(x + size * .19 * wing, y + size * .14), size * .16 * wing, size * .17);
        dc.DrawEllipse(ButterflyBody, null, new Point(x, y), Math.Max(1, size * .035), size * .23);
        dc.Pop();
    }
}
