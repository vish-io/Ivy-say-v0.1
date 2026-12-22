using System.Windows;
using System.Windows.Media;

namespace IvySay;

// The brand mark and the two drawings that carry the vine metaphor. They are vector, not glyphs,
// for one reason: the mark appears at 20 px in a sidebar and 280 px in the Garden, and a font
// glyph that survives one of those sizes does not survive the other.

// The logo: two green leaves and an amber one, the same three shapes as
// Assets/Brand/ivy-say-logo.svg, on a 100 x 100 grid.
public sealed class IvyMark : FrameworkElement
{
    private static readonly Geometry TopLeaf = Shape(
        "M31.96 46.77C30.83 46.68 29.16 46.18 28.41 45.73C28.3 45.66 28.14 45.57 28.05 45.54C27.9 45.47 27.34 45.12 26.75 44.71C26.3 44.4 25.72 43.88 25.08 43.22C22.04 40.07 20.63 35.53 21.1 30.45C21.31 28.27 21.71 26.57 22.61 24.15C22.9 23.37 23.7 21.73 24.2 20.91C24.36 20.64 24.56 20.3 24.65 20.15C24.74 19.99 24.94 19.68 25.1 19.45C25.26 19.22 25.48 18.89 25.59 18.73C26.88 16.84 29.31 14.28 31.34 12.67C32.42 11.8 34.39 10.44 35.21 9.99C35.31 9.94 35.62 9.77 35.89 9.62C36.43 9.31 37.71 8.65 38.13 8.47C38.28 8.4 38.59 8.27 38.83 8.17C39.06 8.07 39.33 7.96 39.43 7.91C40.46 7.47 41.78 7.02 43.16 6.65C43.6 6.54 44.13 6.41 44.32 6.37C44.52 6.33 44.97 6.24 45.33 6.16C45.69 6.09 46.04 6.03 46.11 6.03C46.18 6.03 46.5 5.99 46.81 5.94C48.44 5.69 51.11 5.59 53.17 5.71C54.91 5.8 55.55 5.85 56.57 5.93C57.14 5.98 57.9 6.04 58.26 6.07C58.61 6.1 59.14 6.14 59.42 6.16C62.45 6.41 64.72 6.39 67.07 6.09C68.7 5.89 70.39 5.52 71.45 5.13C71.71 5.03 72.08 4.9 72.27 4.83C72.62 4.71 74.24 3.92 74.37 3.81C74.4 3.77 74.63 3.61 74.88 3.44C75.92 2.74 76.61 2.06 77.2 1.16C77.57 0.6 77.61 0.68 77.63 2.21C77.66 3.51 77.6 4.66 77.46 5.64C77.34 6.47 77.06 7.89 76.94 8.25C76.91 8.35 76.87 8.5 76.86 8.58C76.81 8.86 76.47 9.9 76.23 10.51C75.75 11.73 74.91 13.46 74.43 14.21C74.35 14.34 74.17 14.63 74.02 14.87C73.74 15.32 73.56 15.58 73.05 16.23C71.56 18.14 69.98 19.45 67.95 20.47C67.22 20.83 66.89 20.97 66.38 21.13C66.27 21.16 66.09 21.22 65.97 21.25C65.38 21.45 64.7 21.64 64.4 21.7C62.36 22.12 60.97 22.15 58.03 21.82C56.57 21.65 56.2 21.63 54.72 21.65C52.79 21.68 51.94 21.8 50.45 22.27C48.78 22.8 47.71 23.36 46.07 24.57C45.34 25.12 43.84 26.75 43.25 27.64C42.93 28.13 42.44 29.02 42.28 29.4C42.22 29.54 42.16 29.67 42.15 29.7C42.05 29.83 41.73 30.71 41.39 31.8C41.19 32.42 41 33.28 40.85 34.27C40.8 34.59 40.72 35.04 40.69 35.26C40.63 35.63 40.55 36.43 40.44 37.91C40.29 39.98 39.91 41.38 39.1 42.93C38.43 44.21 37.2 45.43 35.91 46.07C34.78 46.64 33.38 46.89 31.96 46.77Z");
    private static readonly Geometry StemLeaf = Shape(
        "M64.11 96.85C63.6 96.74 63.19 96.46 61.99 95.4C60.74 94.3 59.57 93.38 58.39 92.58C57.81 92.18 57.21 91.77 57.04 91.66C56.88 91.55 56.65 91.39 56.53 91.31C56.41 91.24 56.26 91.12 56.19 91.05C55.79 90.69 53.55 89.51 51.8 88.75C51.05 88.42 50.1 87.97 49.71 87.76C49.31 87.54 48.73 87.24 48.41 87.1C47.68 86.77 47.38 86.63 47.15 86.53C46.99 86.45 46.21 86.11 45.6 85.85C45.07 85.62 44.03 85.23 43.29 84.98C43.19 84.94 42.91 84.84 42.66 84.75C41.76 84.43 39.79 83.78 38.76 83.48C38.61 83.43 38.23 83.31 37.91 83.21C36.69 82.84 36.21 82.7 34.5 82.26C34.2 82.19 33.86 82.1 33.73 82.06C33.47 81.98 32.78 81.81 32.16 81.65C31.92 81.59 31.48 81.47 31.2 81.39C30.91 81.3 30.41 81.16 30.08 81.07C29.74 80.98 29.3 80.86 29.09 80.8C28.5 80.62 28.2 80.53 27.83 80.42C27.32 80.27 25.99 79.81 25.62 79.66C25.44 79.59 25.12 79.46 24.89 79.37C23.54 78.85 20.82 77.52 19.69 76.83C19.54 76.74 19.29 76.59 19.13 76.5C18.23 75.97 16.51 74.73 15.32 73.77C14.41 73.03 14.14 72.79 13.19 71.85C10.73 69.44 9.15 67.36 7.49 64.39C7.18 63.83 6.19 61.73 6.09 61.42C6.06 61.32 5.96 61.05 5.87 60.81C5.7 60.38 5.44 59.61 5.36 59.33C5.34 59.25 5.23 58.86 5.11 58.48C4.88 57.68 4.73 57.07 4.59 56.33C4.54 56.04 4.47 55.72 4.45 55.61C4.43 55.5 4.36 55.05 4.3 54.62C4.2 53.88 4.17 53.64 4.05 52.15C3.93 50.81 4.05 47.88 4.29 45.96C4.54 44.03 4.73 43.1 5.25 41.36C5.34 41.07 5.42 40.76 5.44 40.69C5.51 40.41 5.82 39.46 5.96 39.1C6.04 38.89 6.17 38.55 6.24 38.36C6.55 37.52 7.71 35.08 8.19 34.25C8.9 33.03 9.18 32.61 9.92 31.63C10.68 30.63 11.12 30.1 11.77 29.4C12.89 28.19 14.49 26.84 14.71 26.92C14.8 26.95 14.78 27.44 14.66 28.12C14.37 29.81 14.25 31.85 14.32 33.76C14.38 35.37 14.48 36.24 14.78 37.77C14.97 38.74 15.05 39.07 15.47 40.46C15.89 41.86 17.25 44.68 17.95 45.58C18.04 45.7 18.19 45.9 18.28 46.03C18.36 46.15 18.49 46.33 18.57 46.43C19.54 47.66 19.65 47.79 20.68 48.81C21.3 49.43 22.02 50.08 22.68 50.61C23.1 50.95 23.2 51.02 24 51.59C24.29 51.8 24.72 52.11 24.95 52.27C25.18 52.44 25.53 52.68 25.73 52.8C25.92 52.93 26.3 53.18 26.56 53.36C26.83 53.55 27.32 53.88 27.66 54.1C27.99 54.33 28.33 54.56 28.42 54.62C28.5 54.69 28.84 54.93 29.16 55.16C31.34 56.74 33.12 58.71 34.22 60.78C34.65 61.58 34.73 61.76 34.98 62.46C35.42 63.69 35.53 64.06 35.98 66.06C36.24 67.23 36.58 68.45 36.78 69C36.85 69.18 36.94 69.42 36.99 69.55C37.1 69.88 37.59 70.95 37.77 71.28C38.33 72.31 38.51 72.61 38.99 73.26C40.66 75.49 42.58 77.32 45.54 79.46C45.83 79.68 46.22 79.96 46.39 80.09C46.7 80.32 47.73 81.02 48.18 81.32C48.32 81.41 48.72 81.68 49.09 81.93C49.45 82.17 49.9 82.47 50.08 82.58C50.26 82.69 50.72 82.98 51.11 83.24C51.5 83.49 51.89 83.74 51.97 83.79C52.06 83.85 52.47 84.11 52.89 84.39C53.31 84.66 53.84 84.99 54.06 85.12C54.51 85.39 54.94 85.74 54.94 85.83C54.94 85.95 60.87 89.89 61.06 89.89C61.19 89.89 61.51 90.03 61.69 90.17C61.93 90.34 62.74 90.99 63.15 91.33C63.36 91.5 63.67 91.76 63.84 91.9C65.85 93.51 66.44 94.42 66.18 95.45C65.95 96.37 64.96 97.03 64.11 96.85Z");
    private static readonly Geometry VoiceLeaf = Shape(
        "M29.95 99C29.59 98.92 29.19 98.56 28.99 98.12C28.87 97.85 28.89 97.2 29.03 96.89C29.23 96.45 29.75 96.02 30.73 95.5C31.8 94.93 34.51 93.59 35.12 93.32C35.43 93.19 35.37 93.22 36.45 92.72C36.88 92.51 37.33 92.31 37.45 92.27C37.56 92.22 37.78 92.12 37.93 92.05C38.07 91.97 38.29 91.87 38.41 91.83C39.38 91.44 39.61 91.35 39.91 91.24C40.1 91.17 40.42 91.04 40.63 90.95C41.63 90.54 43.22 89.95 44.41 89.55C45.03 89.35 45.72 89.12 45.94 89.04C46.16 88.96 46.46 88.86 46.61 88.81C47.63 88.51 49.29 87.95 49.91 87.69C50.8 87.32 52.43 86.73 53.12 86.53C57.6 85.21 59.04 84.59 60.46 83.39C61.21 82.77 61.88 81.83 62.03 81.21C62.05 81.08 62.1 80.94 62.12 80.89C62.15 80.83 62.16 80.6 62.15 80.35C62.11 79.31 61.4 78.49 59.87 77.71C57.53 76.53 56.72 75.39 56.65 73.24C56.57 70.6 57.58 68.81 59.88 67.51C61.52 66.58 63.88 66.38 66.03 66.99C66.26 67.06 66.47 67.12 66.49 67.14C66.52 67.16 66.62 67.2 66.71 67.23C67.45 67.46 68.81 68.33 69.54 69.02C69.93 69.39 70.61 70.19 70.71 70.38C70.75 70.46 70.83 70.59 70.89 70.66C71.16 71.03 71.63 72.07 71.79 72.63C72.29 74.44 72.23 75.98 71.59 78.11C71.47 78.51 71.48 78.56 71.72 78.52C72.1 78.46 73.81 77.39 74.6 76.72C76.65 74.96 77.7 72.84 77.76 70.32C77.84 67.21 76.94 64.84 74.7 62.27C74.05 61.53 73.49 61.04 71.67 59.65C70.7 58.91 70.46 58.71 69.95 58.25C68.88 57.31 67.53 55.67 66.86 54.52C66.71 54.25 66.52 53.93 66.45 53.8C66.12 53.25 65.66 52.17 65.4 51.37C64.88 49.81 64.66 48.5 64.53 46.4C64.38 43.85 65 40.32 66.06 37.62C66.12 37.48 66.18 37.31 66.2 37.24C66.22 37.17 66.28 37.03 66.33 36.93C67.19 35.08 67.42 34.61 67.63 34.23C67.76 33.98 67.9 33.72 67.94 33.64C67.98 33.57 68.11 33.36 68.24 33.17C68.51 32.77 68.67 32.52 68.99 31.98C69.13 31.75 69.31 31.48 69.39 31.37C70.04 30.5 70.24 30.25 70.44 30.01C70.57 29.86 70.8 29.59 70.94 29.4C72.03 27.98 73.75 26.32 75.47 25.04C77.48 23.55 79.88 22.46 81.81 22.16C82.77 22.01 83.02 21.99 84.12 22.01C85.2 22.03 85.27 22.04 85.82 22.17C86.7 22.39 87.89 22.87 88.08 23.08C88.19 23.21 88.15 23.26 87.5 23.75C85.37 25.37 84.33 26.79 83.8 28.78C83.53 29.8 83.51 29.95 83.49 31.13C83.46 32.42 83.55 33.05 83.88 33.98C84.39 35.43 85 36.16 87.14 37.88C88.26 38.8 88.7 39.22 89.78 40.45C90.39 41.13 90.71 41.51 90.81 41.68C90.86 41.75 91.01 41.95 91.15 42.12C91.28 42.29 91.45 42.53 91.53 42.64C91.6 42.76 91.74 42.97 91.84 43.12C91.94 43.26 92.11 43.54 92.22 43.73C92.33 43.91 92.53 44.24 92.66 44.45C93.06 45.1 93.87 46.76 94.22 47.64C94.65 48.75 95.04 49.9 95.14 50.36C95.16 50.47 95.25 50.86 95.34 51.23C95.43 51.6 95.53 52.07 95.57 52.27C95.76 53.4 95.81 53.72 95.86 54.29C95.89 54.63 95.93 55.11 95.96 55.34C96.02 56.01 96.05 58.6 96 59.38C95.72 63.4 94.81 67.03 93.25 70.33C92.89 71.08 92.35 72.15 92.1 72.59C91.17 74.23 89.26 76.76 88.01 78C85.9 80.09 84.33 81.37 82.28 82.67C82.18 82.73 81.9 82.91 81.66 83.06C80.36 83.89 78.21 84.97 76.68 85.56C76.38 85.67 76.08 85.79 76 85.83C75.93 85.86 75.79 85.91 75.69 85.94C75.59 85.97 75.45 86.03 75.38 86.07C75.07 86.23 72.61 87.02 71.9 87.2C71.81 87.22 71.53 87.29 71.27 87.37C71.01 87.44 70.4 87.6 69.92 87.71C69.44 87.82 68.96 87.94 68.85 87.97C68.53 88.04 68.09 88.14 67.72 88.21C66.88 88.39 65.88 88.6 65.57 88.68C65.39 88.72 65.14 88.77 65.03 88.79C64.92 88.81 64.74 88.84 64.63 88.86C64.52 88.88 64.15 88.95 63.82 89.01C61.98 89.35 61.17 89.51 60.59 89.64C60.23 89.73 59.71 89.84 59.42 89.89C59.14 89.94 58.53 90.08 58.08 90.18C57.62 90.29 56.79 90.47 56.24 90.58C55.14 90.8 52.71 91.36 51.77 91.61C48.76 92.42 48.06 92.61 47.51 92.77C47.16 92.87 46.8 92.98 46.7 93.01C46.53 93.07 45.24 93.47 44.39 93.73C44.18 93.8 43.72 93.95 43.36 94.07C43 94.2 42.66 94.31 42.6 94.32C42.54 94.34 42.2 94.46 41.84 94.59C41.48 94.72 40.96 94.91 40.69 95C39.74 95.33 38.51 95.8 38.08 95.99C37.92 96.07 37.7 96.15 37.61 96.18C37.51 96.2 37.3 96.28 37.15 96.35C36.99 96.43 36.85 96.49 36.84 96.49C36.82 96.49 36.62 96.57 36.39 96.66C36.16 96.76 35.79 96.91 35.57 97C35.35 97.08 34.92 97.26 34.63 97.39C34.33 97.52 33.8 97.74 33.44 97.89C32.5 98.28 32.04 98.47 31.58 98.67C30.76 99.04 30.46 99.1 29.95 99Z");

    private static Geometry Shape(string data)
    {
        var geometry = Geometry.Parse(data);
        geometry.Freeze();
        return geometry;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double side = Math.Min(ActualWidth, ActualHeight);
        if (side < 4) return;
        var green = Palette.Brush(Palette.LogoGreen);
        double k = side / 100d;
        dc.PushTransform(new TranslateTransform((ActualWidth - side) / 2, (ActualHeight - side) / 2));
        dc.PushTransform(new ScaleTransform(k, k));
        dc.DrawGeometry(green, null, TopLeaf);
        dc.DrawGeometry(green, null, StemLeaf);
        // Last, so the amber stem crosses over the green one.
        dc.DrawGeometry(Palette.Brush(Palette.LogoAmber), null, VoiceLeaf);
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
