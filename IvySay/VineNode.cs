using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;

namespace IvySay;

// The Garden's vine: one node and one label per page, laid down the left of the content column.
//
// The mock draws the vine *inside* the scrolling column — a 120 px gutter beside each section,
// with a 2 px stem that runs only as far as the next node — rather than as a sidebar the page
// sits next to. That is the difference between a 960 px window with a full page and a window
// with one narrow column and an empty right half, so it is the shape this control implements.
//
// Every node is a clickable row with its label, and the label is never trimmed: the gutter is
// sized to the longest page name, and the node's own width is the whole row, so a 120 px gutter
// cannot silently become "Start h".
public sealed class VineNode : FrameworkElement
{
    private string label = "";
    private bool selected, first, last, hovered;

    public VineNode()
    {
        Cursor = AppCursors.Hand;
        SnapsToDevicePixels = true;
        // Focusable is on FrameworkElement; IsTabStop is a Control property, and this is not a
        // Control. The node is still reachable by Tab through KeyboardNavigation on the panel.
        Focusable = true;
    }

    public string Label
    {
        get => label;
        set { label = value ?? ""; InvalidateVisual(); AutomationName(); }
    }

    // The page this node stands for. The Garden uses it to answer "where am I".
    public int PageIndex { get; set; } = -1;

    public event EventHandler? Activated;

    public bool IsSelected
    {
        get => selected;
        set
        {
            if (selected == value) return;
            selected = value;
            InvalidateVisual();
        }
    }

    // The stem stops at the first and last node rather than running off the edge of the column,
    // so the vine reads as planted rather than cropped. The last node's stem is drawn short
    // because nothing follows it.
    public bool IsFirst { get => first; set { first = value; InvalidateVisual(); } }
    public bool IsLast { get => last; set { last = value; InvalidateVisual(); } }

    private void AutomationName() =>
        AutomationProperties.SetName(this, selected ? label + ", current page" : label);

    private const double StemX = 8, NodeTop = 13, LeafSize = 15;

    protected override Size MeasureOverride(Size available)
    {
        // Height is the row's whole business: the label and the node share one line, and the gap
        // below is the rhythm of the page, not of the control.
        double width = double.IsInfinity(available.Width) ? 120 : available.Width;
        return new Size(width, 26);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 4) return;

        // The stem: 40% opacity accent, as drawn, so it is present without competing with the
        // node it connects.
        var stem = new Pen(new SolidColorBrush(Color.FromArgb(0x66, Palette.Primary.R, Palette.Primary.G, Palette.Primary.B)), 2)
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        stem.Freeze();
        double top = first ? NodeTop : 0;
        // The stem runs past the bottom of this row into the next one; the parent stacks these
        // with no gap, which is what makes five separate controls read as one continuous vine.
        dc.DrawLine(stem, new Point(StemX, top), new Point(StemX, last ? NodeTop + 14 : h));

        var centre = new Point(StemX, NodeTop);
        if (selected)
        {
            // The current page is a filled leaf; every other page is a white ring. Shape first,
            // colour second, and the label beside it is bolder too.
            var leaf = LeafMeter.Leaf(new Point(StemX, NodeTop + LeafSize / 2), LeafSize);
            dc.DrawGeometry(Palette.Brush(Palette.Primary), null, leaf);
        }
        else
        {
            var ring = new Pen(Palette.Brush(hovered ? Palette.Input : Palette.Primary), 2);
            ring.Freeze();
            dc.DrawEllipse(Palette.Brush(Palette.Surface), ring, centre, 7, 7);
        }

        var typeface = new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI, Nirmala UI"), FontStyles.Normal,
            selected ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal);
        // FormattedText is measured against the real gutter, and the node grows to fit its label,
        // so a long page name widens the row instead of being cut off.
        var text = new FormattedText(label, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            typeface, 13, Palette.Brush(selected ? Palette.Primary : Palette.Foreground),
            VisualTreeHelper.GetDpi(this).PixelsPerDip);
        text.MaxTextWidth = Math.Max(20, w - 24);
        text.MaxLineCount = 1;
        text.Trimming = TextTrimming.None;
        dc.DrawText(text, new Point(24, NodeTop + 7 - text.Height / 2));
    }

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        hovered = true;
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (!hovered) return;
        hovered = false;
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        Activate();
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key is Key.Enter or Key.Space) { Activate(); e.Handled = true; }
    }

    private void Activate() => Activated?.Invoke(this, EventArgs.Empty);

    // Reported to a screen reader as one node of the vine, with the current one marked.
    protected override AutomationPeer OnCreateAutomationPeer() => new VineNodePeer(this);

    private sealed class VineNodePeer : FrameworkElementAutomationPeer
    {
        public VineNodePeer(VineNode owner) : base(owner) { }
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ListItem;
        protected override string GetClassNameCore() => nameof(VineNode);
        protected override bool IsControlElementCore() => true;
    }
}
