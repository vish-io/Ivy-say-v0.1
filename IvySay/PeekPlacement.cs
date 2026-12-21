using System.Windows;
using System.Windows.Media;

namespace IvySay;

// A review is a peek, not a destination. Both approval surfaces sit just above the pill so the
// decision appears where the dictation happened, rather than as a large window in the middle of
// the user's work. The window keeps its bottom edge anchored while its content grows or shrinks.
internal static class PeekPlacement
{
    private const double Gap = 12;

    public static void Attach(Window window, FrameworkElement? anchor)
    {
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Loaded += (_, _) => Place(window, anchor);
        window.SizeChanged += (_, _) => Place(window, anchor);
    }

    public static void Place(Window window, FrameworkElement? anchor)
    {
        if (!window.IsLoaded) return;
        Rect work = SystemParameters.WorkArea;
        double width = window.ActualWidth > 0 ? window.ActualWidth : window.Width;
        double height = window.ActualHeight > 0 ? window.ActualHeight : window.Height;
        if (!double.IsFinite(width) || !double.IsFinite(height) || width <= 0 || height <= 0) return;

        double centerX = work.Left + work.Width / 2;
        double bottom = work.Bottom - 72;
        if (anchor is { IsVisible: true, ActualWidth: > 0, ActualHeight: > 0 })
        {
            try
            {
                Point screenPoint = anchor.PointToScreen(new Point(anchor.ActualWidth / 2, 0));
                if (PresentationSource.FromVisual(anchor)?.CompositionTarget is { } composition)
                {
                    // Follow the monitor the pill is actually on. SystemParameters.WorkArea only
                    // knows the primary display, which is wrong as soon as the pill is dragged.
                    var screen = System.Windows.Forms.Screen.FromPoint(
                        new System.Drawing.Point((int)screenPoint.X, (int)screenPoint.Y));
                    Point screenTopLeft = composition.TransformFromDevice.Transform(
                        new Point(screen.WorkingArea.Left, screen.WorkingArea.Top));
                    Point screenBottomRight = composition.TransformFromDevice.Transform(
                        new Point(screen.WorkingArea.Right, screen.WorkingArea.Bottom));
                    work = new Rect(screenTopLeft, screenBottomRight);
                    Point anchorTop = composition.TransformFromDevice.Transform(screenPoint);
                    centerX = anchorTop.X;
                    bottom = anchorTop.Y - Gap;
                }
            }
            catch (InvalidOperationException)
            {
                // The anchor can be between presentation sources during a page change. The
                // work-area fallback below still keeps the card on screen.
            }
        }

        double maxLeft = Math.Max(work.Left + 12, work.Right - width - 12);
        double maxTop = Math.Max(work.Top + 12, work.Bottom - height - 12);
        double left = Math.Clamp(centerX - width / 2, work.Left + 12, maxLeft);
        double top = Math.Clamp(bottom - height, work.Top + 12, maxTop);
        if (Math.Abs(window.Left - left) > 0.5) window.Left = left;
        if (Math.Abs(window.Top - top) > 0.5) window.Top = top;
    }
}
