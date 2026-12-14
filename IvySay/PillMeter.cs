using System.Windows;
using System.Windows.Media;

namespace IvySay;
// Actual recent microphone level, not a voice-activity or accuracy indicator.
public sealed class PillMeter : FrameworkElement
{
    public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(nameof(Level), typeof(double), typeof(PillMeter), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public double Level { get => (double)GetValue(LevelProperty); set => SetValue(LevelProperty, Math.Clamp(value, 0, 1)); }
    // The meter breathes on its own while listening, so it must be repainted even when the level
    // has not changed. The tick that reads the microphone calls this.
    public void Repaint() => InvalidateVisual();
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        // Lime: the meter is the live state, and lime is the live state's colour.
        var brush = new SolidColorBrush(Palette.BudAccent); brush.Freeze();
        double level = Math.Clamp(Level, 0, 1);
        // A little life while nobody is speaking: the bars breathe at rest rather than sitting
        // dead, which is what makes the pill feel switched on instead of frozen. The floor is
        // tied to the real level, so a quiet room stays quiet.
        double floor = Math.Max(level, 0.14 + 0.08 * (0.5 + 0.5 * Math.Sin(Environment.TickCount64 / 520.0)));
        double[] profile = { .38, .7, 1, .65, .35 };
        double width = ActualWidth / 9;
        for (int i = 0; i < 5; i++)
        {
            double height = Math.Min(ActualHeight, 3 + floor * profile[i] * (ActualHeight - 3));
            dc.DrawRoundedRectangle(brush, null, new Rect(i * width * 2, (ActualHeight - height) / 2, width, height), width / 2, width / 2);
        }
    }
}
