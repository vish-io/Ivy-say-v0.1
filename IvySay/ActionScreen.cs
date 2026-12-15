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
