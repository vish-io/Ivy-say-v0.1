using System.Windows;
using System.Windows.Media;

namespace IvySay;
// Actual recent microphone level, not a voice-activity or accuracy indicator.
public sealed class PillMeter : FrameworkElement
{
    public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(nameof(Level), typeof(double), typeof(PillMeter), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public double Level { get => (double)GetValue(LevelProperty); set => SetValue(LevelProperty, Math.Clamp(value, 0, 1)); }
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        // Monochrome obsidian: the meter is white, never mint.
        var brush = new SolidColorBrush(Palette.Foreground); brush.Freeze();
        double level = Math.Clamp(Level, 0, 1);
        double[] profile = { .38, .7, 1, .65, .35 };
        double width = ActualWidth / 9;
        for (int i = 0; i < 5; i++)
        {
            double height = Math.Min(ActualHeight, 3 + level * profile[i] * (ActualHeight - 3));
            dc.DrawRoundedRectangle(brush, null, new Rect(i * width * 2, (ActualHeight - height) / 2, width, height), width / 2, width / 2);
        }
    }
}
