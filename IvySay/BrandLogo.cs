using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IvySay;

// The artwork is embedded once and reused by each in-app brand surface.
internal static class BrandLogo
{
    private static readonly BitmapImage Image = Load();

    private static BitmapImage Load()
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.UriSource = new Uri("pack://application:,,,/IvySay;component/Assets/Brand/IvySayLogo.png", UriKind.Absolute);
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.EndInit();
        image.Freeze();
        return image;
    }

    public static void Draw(DrawingContext dc, double width, double height, bool backing)
    {
        double side = Math.Min(width, height);
        if (side < 2) return;
        double x = (width - side) / 2, y = (height - side) / 2;
        if (backing)
            dc.DrawEllipse(Brushes.White, null, new Point(x + side / 2, y + side / 2), side / 2, side / 2);
        dc.DrawImage(Image, new Rect(x, y, side, side));
    }
}
