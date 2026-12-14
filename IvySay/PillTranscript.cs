using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace IvySay;

// A bounded, temporary visual preview. It is never used as the source of inserted text.
public sealed class PillTranscript : Grid
{
    private readonly TextBlock words;
    private readonly TranslateTransform shift = new();
    private string preview = "";

    public PillTranscript()
    {
        Width = 132; Height = 22; ClipToBounds = true; IsHitTestVisible = false;
        OpacityMask = new LinearGradientBrush(new GradientStopCollection
        {
            new(Colors.Transparent, 0), new(Colors.White, 0.12),
            new(Colors.White, 0.88), new(Colors.Transparent, 1)
        }, 0);
        words = new TextBlock { FontSize = 13, FontWeight = FontWeights.SemiBold,
            Foreground = new LinearGradientBrush(Color.FromRgb(0xF0, 0xF1, 0xF3), Color.FromRgb(0x92, 0x96, 0x9E), 90),
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left,
            TextWrapping = TextWrapping.NoWrap, RenderTransform = shift };
        Children.Add(words);
        Loaded += (_, _) => { SystemParameters.StaticPropertyChanged += MotionChanged; UpdateMotion(); };
        Unloaded += (_, _) => { SystemParameters.StaticPropertyChanged -= MotionChanged; Stop(); };
        IsVisibleChanged += (_, _) => UpdateMotion();
    }
    public void SetPreview(string text)
    {
        // Flatten control characters for the tiny display, and bound layout and animation costs.
        text = string.Join(" ", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        preview = text.Length > 1024 ? text[..1024] + "…" : text;
        words.Text = preview;
        words.ClearValue(WidthProperty);
        words.Measure(new Size(double.PositiveInfinity, Height));
        words.Width = Math.Max(0, words.DesiredSize.Width);
        UpdateMotion();
    }
    private void MotionChanged(object? sender, PropertyChangedEventArgs e) => UpdateMotion();
    private void Stop() { shift.BeginAnimation(TranslateTransform.XProperty, null); shift.X = 0; }
    private void UpdateMotion()
    {
        Stop();
        if (!IsLoaded || !IsVisible || preview.Length == 0 || !SystemParameters.ClientAreaAnimation || SystemParameters.HighContrast) return;
        words.Measure(new Size(double.PositiveInfinity, Height));
        double textWidth = words.DesiredSize.Width;
        double duration = Math.Max(1.5, (textWidth + Width) / 110.0);
        shift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-textWidth, Width, TimeSpan.FromSeconds(duration))
        { RepeatBehavior = RepeatBehavior.Forever });
    }
}
