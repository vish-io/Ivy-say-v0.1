using System.Windows;
using System.Windows.Media;

namespace IvySay;

// The brand mark and the two drawings that carry the vine metaphor. They are vector, not glyphs,
// for one reason: the mark appears at 20 px in a sidebar and 280 px in the Garden, and a font
// glyph that survives one of those sizes does not survive the other.

// The wordmark's leaf: a single leaf with its midrib, drawn in leaf green.
public sealed class IvyMark : FrameworkElement
{
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double side = Math.Min(ActualWidth, ActualHeight);
        if (side < 4) return;
        var leaf = Palette.Brush(Palette.Leaf);
        var fill = Palette.Brush(Color.FromArgb(0x28, Palette.Leaf.R, Palette.Leaf.G, Palette.Leaf.B));
        double k = side / 24d;
        dc.PushTransform(new TranslateTransform((ActualWidth - side) / 2, (ActualHeight - side) / 2));
        dc.PushTransform(new ScaleTransform(k, k));
        // The blade: a leaf shape from the stem at bottom-left to the tip at top-right.
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(new Point(5, 19), true, true);
            g.BezierTo(new Point(5, 10), new Point(9, 6), new Point(16, 6), true, false);
            g.BezierTo(new Point(16, 14), new Point(12, 18), new Point(5, 19), true, false);
        }
        geometry.Freeze();
        var pen = new Pen(leaf, 1.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        pen.Freeze();
        dc.DrawGeometry(fill, pen, geometry);
        // The midrib, so the mark reads as a leaf and not as a drop.
        dc.DrawLine(pen, new Point(6, 18), new Point(15, 7));
        dc.Pop();
        dc.Pop();
    }
}

// The sprig beside the greeting: a short arc with three leaves. It is a fact, not decoration, so
// its leaves change tone with the count rather than animating.
public sealed class VineSprig : FrameworkElement
{
    public static readonly DependencyProperty LeafCountProperty = DependencyProperty.Register(nameof(LeafCount), typeof(int), typeof(VineSprig), new FrameworkPropertyMetadata(12, FrameworkPropertyMetadataOptions.AffectsRender));
    public int LeafCount { get => (int)GetValue(LeafCountProperty); set => SetValue(LeafCountProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (ActualWidth < 8 || ActualHeight < 8) return;
        double k = Math.Min(ActualWidth / 44d, ActualHeight / 36d);
        dc.PushTransform(new TranslateTransform((ActualWidth - 44 * k) / 2, (ActualHeight - 36 * k) / 2));
        dc.PushTransform(new ScaleTransform(k, k));
        var leaf = Palette.Brush(Palette.Leaf);
        var stem = new Pen(leaf, 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        stem.Freeze();
        var curve = new StreamGeometry();
        using (var g = curve.Open())
        {
            g.BeginFigure(new Point(6, 31), false, false);
            g.BezierTo(new Point(14, 25), new Point(22, 18), new Point(34, 8), true, false);
        }
        curve.Freeze();
        dc.DrawGeometry(null, stem, curve);
        // Three leaves, each a little smaller than the last: growth, not a repeat.
        DrawLeaf(dc, leaf, new Point(15, 24), new Point(19, 13), 0.85);
        DrawLeaf(dc, leaf, new Point(23, 17), new Point(29, 24), 0.75);
        DrawLeaf(dc, leaf, new Point(32, 10), new Point(40, 5), 1.0);
        dc.Pop();
        dc.Pop();
    }

    // A leaf is two arcs between a base and a tip: one bulging either side of the midrib.
    internal static void DrawLeaf(DrawingContext dc, Brush brush, Point basePoint, Point tip, double opacity)
    {
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            var mid = new Point((basePoint.X + tip.X) / 2, (basePoint.Y + tip.Y) / 2);
            var normal = new Vector(tip.Y - basePoint.Y, basePoint.X - tip.X);
            normal.Normalize();
            double bulge = Math.Max(3, (tip - basePoint).Length * 0.34);
            var left = mid + normal * bulge;
            var right = mid - normal * bulge;
            g.BeginFigure(basePoint, true, true);
            g.QuadraticBezierTo(left, tip, true, false);
            g.QuadraticBezierTo(right, basePoint, true, false);
        }
        geometry.Freeze();
        dc.PushOpacity(opacity);
        dc.DrawGeometry(brush, null, geometry);
        dc.Pop();
    }
}

// The mic's live level: five bars, the same shape the pill's meter uses, in window colours. At rest
// it shows a quiet floor so the row never looks broken.
public sealed class LevelBars : FrameworkElement
{
    public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(nameof(Level), typeof(double), typeof(LevelBars), new FrameworkPropertyMetadata(0.2, FrameworkPropertyMetadataOptions.AffectsRender));
    public double Level { get => (double)GetValue(LevelProperty); set => SetValue(LevelProperty, Math.Clamp(value, 0, 1)); }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (ActualWidth < 10 || ActualHeight < 6) return;
        var live = Palette.Brush(Palette.Leaf);
        var quiet = Palette.Brush(Palette.Border);
        double level = Level <= 0 ? 0.18 : Level;
        double[] profile = { 0.45, 0.8, 0.6, 1.0, 0.35 };
        double barWidth = 4, gap = (ActualWidth - barWidth * 5) / 4;
        for (int i = 0; i < 5; i++)
        {
            double height = Math.Max(3, Math.Min(ActualHeight, ActualHeight * profile[i] * (0.35 + 0.65 * level)));
            dc.DrawRoundedRectangle(height > ActualHeight * 0.35 ? live : quiet, null,
                new Rect(i * (barWidth + gap), (ActualHeight - height) / 2, barWidth, height), 2, 2);
        }
    }
}
