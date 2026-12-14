using System.Windows;
using System.Windows.Media;

namespace IvySay;

// A row of leaves, filled in proportion to a number: five leaves for five days, or a season's
// worth for a lifetime. It exists because a bar chart of words is a spreadsheet and a row of
// leaves is a garden; the number is always printed beside it, so the leaves are never the only
// way to read the value.
public sealed class LeafMeter : FrameworkElement
{
    // 0..1, clamped. The caller decides what it is a fraction of.
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(LeafMeter),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, Math.Clamp(value, 0, 1)); }

    // How many leaves stand for "full". Five matches the week; a season can use a dozen.
    public static readonly DependencyProperty CountProperty = DependencyProperty.Register(
        nameof(Count), typeof(int), typeof(LeafMeter),
        new FrameworkPropertyMetadata(5, FrameworkPropertyMetadataOptions.AffectsRender));

    public int Count { get => (int)GetValue(CountProperty); set => SetValue(CountProperty, Math.Clamp(value, 1, 24)); }

    // Per-leaf fills, if the caller knows each one (a day with no dictation is empty even when
    // the week overall is busy). Null falls back to the single Value.
    public IReadOnlyList<double>? Levels { get; set; }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 4 || h <= 4) return;
        int count = Count;
        double gap = 4, size = Math.Min(h, (w - gap * (count - 1)) / count);
        if (size <= 2) return;
        var emptyPen = new Pen(Palette.Brush(Palette.Border), 1); emptyPen.Freeze();
        var full = Palette.Brush(Palette.Primary);
        var partial = Palette.Brush(Palette.Input);
        for (int i = 0; i < count; i++)
        {
            double level = Levels != null && i < Levels.Count ? Math.Clamp(Levels[i], 0, 1) : Math.Clamp(Value, 0, 1);
            // Every leaf has the same outline whether it is empty or full: the row must not change
            // width when a day is added, and an empty day must still be visible as a shape.
            var geometry = Leaf(new Point(i * (size + gap) + size / 2, h - 2), size);
            dc.DrawGeometry(level > 0.66 ? full : level > 0 ? partial : null, emptyPen, geometry);
        }
    }

    // One leaf: two arcs meeting at a point, tip up. The same construction the Bud uses, so the
    // Garden and the pill are unmistakably the same plant.
    internal static Geometry Leaf(Point at, double size)
    {
        double w = size * 0.62, h = size;
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(at.X, at.Y), true, true);
            c.QuadraticBezierTo(new Point(at.X - w, at.Y - h * 0.35), new Point(at.X, at.Y - h), true, false);
            c.QuadraticBezierTo(new Point(at.X + w, at.Y - h * 0.35), new Point(at.X, at.Y), true, false);
        }
        g.Freeze();
        return g;
    }
}
