using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;

namespace IvySay;
// Actual recent microphone level, not a voice-activity or accuracy indicator.
// The form is the mock's voice wave: a row of rounded sea-glass bars, each one breathing in place.
// Under reduced motion the same measurement is drawn as the design system's five-step level bar,
// because a still shape is the honest form when motion is turned off.
public sealed class PillMeter : FrameworkElement
{
    public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(nameof(Level), typeof(double), typeof(PillMeter), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public double Level { get => (double)GetValue(LevelProperty); set => SetValue(LevelProperty, Math.Clamp(value, 0, 1)); }
    // The meter repaints itself on the compositor clock while visible. The tick that reads the
    // microphone only supplies the measurement and calls this for callers that still expect it.
    public void Repaint() => InvalidateVisual();

    // Twenty-four bars, as the mock draws them: the rhythm of a speech waveform rather than a
    // level meter's staircase. The shape is fixed and the level moves it, so it never flickers.
    private static readonly double[] Wave = { 0.28, 0.42, 0.70, 0.56, 0.84, 1.00, 0.56, 0.42, 0.70, 1.00, 0.84, 0.42, 0.28, 0.56, 0.84, 0.70, 0.42, 0.56, 0.28, 0.70, 0.42, 0.28, 0.42, 0.20 };
    private static readonly double[] Steps = { .38, .7, 1, .65, .35 };
    // One frozen brush for every frame. Allocating a brush per render put 60 short-lived
    // SolidColorBrush objects a second on the UI thread for a row of bars that never changes hue.
    private static readonly Brush Voice = Palette.Brush(Palette.BudVoice);

    private readonly Stopwatch clock = Stopwatch.StartNew();
    private bool subscribed;
    private double lastFrame = -1, displayLevel, phase;

    public PillMeter()
    {
        IsHitTestVisible = false;
        Loaded += (_, _) => { SystemParameters.StaticPropertyChanged += PreferencesChanged; UpdateAnimation(); };
        Unloaded += (_, _) => { SystemParameters.StaticPropertyChanged -= PreferencesChanged; Stop(); };
        IsVisibleChanged += (_, _) => UpdateAnimation();
    }

    private void PreferencesChanged(object? sender, PropertyChangedEventArgs e) => UpdateAnimation();

    // Frame-driven while visible, static otherwise. The level arrives at 30 Hz from the recorder;
    // drawing that value directly made the bars step ten times a second, which is the one thing a
    // voice wave must never do. The exponential approach below is frame-rate independent, so the
    // same 90 ms response looks the same on a 60 Hz and a 144 Hz display.
    private void UpdateAnimation()
    {
        bool allowed = IsLoaded && IsVisible && Lively.MotionAllowed;
        if (allowed && !subscribed)
        {
            // Continue the phase from where it was and start from the value on screen. Restarting
            // the clock at zero would jump every bar back to its first frame on every re-show.
            lastFrame = clock.Elapsed.TotalSeconds;
            subscribed = true;
            CompositionTarget.Rendering += Frame;
        }
        else if (!allowed) Stop();
        InvalidateVisual();
    }

    private void Stop()
    {
        if (subscribed) CompositionTarget.Rendering -= Frame;
        subscribed = false;
        lastFrame = -1;
        if (!Lively.MotionAllowed) { displayLevel = Level; phase = 0; }
    }

    private void Frame(object? sender, EventArgs e)
    {
        double now = clock.Elapsed.TotalSeconds;
        if (lastFrame < 0)
        {
            lastFrame = now;
            displayLevel = Level;
        }
        else
        {
            double dt = Math.Clamp(now - lastFrame, 0, .1);
            lastFrame = now;
            if (dt > 0)
            {
                phase += dt;
                displayLevel += (Level - displayLevel) * (1 - Math.Exp(-dt / 0.09));
            }
        }
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (ActualWidth < 8 || ActualHeight < 4) return;
        bool animate = subscribed;
        double level = Math.Clamp(animate ? displayLevel : Level, 0, 1);
        if (!animate)
        {
            // Five steps, one per level band, with the actual level setting the band's height.
            double width = ActualWidth / 9;
            for (int i = 0; i < Steps.Length; i++)
            {
                double height = Math.Min(ActualHeight, 3 + level * Steps[i] * (ActualHeight - 3));
                dc.DrawRoundedRectangle(Voice, null, new Rect(i * width * 2, (ActualHeight - height) / 2, width, height), width / 2, width / 2);
            }
            return;
        }
        // A little life while nobody is speaking: the bars breathe at rest rather than sitting
        // dead, which is what makes the pill feel switched on instead of frozen. The floor is
        // tied to the real level, so a quiet room stays quiet.
        double floor = Math.Max(level, 0.14 + 0.08 * (0.5 + 0.5 * Math.Sin(phase * 1.9)));
        double gap = 2, bar = Math.Max(1.5, (ActualWidth - gap * (Wave.Length - 1)) / Wave.Length);
        for (int i = 0; i < Wave.Length; i++)
        {
            // Each bar leans on the one beside it, delayed a fraction of a cycle, so the row reads
            // as a wave moving through it rather than twenty-four independent needles.
            double sway = 0.78 + 0.22 * Math.Sin(phase * 5.9 - i * 0.5);
            double height = Math.Max(bar, Math.Min(ActualHeight, ActualHeight * Wave[i] * floor * sway));
            dc.DrawRoundedRectangle(Voice, null, new Rect(i * (bar + gap), (ActualHeight - height) / 2, bar, height), bar / 2, bar / 2);
        }
    }
}
