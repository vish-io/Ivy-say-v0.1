using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace IvySay;

// The Garden page's vine, drawn from the numbers the app actually has rather than a fixed picture.
//
// The rules come straight from the design: a 2 px stem with round ends, one branch per week, a
// leaf per hundred words, and the first flower at a thousand. So the drawing is a chart that
// happens to be a plant: three weekly branches and a crown, each branch's leaves in proportion to
// what was dictated that week, and the flower present only when the lifetime count has earned it.
//
// Hovering a branch says which week it is and how many words it holds. That is the whole
// interaction: the vine is a fact you can inspect, not a game you can lose.
public sealed class VineCanvas : FrameworkElement
{
    private readonly (string Caption, int Words)[] weeks = new (string, int)[3];
    private int lifetime;
    private int hovered = -1;

    // The drawing has a natural size -- the mock's 560x280 -- so a parent that centres it has
    // something to measure against instead of a zero-width element that never gets drawn.
    protected override Size MeasureOverride(Size availableSize)
    {
        double width = double.IsInfinity(availableSize.Width) ? 560 : Math.Min(560, availableSize.Width);
        double height = double.IsInfinity(availableSize.Height) ? 280 : Math.Min(280, availableSize.Height);
        return new Size(width, height);
    }

    public VineCanvas()
    {
        for (int i = 0; i < weeks.Length; i++) weeks[i] = ("This week", 0);
        MouseMove += (_, e) => SetHover(HitTestWeek(e.GetPosition(this)));
        MouseLeave += (_, _) => SetHover(-1);
    }

    // Values the drawing reads. Setting them repaints; nothing here animates on its own. One leaf
    // per hundred words, and a flower at every thousand.
    public void SetData(int lifetimeWords, (string Caption, int Words)[] weekly)
    {
        lifetime = Math.Max(0, lifetimeWords);
        for (int i = 0; i < weeks.Length; i++)
            weeks[i] = i < weekly.Length ? weekly[i] : ("Nothing yet", 0);
        InvalidateVisual();
    }

    // The words in the future-tense line under the vine: how far the next leaf is, and what the
    // next landmark is.
    public static string NextLeafLabel(int lifetimeWords)
    {
        int intoLeaf = lifetimeWords % 100;
        int next = intoLeaf == 0 && lifetimeWords > 0 ? 0 : 100 - intoLeaf;
        string leaf = next == 0 ? "New leaf now" : $"Next leaf in {next} {(next == 1 ? "word" : "words")}";
        return lifetimeWords >= 10000 ? $"{leaf} · Trellis grown" : $"{leaf} · Trellis at 10,000";
    }

    private int HitTestWeek(Point point)
    {
        for (int i = 0; i < weeks.Length; i++)
        {
            var (_, leaves) = BranchGeometry(i);
            foreach (var leaf in leaves) if (Distance(point, leaf) < 26) return i;
        }
        return -1;
    }

