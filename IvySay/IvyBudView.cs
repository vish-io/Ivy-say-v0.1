using System.Windows;
using System.Windows.Media;
using System.Diagnostics;
using System.ComponentModel;

namespace IvySay;

// The Bud and its vine, drawn as a function of state and time.
//
// This is the product's one signature mark. It sits beside the cursor, sizes itself to what is
// actually happening, and never lies about it:
//
//   Rest  (a seed)   idle, ready, nothing recording
//   Grow  (a tendril) listening, length follows the real microphone level
//   Stem  (straight) working, a plain upright stem with no sway
//   Leaf  (curled)   the text landed; the tip curls over and a leaf fills
//   Knot  (a loop)   something went wrong
//
// Two rules shaped the drawing. The shape must be unmistakable without colour, so each state
// differs in *form* and each is paired with a word in the Bud's own pill. And nothing here may
// ever block the text being written, so the vine is drawn inside a small rounded backing that
// sits above the caret rather than over it.
//
// Everything is one geometry built from the same parametric spine, so there is no way for the
// stem and its leaves to disagree about where the stem is. Animation is a single value, Growth
// (0..1), plus a time term for sway; with motion disabled both are frozen and states swap
// instantly, which is what reduced-motion means here.
public sealed class IvyBudView : FrameworkElement
{
    public enum BudState { Rest, Grow, Stem, Leaf, Knot }

