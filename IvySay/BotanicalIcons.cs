using System.Windows;
using System.Windows.Media;

namespace IvySay;

// Adapted from Lucide's bird, leaf and flower-2 SVGs (ISC); original SVGs and license are
// shipped alongside the application. Coordinates remain 24x24 so artwork stays crisp.
internal static class BotanicalIcons
{
    private static readonly Geometry BirdBody = Parse("M 3.4,18 H 12 A 8,8 0 0 0 20,10 V 7 A 4,4 0 0 0 12.72,4.7 L 2,20 M 20,7 L 22,7.5 L 20,8 M 10,18 V 21 M 14,17.75 V 21");
    private static readonly Geometry BirdWing = Parse("M 7,18 A 6,6 0 0 0 10.84,7.39");
    private static readonly Geometry Leaf = Parse("M 11,20 A 10,10 0 0 0 21,10 A 25.9,25.9 0 0 0 19.96,2.719 A 1,1 0 0 0 18.205,2.394 C 15.833,5.5 13,5.5 9.8,6.1 A 7,7 0 0 0 11,20 M 2,21 A 5,5 0 0 1 4.911,16.456 C 7.613,15.212 8.351,15.24 11,13");
    private static readonly Geometry Flower = Parse("M 12,5 A 3,3 0 1 1 15,8 M 12,5 A 3,3 0 1 0 9,8 M 12,5 V 6 M 9,8 A 3,3 0 1 0 12,11 M 9,8 H 10 M 15,8 A 3,3 0 1 1 12,11 M 15,8 H 14 M 12,11 V 10 M 12,10 V 22 M 12,22 C 16.2,22 19,20.333 19,17 C 14.8,17 12,18.667 12,22 M 12,22 C 7.8,22 5,20.333 5,17 C 9.2,17 12,18.667 12,22");
    private static Geometry Parse(string path) { var g = Geometry.Parse(path); g.Freeze(); return g; }
    private static Pen Outline(Brush color) { var p = new Pen(color, 1.45) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }; p.Freeze(); return p; }

    internal static void DrawBird(DrawingContext dc, Point origin, double size, double wingAngle, Brush color)
    {
        var p = Outline(color);
        dc.PushTransform(new TranslateTransform(origin.X, origin.Y));
        dc.PushTransform(new ScaleTransform(size / 24, size / 24));
        dc.DrawGeometry(null, p, BirdBody);
        dc.DrawEllipse(color, null, new Point(16, 7), .8, .8);
        dc.PushTransform(new RotateTransform(wingAngle, 7, 18));
        dc.DrawGeometry(null, p, BirdWing);
        dc.Pop(); dc.Pop(); dc.Pop();
    }
    internal static void DrawLeaf(DrawingContext dc, Point origin, double size, Brush color) => DrawIcon(dc, origin, size, color, Leaf);
    internal static void DrawFlower(DrawingContext dc, Point origin, double size, Brush color) => DrawIcon(dc, origin, size, color, Flower);
    private static void DrawIcon(DrawingContext dc, Point origin, double size, Brush color, Geometry geometry)
    {
        dc.PushTransform(new TranslateTransform(origin.X, origin.Y));
        dc.PushTransform(new ScaleTransform(size / 24, size / 24));
        dc.DrawGeometry(null, Outline(color), geometry);
        dc.Pop(); dc.Pop();
    }
}
