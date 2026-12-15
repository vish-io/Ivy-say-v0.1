using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using Forms = System.Windows.Forms;

namespace IvySay;

internal static class ActionScreen
{
    // Capture the virtual desktop in memory only. Windows may omit protected surfaces;
    // no redaction or filtering of other visible windows is promised.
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