    // 0 = seed, 1 = fully grown. The caller eases this; the view never invents motion of its own
    // except the gentle sway, which never changes length.
    public static readonly DependencyProperty GrowthProperty = DependencyProperty.Register(
        nameof(Growth), typeof(double), typeof(IvyBudView),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Growth { get => (double)GetValue(GrowthProperty); set => SetValue(GrowthProperty, Math.Clamp(value, 0, 1)); }

    private readonly Stopwatch clock = new();
    private bool subscribed;
    private double lastFrame = -1;
    private double stateSince;
    private double phase;
    // The microphone level arrives at 30 Hz. Drawing that value directly made the tendril grow in
    // visible steps, so the view keeps its own display value and approaches each new measurement
    // on the compositor clock. At rest, or with motion disabled, it is the real level.
    private double displayLevel;

    public IvyBudView()
    {
        Loaded += (_, _) => { SystemParameters.StaticPropertyChanged += MotionPreferenceChanged; UpdateMotion(); };
        Unloaded += (_, _) => { SystemParameters.StaticPropertyChanged -= MotionPreferenceChanged; StopMotion(); };
        IsVisibleChanged += (_, _) => UpdateMotion();
    }
    private void MotionPreferenceChanged(object? sender, PropertyChangedEventArgs e) => UpdateMotion();
    private void UpdateMotion()
    {
        if (!IsLoaded || !IsVisible || !Lively.MotionAllowed)
        {
            StopMotion(); phase = 0; displayLevel = level; InvalidateVisual(); return;
        }
        if (subscribed) return;
        subscribed = true; clock.Restart(); lastFrame = -1; stateSince = 0; displayLevel = level;
        CompositionTarget.Rendering += Animate;
    }
    private void StopMotion()
    {
        if (subscribed) CompositionTarget.Rendering -= Animate;
        subscribed = false; clock.Stop();
    }
    private void Animate(object? sender, EventArgs e)
    {
        double now = clock.Elapsed.TotalSeconds;
        // The Bud is the product's signature mark: 20 fps made its sway visibly step against the
        // rest of the interface. Pace it to the same 60 Hz floor as every other drawn surface.
        if (now - lastFrame < MotionSpec.FrameSeconds) return;
        double dt = lastFrame < 0 ? 0 : Math.Min(now - lastFrame, .1);
        lastFrame = now; phase = now;
        if (dt > 0) displayLevel += (level - displayLevel) * (1 - Math.Exp(-dt / 0.09));
        InvalidateVisual();
    }

    private BudState state = BudState.Rest;
    public BudState State
    {
        get => state;
        set { if (state == value) return; state = value; stateSince = clock.Elapsed.TotalSeconds; InvalidateVisual(); }
    }

    // Real microphone level, 0..1. Only the Grow state uses it, and only to decide how much of
    // the available room the tendril fills: this is a level meter, not a voice detector.
    private double level;
    public double Level
    {
        get => level;
        set
        {
            double next = Math.Clamp(value, 0, 1);
            if (Math.Abs(next - level) < .0001) return;
            level = next;
            // With motion disabled there is no frame callback to notice the new measurement, so a
            // level-driven vine has to redraw from the setter itself.
            if (!subscribed) InvalidateVisual();
        }
    }

    // Sway phase in radians, advanced by the window's own timer while motion is allowed. Kept as
    // a property rather than read from the clock so a test can pin an exact frame.
    public double Sway { get; set; }

    // Colour is passed in, not looked up, so the same view can be drawn on the dark Bud surface
    // and in the window's own palette without a second copy of the shape. The default is the Moss
    // accent because every Bud in the app sits on the dark Bud surface; a window that draws one
    // on Paper passes its own brush.
    public Brush Stem { get; set; } = new SolidColorBrush(Palette.BudAccent);

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w = ActualWidth, h = ActualHeight;
        if (w <= 2 || h <= 2) return;
        // The supplied mark stays consistent with the tray and window branding. The state
        // glyph remains separate, so progress and error states still differ in shape.
        BrandLogo.Draw(dc, w, h, backing: true);
        double badgeSide = Math.Min(w, h) * 0.43;
        double badgeX = (w - Math.Min(w, h)) / 2 + Math.Min(w, h) - badgeSide;
        double badgeY = (h - Math.Min(w, h)) / 2 + Math.Min(w, h) - badgeSide;
        dc.DrawEllipse(Brushes.Black, null, new Point(badgeX + badgeSide / 2, badgeY + badgeSide / 2), badgeSide / 2, badgeSide / 2);
        dc.PushTransform(new TranslateTransform(badgeX, badgeY));
        dc.PushTransform(new ScaleTransform(badgeSide / w, badgeSide / h));
        var pen = new Pen(Stem, 1.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        pen.Freeze();
        double growth = Math.Clamp(Growth, 0, 1);
        bool moving = subscribed && Lively.MotionAllowed;
        double age = moving ? Math.Max(0, phase - stateSince) : 1;
        // State remains legible at every frame; a short arrival and an almost imperceptible sway
        // are decorative, while the actual mic level and state continue to come from the caller.
        double opacity = moving ? 0.72 + 0.28 * Math.Min(1, age / 0.22) : 1;
        dc.PushOpacity(opacity);
        double angle = moving ? Math.Sin(phase * (state == BudState.Stem ? 2 : 1.1)) * (state == BudState.Knot ? .7 : 1.7) : 0;
        dc.PushTransform(new RotateTransform(angle, w / 2, h - 3));
        switch (state)
        {
            case BudState.Rest: DrawSeed(dc, w, h, pen); break;
            case BudState.Grow: DrawTendril(dc, w, h, growth, moving ? displayLevel : level, pen); break;
            case BudState.Stem: DrawStem(dc, w, h, pen); break;
            case BudState.Leaf: DrawLeaf(dc, w, h, pen); break;
            case BudState.Knot: DrawKnot(dc, w, h, pen); break;
        }
        dc.Pop(); dc.Pop(); // state motion
        dc.Pop(); dc.Pop(); // badge positioning
    }

    // Rest: a closed seed. A short vertical with a filled oval head, sitting on the baseline.
    // It reads as "here, waiting" rather than as a recording light.
    private void DrawSeed(DrawingContext dc, double w, double h, Pen pen)
    {
        double cx = w / 2, baseY = h - 3;
        var stem = new StreamGeometry();
        using (var g = stem.Open())
        {
            g.BeginFigure(new Point(cx, baseY), false, false);
            g.LineTo(new Point(cx, baseY - h * 0.34), true, false);
        }
        stem.Freeze();
        dc.DrawGeometry(null, pen, stem);
        double r = Math.Min(w * 0.16, 2.6);
        dc.DrawEllipse(Stem, null, new Point(cx, baseY - h * 0.34 - r * 0.8), r, r * 1.25);
    }

    // Grow: the vine. Length is driven by the real level, so a quiet room shows a short stem and
    // a loud one a long one. The two leaves are placed proportionally along whatever spine exists,
    // so they can never float off the end.
    private void DrawTendril(DrawingContext dc, double w, double h, double growth, double levelForFrame, Pen pen)
    {
        double cx = w / 2, baseY = h - 3;
        double room = h - 8;
        // The floor keeps a live, breathing mark even in a silent room: 0.22 of the room.
        double reach = room * (0.22 + 0.78 * Math.Max(growth, levelForFrame));
        double sway = Math.Sin(Sway + (subscribed ? phase * 1.3 : 0)) * Math.Min(2.2, reach * 0.10);
        var spine = new Point[5];
        for (int i = 0; i < spine.Length; i++)
        {
            double t = i / (double)(spine.Length - 1);
            // A gentle S: the tip leans, the base does not. The base must stay put or the whole
            // mark appears to slide around inside its backing.
            spine[i] = new Point(cx + sway * t * t, baseY - reach * t);
        }
        var curve = new StreamGeometry();
        using (var g = curve.Open())
        {
            g.BeginFigure(spine[0], false, false);
            g.BezierTo(Mid(spine[1], spine[2], 0.2), Mid(spine[2], spine[3], 0.2), spine[4], true, false);
        }
        curve.Freeze();
        dc.DrawGeometry(null, pen, curve);
        // Leaves, sized by how far the vine has actually got, never larger than the room.
        DrawSideLeaf(dc, spine[2], -1, Math.Min(reach * 0.42, w * 0.42));
        if (reach > room * 0.55) DrawSideLeaf(dc, spine[3], 1, Math.Min(reach * 0.30, w * 0.36));
        // The tip is a bud while it is still growing.
        double tipR = Math.Min(w * 0.08, 1.9);
        dc.DrawEllipse(Stem, null, spine[4], tipR, tipR * 1.2);
    }

    // Stem: working. Straight, vertical, no sway, with one leaf. Its stillness is the signal:
    // the vine has stopped growing because the words are already in.
    private void DrawStem(DrawingContext dc, double w, double h, Pen pen)
    {
        double cx = w / 2, baseY = h - 3, top = baseY - (h - 8) * 0.92;
        dc.DrawLine(pen, new Point(cx, baseY), new Point(cx, top));
        DrawSideLeaf(dc, new Point(cx, baseY - (baseY - top) * 0.45), -1, Math.Min(w * 0.34, 5));
        double tipR = Math.Min(w * 0.07, 1.6);
        dc.DrawEllipse(Stem, null, new Point(cx, top), tipR, tipR);
    }

    // Leaf: the result landed. The tip curls over itself into a leaf, which is the visual
    // difference between "done" and "still working" without needing the word beside it.
    private void DrawLeaf(DrawingContext dc, double w, double h, Pen pen)
    {
        double cx = w / 2, baseY = h - 3, top = baseY - (h - 8) * 0.80;
        dc.DrawLine(pen, new Point(cx, baseY), new Point(cx, top));
        // The curl: a quadratic that leaves the stem upward and sweeps back over it.
        var curl = new StreamGeometry();
        using (var g = curl.Open())
        {
            g.BeginFigure(new Point(cx, top), false, false);
            g.QuadraticBezierTo(new Point(cx + w * 0.30, top - h * 0.06), new Point(cx + w * 0.26, top + h * 0.10), true, false);
        }
        curl.Freeze();
        dc.DrawGeometry(null, pen, curl);
        // A filled leaf, hung on the final part of the curl so it is unmistakably part of the vine.
        var leaf = LeafGeometry(new Point(cx + w * 0.24, top + h * 0.09), w * 0.20, h * 0.16, -0.6);
        dc.DrawGeometry(Stem, pen, leaf);
    }

    // Knot: an error. A closed loop is the one shape that never appears in the healthy states,
    // so a failure is recognisable at a glance and survives a colour-blind palette.
    private void DrawKnot(DrawingContext dc, double w, double h, Pen pen)
    {
        double cx = w / 2, cy = h / 2;
        double r = Math.Min(w, h) * 0.26;
        dc.DrawEllipse(null, pen, new Point(cx, cy), r, r);
        // A single diagonal across the loop: the second half of the cue, in shape rather than hue.
        dc.DrawLine(pen, new Point(cx - r * 0.6, cy + r * 0.6), new Point(cx + r * 0.6, cy - r * 0.6));
    }

    private void DrawSideLeaf(DrawingContext dc, Point at, int direction, double size)
    {
        var leaf = LeafGeometry(at, size, size * 0.62, direction < 0 ? -0.7 : 0.7);
        dc.DrawGeometry(Stem, null, leaf);
    }

    // One leaf shape, used everywhere: two quadratics meeting at a point, tilted. Building it in
    // one place is why the leaves always lean the same way relative to their stem.
    private static Geometry LeafGeometry(Point at, double length, double width, double tilt)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            var tip = new Point(at.X + Math.Cos(tilt) * length * 1.7, at.Y + Math.Sin(tilt) * length * 0.5 - length * 1.2);
            var side = new Point(at.X + Math.Cos(tilt) * length * 0.9 - width * 0.9, at.Y + Math.Sin(tilt) * length * 0.3 - length * 0.35);
            c.BeginFigure(at, true, true);
            c.QuadraticBezierTo(side, tip, true, false);
            c.QuadraticBezierTo(new Point(at.X + width * 0.7, at.Y - length * 0.35), at, true, false);
        }
        g.Freeze();
        return g;
    }

    private static Point Mid(Point a, Point b, double t) => new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
}
