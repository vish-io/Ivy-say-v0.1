using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace IvySay;

// The Garden's left-hand vine: one stem with a node per page.
//
// A list of words would have been easier, but the vine is the navigation: the selected node's
// leaf is filled and its word goes bold, so "where am I" is answered by shape and weight as well
// as by colour. The stem runs through every node, including the gaps, which is what makes it read
// as one plant rather than five buttons.
public sealed class VineNav : FrameworkElement
{
    private readonly List<(string Label, int Index)> nodes = new();
    private int selected;
    private int hovered = -1;

    public event EventHandler<int>? Selected;

    private const double NodeHeight = 42, StemWidth = 2, LeafSize = 15, Inset = 14;

    public VineNav()
    {
        Cursor = AppCursors.Hand;
        SnapsToDevicePixels = true;
    }

    public IReadOnlyList<string> Labels => nodes.Select(n => n.Label).ToArray();
    public int SelectedIndex => selected;

    public void SetNodes(IEnumerable<string> labels)
    {
        nodes.Clear();
        int i = 0;
        foreach (string label in labels) nodes.Add((label, i++));
        InvalidateMeasure(); InvalidateVisual();
    }

    public void Select(int index, bool raise = true)
    {
        if (nodes.Count == 0) return;
        int next = Math.Clamp(index, 0, nodes.Count - 1);
        if (next == selected) return;
        selected = next;
        InvalidateVisual();
        if (raise) Selected?.Invoke(this, selected);
    }

    protected override Size MeasureOverride(Size available) =>
        new(Math.Min(180, double.IsInfinity(available.Width) ? 180 : available.Width), nodes.Count * NodeHeight + 8);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 4 || nodes.Count == 0) return;
        var stem = new Pen(Palette.Brush(Palette.Border), StemWidth) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        stem.Freeze();
        double x = Inset, first = NodeHeight / 2, last = (nodes.Count - 1) * NodeHeight + NodeHeight / 2;
        // One stem, drawn behind every node. It stops at the first and last node rather than
        // running off the edge, so the vine looks planted rather than cropped.
        dc.DrawLine(stem, new Point(x, first), new Point(x, last));

        var bold = new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        var plain = new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var ink = Palette.Brush(Palette.Foreground);
        var quiet = Palette.Brush(Palette.MutedForeground);
        var lime = Palette.Brush(Palette.Primary);
        var track = Palette.Brush(Palette.Background);

        for (int i = 0; i < nodes.Count; i++)
        {
            double cy = i * NodeHeight + NodeHeight / 2;
            bool isSelected = i == selected;
            // A filled node for the current page, an outlined one for the rest: the same "filled
            // versus outline" difference the Bud uses between a landed leaf and a growing one.
            var centre = new Point(x, cy);
            if (isSelected)
            {
                var geometry = LeafMeter.Leaf(new Point(x, cy + LeafSize / 2), LeafSize);
                dc.DrawGeometry(lime, null, geometry);
            }
            else
            {
                var ring = new Pen(Palette.Brush(i == hovered ? Palette.Input : Palette.Border), 1.4);
                ring.Freeze();
                dc.DrawEllipse(track, ring, centre, 3.5, 3.5);
            }
            var text = new FormattedText(nodes[i].Label, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                isSelected ? bold : plain, 14, isSelected ? ink : quiet, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(text, new Point(x + 16, cy - text.Height / 2));
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int hit = HitTest(e.GetPosition(this));
        if (hit == hovered) return;
        hovered = hit;
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (hovered == -1) return;
        hovered = -1;
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        int hit = HitTest(e.GetPosition(this));
        if (hit >= 0) { Select(hit); e.Handled = true; }
    }

    // The whole row is a target, not just the word: a 40 px row is easier to hit than 14 px text.
    private int HitTest(Point p)
    {
        int index = (int)(p.Y / NodeHeight);
        return index >= 0 && index < nodes.Count && p.X >= 0 && p.X <= ActualWidth ? index : -1;
    }
}
