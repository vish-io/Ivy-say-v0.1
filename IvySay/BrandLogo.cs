using System.Windows;
using System.Windows.Media;
using System.Xml.Linq;

namespace IvySay;

// Render the paths in the embedded SVG directly as WPF vector geometry, with no raster scaling.
// The asset deliberately uses only a 512-square viewBox and solid-colour path elements.
internal static class BrandLogo
{
    private static readonly DrawingGroup Logo = Load();

    private static DrawingGroup Load()
    {
        var uri = new Uri("/IvySay;component/Assets/Brand/IvySayLogo.svg", UriKind.Relative);
        using var stream = Application.GetResourceStream(uri)?.Stream
            ?? throw new InvalidOperationException("The Ivy Say logo resource is missing.");
        var svg = XDocument.Load(stream);
        XNamespace ns = "http://www.w3.org/2000/svg";
        var drawing = new DrawingGroup();
        foreach (var path in svg.Root!.Elements(ns + "path"))
        {
            var brush = (Brush)new BrushConverter().ConvertFromInvariantString((string)path.Attribute("fill")!)!;
            var geometry = Geometry.Parse((string)path.Attribute("d")!);
            drawing.Children.Add(new GeometryDrawing(brush, null, geometry));
        }
        drawing.Freeze();
        return drawing;
    }

    public static void Draw(DrawingContext dc, double width, double height)
    {
        double side = Math.Min(width, height);
        if (side < 2) return;
        double x = (width - side) / 2, y = (height - side) / 2;
        dc.PushTransform(new TranslateTransform(x, y));
        dc.PushTransform(new ScaleTransform(side / 512, side / 512));
        dc.DrawDrawing(Logo);
        dc.Pop();
        dc.Pop();
    }
}
