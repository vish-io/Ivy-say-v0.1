using System.Diagnostics;
using System.Windows;
using System.Windows.Media;

namespace IvySay;
// Stitch's three staggered monochrome breathing dots, animated only while visible.
public sealed class PillThinkingDots : FrameworkElement
{
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private bool subscribed;
    // One frozen brush, with the pulse expressed as push opacity. The old render allocated three
    // new brushes on every frame for three dots that only ever change their alpha.
    private static readonly Brush Dot = Palette.Brush(Palette.BudAccent);
    public PillThinkingDots()
    {
        IsHitTestVisible = false;
        Loaded += (_, _) => { SystemParameters.StaticPropertyChanged += AccessibilityChanged; UpdateAnimation(); };
        Unloaded += (_, _) => { SystemParameters.StaticPropertyChanged -= AccessibilityChanged; Stop(); };
        IsVisibleChanged += (_, _) => UpdateAnimation();
    }
    private void AccessibilityChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => UpdateAnimation();
    private void UpdateAnimation()
    {
        if (IsLoaded && IsVisible && Lively.MotionAllowed)
        { if (!subscribed) { CompositionTarget.Rendering += Frame; subscribed = true; } }
        else Stop();
        InvalidateVisual();
    }
    private void Stop() { if (subscribed) { CompositionTarget.Rendering -= Frame; subscribed = false; } }
    private void Frame(object? sender, EventArgs e) => InvalidateVisual();
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        for (int i = 0; i < 3; i++)
        {
            double phase = (clock.Elapsed.TotalSeconds / 1.2 - i * .15 + 100) % 1;
            double pulse = subscribed ? Math.Max(0, 1 - Math.Abs(phase - .4) / .4) : .65;
            dc.PushOpacity((95 + 160 * pulse) / 255.0);
            dc.DrawEllipse(Dot, null, new Point(4 + i * 13, ActualHeight / 2), 2.8 + pulse, 2.8 + pulse);
            dc.Pop();
        }
    }
}
