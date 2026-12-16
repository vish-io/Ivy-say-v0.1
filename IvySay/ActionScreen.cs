using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using Forms = System.Windows.Forms;

namespace IvySay;

internal static class ActionScreen
{
    // Capture the virtual desktop in memory only. Windows may omit protected surfaces;
    // no redaction or filtering of other visible windows is promised.
    internal static byte[] MarkClick(byte[] png, VisualClick click)
    {
        if (!click.HasPoint) return png;
        using var input = new MemoryStream(png);
        using var image = new Bitmap(input);
        var (x, y) = VisualActionPolicy.Point(click, 0, 0, image.Width, image.Height);
        using (var graphics = Graphics.FromImage(image))
        using (var pen = new Pen(Color.Red, Math.Max(3, image.Width / 500f)))
        {
            int radius = Math.Max(16, image.Width / 100);
            graphics.DrawEllipse(pen, x - radius, y - radius, radius * 2, radius * 2);
            graphics.DrawLine(pen, x - radius * 2, y, x + radius * 2, y);
            graphics.DrawLine(pen, x, y - radius * 2, x, y + radius * 2);
            if (click.Kind == "drag_and_drop")
            {
                var end = VisualActionPolicy.Point(click with { X = click.EndX, Y = click.EndY }, 0, 0, image.Width, image.Height);
                graphics.DrawLine(pen, x, y, end.X, end.Y);
                graphics.DrawEllipse(pen, end.X - radius, end.Y - radius, radius * 2, radius * 2);
            }
        }
        using var output = new MemoryStream(); image.Save(output, ImageFormat.Png); return output.ToArray();
    }
    // Crop from the original unmodified desktop capture, then annotate a 4x4 grid.
    // Labels are data for a bounded choice; the original full screen is sent separately.
    internal static byte[] MakeRegionGrid(byte[] png, VisualRegionGrid.Region region)
    {
        if (!region.Valid) throw new ArgumentOutOfRangeException(nameof(region));
        using var input = new MemoryStream(png);
        using var image = new Bitmap(input);
        int left = (int)((long)region.Left * image.Width / 1000), top = (int)((long)region.Top * image.Height / 1000);
        int right = (int)((long)region.Right * image.Width / 1000), bottom = (int)((long)region.Bottom * image.Height / 1000);
        if (right - left < 4 || bottom - top < 4) throw new InvalidOperationException("The visual region is too small.");
        const int width = 1024, height = 768;
        using var outputImage = new Bitmap(width, height);
        using (var g = Graphics.FromImage(outputImage))
        using (var pen = new Pen(Color.Red, 2))
        using (var background = new SolidBrush(Color.FromArgb(210, Color.Black)))
        using (var foreground = new SolidBrush(Color.White))
        using (var font = new Font(FontFamily.GenericSansSerif, 15, FontStyle.Bold))
        {
            g.DrawImage(image, new Rectangle(0, 0, width, height), new Rectangle(left, top, right - left, bottom - top), GraphicsUnit.Pixel);
            for (int row = 0; row < 4; row++) for (int col = 0; col < 4; col++)
            {
                int x = col * width / 4, y = row * height / 4;
                g.DrawRectangle(pen, x, y, width / 4 - 1, height / 4 - 1);
                g.FillRectangle(background, x + 3, y + 3, 34, 27);
                g.DrawString((row * 4 + col + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), font, foreground, x + 3, y + 3);
            }
        }
        using var output = new MemoryStream(); outputImage.Save(output, ImageFormat.Png);
        if (output.Length > 12_000_000) throw new InvalidOperationException("The visual region is too large.");
        return output.ToArray();
    }
    internal static byte[] MarkAccessibleControl(byte[] png, System.Windows.Rect rect, System.Drawing.Rectangle desktop)
    {
        if (rect.IsEmpty || double.IsNaN(rect.X) || double.IsNaN(rect.Y) || double.IsInfinity(rect.X) || double.IsInfinity(rect.Y) || rect.Width <= 0 || rect.Height <= 0)
            throw new InvalidOperationException("The accessible control has no visible bounds.");
        double x = rect.X + rect.Width / 2, y = rect.Y + rect.Height / 2;
        if (x < desktop.Left || x >= desktop.Right || y < desktop.Top || y >= desktop.Bottom)
            throw new InvalidOperationException("The accessible control is outside the desktop.");
        using var input = new MemoryStream(png);
        using var image = new Bitmap(input);
        if (image.Width != desktop.Width || image.Height != desktop.Height) throw new InvalidOperationException("Desktop dimensions changed.");
        using (var graphics = Graphics.FromImage(image))
        using (var pen = new Pen(Color.Red, Math.Max(3, image.Width / 500f)))
        {
            float left = (float)Math.Max(0, rect.Left - desktop.Left), top = (float)Math.Max(0, rect.Top - desktop.Top);
            float right = (float)Math.Min(image.Width - 1, rect.Right - desktop.Left), bottom = (float)Math.Min(image.Height - 1, rect.Bottom - desktop.Top);
            if (right <= left || bottom <= top) throw new InvalidOperationException("The accessible control is not visible on the desktop.");
            graphics.DrawRectangle(pen, left, top, right - left, bottom - top);
        }
        using var output = new MemoryStream(); image.Save(output, ImageFormat.Png); return output.ToArray();
    }
    // Compare a small sampled patch around each actionable point, not the whole desktop.
    // This ignores unrelated animation while still catching substantial target changes.
    internal static bool TargetChanged(byte[] before, byte[] after, System.Drawing.Rectangle desktop, params (int X, int Y)[] points)
    {
        if (points.Length == 0 || points.Any(p => p.X < desktop.Left || p.X >= desktop.Right || p.Y < desktop.Top || p.Y >= desktop.Bottom)) return true;
        using var aStream = new MemoryStream(before);
        using var bStream = new MemoryStream(after);
        using var a = new Bitmap(aStream);
        using var b = new Bitmap(bStream);
        if (a.Width != desktop.Width || a.Height != desktop.Height || b.Width != desktop.Width || b.Height != desktop.Height) return true;
        foreach (var point in points)
        {
            int x = point.X - desktop.Left, y = point.Y - desktop.Top;
            var first = new List<byte>(); var second = new List<byte>();
            for (int dy = -32; dy <= 32; dy += 4)
                for (int dx = -32; dx <= 32; dx += 4)
                {
                    int px = x + dx, py = y + dy;
                    if (px < 0 || px >= a.Width || py < 0 || py >= a.Height) continue;
                    var c1 = a.GetPixel(px, py); var c2 = b.GetPixel(px, py);
                    first.Add(c1.R); first.Add(c1.G); first.Add(c1.B);
                    second.Add(c2.R); second.Add(c2.G); second.Add(c2.B);
                }
            if (TargetImagePolicy.MateriallyChanged(first.ToArray(), second.ToArray())) return true;
        }
        return false;
    }
    internal static (int X, int Y) Center(HybridTargetIdentity.Bounds bounds)
    {
        if (!bounds.Valid || bounds.X + bounds.Width / 2 is < int.MinValue or > int.MaxValue || bounds.Y + bounds.Height / 2 is < int.MinValue or > int.MaxValue) throw new InvalidOperationException("Invalid target bounds.");
        return ((int)(bounds.X + bounds.Width / 2), (int)(bounds.Y + bounds.Height / 2));
    }
    internal static (int X, int Y)[] TargetPoints(VisualClick action, System.Drawing.Rectangle desktop, HybridTargetIdentity.Snapshot evidence)
    {
        if (action.HasPoint)
        {
            var first = VisualActionPolicy.Point(action, desktop.Left, desktop.Top, desktop.Width, desktop.Height);
            if (action.Kind == "drag_and_drop") return new[] { first, VisualActionPolicy.Point(action with { X = action.EndX, Y = action.EndY }, desktop.Left, desktop.Top, desktop.Width, desktop.Height) };
            return new[] { first };
        }
        return new[] { Center(evidence.Primary.Rectangle ?? throw new InvalidOperationException("No target bounds.")) };
    }
    internal static byte[] CaptureDesktop()
    {
        var bounds = Forms.SystemInformation.VirtualScreen;
        if (bounds.Width < 20 || bounds.Height < 20 || bounds.Width > 16384 || bounds.Height > 16384 || (long)bounds.Width * bounds.Height > 40_000_000)
            throw new InvalidOperationException("The desktop dimensions are unsupported.");
        using var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(bitmap))
            graphics.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bounds.Size, CopyPixelOperation.SourceCopy);
        using var memory = new MemoryStream();
        bitmap.Save(memory, ImageFormat.Png);
        if (memory.Length > 12_000_000) throw new InvalidOperationException("The desktop image is too large to send.");
        return memory.ToArray();
    }
}
