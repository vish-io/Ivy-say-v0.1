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
    private long words, previousWords, previousInsects;
    private double lastFrame = -1, phase, revealAt, insectRevealAt;
    private double butterflyVisitPhase = Random.Shared.NextDouble() * Math.Tau;
    private static readonly Brush Paper = new LinearGradientBrush(Color.FromRgb(250, 249, 244), Color.FromRgb(241, 245, 235), new Point(0, 0), new Point(1, 1));
    private static readonly Brush GreenMist = Glow(Color.FromArgb(105, 192, 211, 178));
    private static readonly Brush LavenderMist = Glow(Color.FromArgb(62, 202, 181, 218));
    private static readonly Brush Pollen = new SolidColorBrush(Color.FromArgb(100, 211, 184, 126));
    private static readonly Brush RevealGlow = Glow(Color.FromArgb(100, 229, 211, 176));
    private static readonly Brush DriftingPetal = new SolidColorBrush(Color.FromArgb(105, 166, 130, 181));
    private static readonly Brush TextMist = MakeTextMist();
    private static Brush MakeTextMist()
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(210, 250, 249, 244), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(140, 250, 249, 244), .32));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 250, 249, 244), .68));
        brush.Freeze(); return brush;
    }
    private static readonly ImageSource Blossom = Load("blossom.png");
    private static readonly ImageSource Sprig = Load("sprig.png");
    private static readonly ImageSource Petals = Load("petals.png");
    private static readonly ImageSource Foliage = Load("foliage.png");
    private static readonly ImageSource Wisteria = Load("wisteria.png");
    private static readonly ImageSource Butterfly = Load("butterfly.png");
    private static Brush Glow(Color color)
    {
        var brush = new RadialGradientBrush(color, Color.FromArgb(0, color.R, color.G, color.B));
        brush.Freeze(); return brush;
    }
    private static ImageSource Load(string name) => new BitmapImage(new Uri("pack://application:,,,/IvySay;component/Assets/Garden/" + name, UriKind.Absolute));

    public GardenBreeze()
    {
        Loaded += (_, _) => { SystemParameters.StaticPropertyChanged += PreferencesChanged; UpdateMotion(); };
        Unloaded += (_, _) => { SystemParameters.StaticPropertyChanged -= PreferencesChanged; StopMotion(); };
        IsVisibleChanged += (_, _) =>
        {
            // A new visit starts at a different point along each butterfly's flight.
            // The plants and earned milestones remain exactly where they were.
            if (IsVisible) butterflyVisitPhase = (butterflyVisitPhase + 2.399963229728653) % Math.Tau;
            UpdateMotion();
        };
    }
    internal void SetWords(long value)
    {
        value = Math.Max(0, value);
        if (hasWords && value == words) return;
        // Keep an in-flight reveal alive across frequent word-count updates. A decrease
        // settles immediately; a new threshold starts a fresh sequence only when needed.
        if (!hasWords || value < words || !rendering) previousWords = value;
        else if (GardenGrowth.Unlocked(value) > GardenGrowth.Unlocked(words))
        {
            if (GardenGrowth.Unlocked(previousWords) == GardenGrowth.Unlocked(words)) previousWords = words;
            revealAt = clock.Elapsed.TotalSeconds;
        }
        long insectCount = GardenGrowth.InsectCount(value);
        if (!hasWords || value < words || !rendering) previousInsects = insectCount;
        else if (insectCount > GardenGrowth.InsectCount(words))
        {
            // The most recent 48 are visible; a larger jump should not delay the reveal
            // of the newest visitors for hours.
            previousInsects = Math.Max(previousInsects, insectCount - GardenGrowth.MaxVisibleInsects);
            insectRevealAt = clock.Elapsed.TotalSeconds;
        }
        words = value; hasWords = true;
        InvalidateVisual();
    }
    private void PreferencesChanged(object? sender, PropertyChangedEventArgs e) => UpdateMotion();
    private void UpdateMotion()
    {
        if (!IsLoaded || !IsVisible || !Lively.MotionAllowed)
        { StopMotion(); phase = 0; previousWords = words; previousInsects = GardenGrowth.InsectCount(words); InvalidateVisual(); return; }
        if (rendering) return;
        rendering = true; clock.Restart(); lastFrame = -1; previousWords = words; previousInsects = GardenGrowth.InsectCount(words);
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
        // Pace the whole scene to the compositor. The old 30 fps cap alternated two- and
        // three-frame gaps on a 60 Hz display, which is visible on the butterflies even though the
        // foliage moves slowly. The scene already has a fixed rendering budget, so 60 fps costs
        // one bounded paint per presented frame and no more.
        if (now - lastFrame < MotionSpec.FrameSeconds) return;
        lastFrame = now; phase = now;
        int pending = GardenGrowth.Unlocked(words) - GardenGrowth.Unlocked(previousWords);
        if (pending > 0 && now - revealAt >= GardenMotion.RevealSeconds + (pending - 1) * GardenMotion.StaggerSeconds)
            previousWords = words;
        long pendingInsects = GardenGrowth.InsectCount(words) - previousInsects;
        if (pendingInsects > 0 && now - insectRevealAt >= GardenMotion.RevealSeconds + (pendingInsects - 1) * GardenMotion.StaggerSeconds)
            previousInsects = GardenGrowth.InsectCount(words);
        InvalidateVisual();
    }
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (SystemParameters.HighContrast) return;
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
        dc.DrawRectangle(Paper, null, new Rect(0, 0, w, h));
        // Atmospheric washes and overlapping, connected foliage form the garden's home.
        // The foundation is decorative; the individual foreground additions below are earned.
        double unit = Math.Min(w, h);
        double breath = Math.Sin(phase * .16);
        dc.DrawEllipse(GreenMist, null, new Point(w * .91 + breath * 5, h * .71), w * (.40 + breath * .008), h * .62);
        dc.DrawEllipse(LavenderMist, null, new Point(w * .72 - breath * 6, h * .16), w * .35, h * (.35 + breath * .008));
        dc.DrawEllipse(GreenMist, null, new Point(w * .36, h * 1.03), w * .48, h * .28);
        DrawLayer(dc, Foliage, w * 1.01, h * .67, unit * .72, -8 + Math.Sin(phase * .25), .48, false);
        DrawLayer(dc, Foliage, w * .79, h * 1.08, unit * .62, -58 + Math.Sin(phase * .3), .43, true);
        DrawLayer(dc, Foliage, w * .99, h * .12, unit * .37, 154 + Math.Sin(phase * .32), .24, true);
        int index = 0, fresh = 0;
        foreach (var item in GardenGrowth.Milestones)
        {
            if (item.Words > words) break;
            double reveal = 1;
            if (item.Words > previousWords && rendering)
                reveal = GardenMotion.Reveal(phase - revealAt, fresh++);
            if (reveal > 0)
            {
                double x = w * item.X, y = h * item.Y;
                double sway = Math.Sin(phase * (.35 + index % 3 * .07) + index * 1.7) * (item.Kind == GardenKind.Butterfly ? 1 : 2.2);
                if (reveal < 1 && item.Kind != GardenKind.Butterfly)
                {
                    dc.PushOpacity(Math.Sin(reveal * Math.PI) * .65);
                    dc.DrawEllipse(RevealGlow, null, new Point(x, y), unit * item.Size * .55, unit * item.Size * .55);
                    dc.Pop();
                }
                dc.PushOpacity(reveal);
                dc.PushTransform(new RotateTransform(item.Angle + sway, x, y));
                switch (item.Kind)
                {
                    case GardenKind.Vine: DrawPicture(dc, Foliage, x, y, unit * item.Size, reveal, index % 2 == 0); break;
                    case GardenKind.Wisteria: DrawPicture(dc, Wisteria, x, y, unit * item.Size, reveal, index % 2 == 0); break;
                    case GardenKind.Flower: DrawPicture(dc, index % 3 == 0 ? Petals : Blossom, x, y, unit * item.Size, reveal, index % 2 == 0); break;
                    case GardenKind.Sprig: DrawPicture(dc, Sprig, x, y, unit * item.Size, reveal, index % 2 == 0); break;
                    case GardenKind.Butterfly:
                        var flight = GardenMotion.ButterflyPose(butterflyVisitPhase, index, phase);
                        double butterflyX = Math.Clamp(x + w * flight.X, w * .40, w * .96);
                        double butterflyY = Math.Clamp(y + h * flight.Y, h * .08, h * .92);
                        DrawButterfly(dc, butterflyX, butterflyY, unit * item.Size, flight.WingTime);
                        break;
                }
                dc.Pop(); dc.Pop();
            }
            index++;
        }
        DrawInsects(dc, w, h, unit);
        if (words >= 425) DrawPollen(dc, w, h, phase);
        if (words >= 1445) DrawDriftingPetals(dc, w, h, phase);
        // Keep the left-hand copy readable as the garden becomes denser.
        dc.DrawRectangle(TextMist, null, new Rect(0, 0, w, h));
        dc.Pop();
    }
    // Stable positions and a fixed rendering budget keep the scene gentle and responsive.
    // New insects enter softly; each identity is derived only from its milestone number.
    private void DrawInsects(DrawingContext dc, double w, double h, double unit)
    {
        long first = GardenGrowth.FirstVisibleInsect(words);
        int count = GardenGrowth.VisibleInsectCount(words);
        for (int i = 0; i < count; i++)
        {
            long id = first + i;
            double seedX = Fraction(id, 0x9E3779B9u), seedY = Fraction(id, 0x85EBCA6Bu);
            double size = Math.Clamp(unit * (.018 + Fraction(id, 0xC2B2AE35u) * .012), 6, 16);
            double t = phase * .32 + (id % 997) * .73;
            double x = w * (.52 + .43 * seedX) + Math.Sin(t) * size * .45;
            double y = h * (.20 + .67 * seedY) + Math.Sin(t * .7) * size * .28;
            double reveal = 1;
            if (rendering && id >= previousInsects)
                reveal = GardenMotion.Reveal(phase - insectRevealAt, (int)Math.Min(id - previousInsects, GardenGrowth.MaxVisibleInsects));
            if (reveal <= 0) continue;
            dc.PushOpacity(.82 * reveal);
            dc.PushTransform(new TranslateTransform(x, y));
            dc.PushTransform(new RotateTransform((id % 2 == 0 ? -1 : 1) * (8 + Math.Sin(t) * 5)));
            DrawInsect(dc, size, (int)(id % 3));
            dc.Pop(); dc.Pop(); dc.Pop();
        }
    }
    private static double Fraction(long id, uint salt)
    {
        // Integer mixing stays deterministic across sessions and does not touch user data.
        uint x = unchecked((uint)id + salt);
        x ^= x >> 16; x = unchecked(x * 0x7FEB352Du); x ^= x >> 15;
        x = unchecked(x * 0x846CA68Bu); x ^= x >> 16;
        return x / (double)uint.MaxValue;
    }
    private static readonly Brush InsectInk = new SolidColorBrush(Color.FromRgb(80, 69, 63));
    private static readonly Brush Ladybird = new SolidColorBrush(Color.FromRgb(175, 94, 85));
    private static readonly Brush BeeGold = new SolidColorBrush(Color.FromRgb(202, 161, 93));
    private static readonly Brush Sage = new SolidColorBrush(Color.FromRgb(117, 146, 123));
    private static readonly Brush Wing = new SolidColorBrush(Color.FromArgb(175, 236, 231, 219));
    private static void DrawInsect(DrawingContext dc, double size, int kind)
    {
        // Painted, understated shapes: ladybird, bee and little sage beetle.
        var fine = new Pen(InsectInk, Math.Max(.45, size * .055));
        for (int side = -1; side <= 1; side += 2)
        {
            dc.DrawLine(fine, new Point(side * size * .12, -size * .24), new Point(side * size * .26, -size * .40));
            for (int leg = -1; leg <= 1; leg++)
                dc.DrawLine(fine, new Point(side * size * .15, leg * size * .13), new Point(side * size * .30, leg * size * .17));
        }
        if (kind == 1)
        {
            dc.DrawEllipse(Wing, null, new Point(-size * .22, -size * .05), size * .18, size * .27);
            dc.DrawEllipse(Wing, null, new Point(size * .22, -size * .05), size * .18, size * .27);
        }
        dc.DrawEllipse(kind == 0 ? Ladybird : kind == 1 ? BeeGold : Sage, null, new Point(0, 0), size * .20, size * .30);
        dc.DrawEllipse(InsectInk, null, new Point(0, -size * .27), size * .12, size * .10);
        if (kind == 0)
        {
            dc.DrawLine(fine, new Point(0, -size * .19), new Point(0, size * .26));
            for (int side = -1; side <= 1; side += 2)
                for (int row = -1; row <= 1; row += 2)
                    dc.DrawEllipse(InsectInk, null, new Point(side * size * .095, row * size * .115), size * .032, size * .032);
        }
        else if (kind == 1)
        {
            dc.DrawLine(new Pen(InsectInk, size * .065), new Point(-size * .17, -size * .07), new Point(size * .17, -size * .07));
            dc.DrawLine(new Pen(InsectInk, size * .065), new Point(-size * .16, size * .09), new Point(size * .16, size * .09));
        }
        else dc.DrawLine(fine, new Point(0, -size * .20), new Point(0, size * .25));
    }
    private static void DrawDriftingPetals(DrawingContext dc, double w, double h, double time)
    {
        // A small, bounded number of petals moves with the canopy, without covering the copy.
        for (int i = 0; i < 6; i++)
        {
            double travel = (time * .022 + i * .17) % 1;
            double x = w * (.63 + i * .055) + Math.Sin(time * .45 + i * 2) * 12;
            double y = h * (.12 + travel * .63);
            dc.PushOpacity(GardenMotion.ParticleOpacity(travel));
            dc.PushTransform(new RotateTransform(time * 14 + i * 41, x, y));
            dc.DrawEllipse(DriftingPetal, null, new Point(x, y), 2.2, 4);
            dc.Pop(); dc.Pop();
        }
    }
    private static void DrawPollen(DrawingContext dc, double w, double h, double time)
    {
        for (int i = 0; i < 9; i++)
        {
            double travel = (time * .012 + i * .113) % 1;
            double x = w * (.52 + (i % 5) * .10) + Math.Sin(time * .32 + i) * 8;
            double y = h * (.78 - travel * .62);
            dc.PushOpacity(GardenMotion.ParticleOpacity(travel) * (.55 + .45 * Math.Sin(time * .7 + i) * Math.Sin(time * .7 + i)));
            dc.DrawEllipse(Pollen, null, new Point(x, y), 1.3 + i % 2 * .5, 1.3 + i % 2 * .5);
            dc.Pop();
        }
    }
    private static void DrawLayer(DrawingContext dc, ImageSource image, double x, double y, double size, double angle, double opacity, bool flip)
    {
        dc.PushOpacity(opacity);
        dc.PushTransform(new RotateTransform(angle, x, y));
        DrawPicture(dc, image, x, y, size, 1, flip);
        dc.Pop(); dc.Pop();
    }
    private static void DrawPicture(DrawingContext dc, ImageSource image, double x, double y, double size, double reveal, bool flip)
    {
        double height = size * (image.Height / image.Width);
        dc.PushTransform(new ScaleTransform(flip ? -reveal : reveal, reveal, x, y));
        dc.DrawImage(image, new Rect(x - size / 2, y - height / 2, size, height));
        dc.Pop();
    }
    private static void DrawButterfly(DrawingContext dc, double x, double y, double size, double time)
    {
        // Each painted half folds around the center as the insect drifts in a slow figure-eight.
        x += Math.Sin(time * .37) * size * .55;
        y += Math.Sin(time * .74) * size * .20;
        double wing = .62 + .38 * Math.Abs(Math.Sin(time * 2.2));
        double height = size * Butterfly.Height / Butterfly.Width;
        var imageRect = new Rect(x - size / 2, y - height / 2, size, height);
        dc.PushTransform(new RotateTransform(Math.Sin(time * .8) * 8, x, y));
        dc.PushTransform(new ScaleTransform(wing, 1, x, y));
        dc.PushClip(new RectangleGeometry(new Rect(x - size / 2, y - height / 2, size / 2, height)));
        dc.DrawImage(Butterfly, imageRect);
        dc.Pop(); dc.Pop();
        dc.PushTransform(new ScaleTransform(.96 * wing + .04, 1, x, y));
        dc.PushClip(new RectangleGeometry(new Rect(x, y - height / 2, size / 2, height)));
        dc.DrawImage(Butterfly, imageRect);
        dc.Pop(); dc.Pop(); dc.Pop();
    }
}