    private void SetHover(int index)
    {
        if (hovered == index) return;
        hovered = index;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (ActualWidth < 80 || ActualHeight < 80) return;

        // One coordinate space: the mock's 560x280, scaled to whatever room the card gives it and
        // pinned to the bottom so the stem always meets the ground line.
        double k = Math.Min(ActualWidth / 560d, ActualHeight / 280d);
        dc.PushTransform(new TranslateTransform((ActualWidth - 560 * k) / 2, ActualHeight - 280 * k));
        dc.PushTransform(new ScaleTransform(k, k));

        var leaf = Palette.Brush(Palette.Leaf);
        var stem = new Pen(leaf, 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        stem.Freeze();
        var ground = new Pen(Palette.Brush(Palette.Border), 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        ground.Freeze();

        dc.DrawLine(ground, new Point(160, 256), new Point(400, 256));

        var trunk = new StreamGeometry();
        using (var g = trunk.Open())
        {
            g.BeginFigure(new Point(280, 256), false, false);
            g.BezierTo(new Point(278, 210), new Point(270, 175), new Point(282, 135), true, false);
            g.BezierTo(new Point(292, 100), new Point(272, 65), new Point(286, 34), true, false);
        }
        trunk.Freeze();
        dc.DrawGeometry(null, stem, trunk);

        for (int week = 0; week < 3; week++) DrawBranch(dc, stem, leaf, week);

        // The flower is the thousand-word milestone, in amber because it is the one thing on this
        // page a person earned rather than looked at.
        // A flower at every thousand words: the one landmark a person can aim at from day one.
        if (lifetime >= 1000) DrawFlower(dc, new Point(314, 34));

        dc.Pop();
        dc.Pop();

        if (hovered >= 0) DrawCaption(dc);
    }

    // Each branch is a curve plus the leaves hanging off it. Leaf count is words/100 for that week,
    // capped by how many fit on the branch, so a heavy week looks heavier without inventing leaves.
    private void DrawBranch(DrawingContext dc, Pen stem, Brush leaf, int index)
    {
        var (branch, leaves) = BranchGeometry(index);
        var curve = new StreamGeometry();
        using (var g = curve.Open())
        {
            g.BeginFigure(branch[0], false, false);
            g.BezierTo(branch[1], branch[2], branch[3], true, false);
        }
        curve.Freeze();
        dc.DrawGeometry(null, hovered == index ? HighlightPen(stem) : stem, curve);
        int words = weeks[index].Words;
        int hung = Math.Clamp(words / 100, 0, leaves.Length);
        for (int i = 0; i < hung; i++)
        {
            var (basePoint, tip) = leaves[i];
            VineSprig.DrawLeaf(dc, leaf, basePoint, tip, 0.95 - i * 0.06);
        }
    }

    private static Pen HighlightPen(Pen stem)
    {
        var pen = new Pen(Palette.Brush(Palette.Primary), stem.Thickness + 1) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        return pen;
    }

    // One geometry per week, in the mock's coordinates: branch points plus where its leaves hang.
    private (Point[] Branch, (Point Base, Point Tip)[] Leaves) BranchGeometry(int index) => index switch
    {
        0 => (new[] { new Point(276, 205), new Point(240, 198), new Point(204, 180), new Point(174, 152) },
              new[] { (new Point(238, 194), new Point(246, 174)), (new Point(208, 178), new Point(190, 192)), (new Point(174, 152), new Point(182, 132)) }),
        1 => (new[] { new Point(280, 156), new Point(320, 146), new Point(360, 126), new Point(392, 96) },
              new[] { (new Point(318, 144), new Point(334, 128)), (new Point(352, 128), new Point(348, 146)), (new Point(376, 110), new Point(392, 96)), (new Point(392, 96), new Point(404, 110)) }),
        _ => (new[] { new Point(280, 102), new Point(254, 88), new Point(232, 68), new Point(218, 46) },
              new[] { (new Point(250, 82), new Point(246, 64)), (new Point(218, 46), new Point(224, 30)), (new Point(286, 34), new Point(292, 18)) }),
    };

    private static void DrawFlower(DrawingContext dc, Point center)
    {
        var petal = Palette.Brush(Palette.Background);
        var edge = new Pen(Palette.Brush(Palette.Leaf), 1.5);
        edge.Freeze();
        var heart = Palette.Brush(Palette.Primary);
        var offsets = new[] { new Point(0, -7), new Point(6.5, -2), new Point(4, 5.5), new Point(-4, 5.5), new Point(-6.5, -2) };
        foreach (var offset in offsets) dc.DrawEllipse(petal, edge, new Point(center.X + offset.X, center.Y + offset.Y), 4.5, 4.5);
        dc.DrawEllipse(heart, null, center, 3.5, 3.5);
    }

    // The hover caption: a raised chip near the branch, saying which week and how many words.
    private void DrawCaption(DrawingContext dc)
    {
        string text = $"{weeks[hovered].Caption} · {weeks[hovered].Words.ToString("N0", CultureInfo.CurrentCulture)} words";
        var formatted = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface("Segoe UI Variable Text, Segoe UI"), 12, Palette.Brush(Palette.Foreground),
            VisualTreeHelper.GetDpi(this).PixelsPerDip);
        double width = formatted.Width + 20, height = 26;
        double x = Math.Min(Math.Max(4, ActualWidth / 2 - width / 2), Math.Max(4, ActualWidth - width - 4));
        var surface = new Rect(x, 4, width, height);
        dc.DrawRoundedRectangle(Palette.Brush(Palette.Card), new Pen(Palette.Brush(Palette.Border), 1), surface, 6, 6);
        dc.DrawText(formatted, new Point(x + 10, 4 + (height - formatted.Height) / 2));
    }

    private static double Distance(Point point, (Point Base, Point Tip) leaf)
    {
        var mid = new Point((leaf.Base.X + leaf.Tip.X) / 2, (leaf.Base.Y + leaf.Tip.Y) / 2);
        return (point - mid).Length;
    }
}
