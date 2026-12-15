using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace IvySay;

// The same little character is drawn at compact and hover sizes. Animation runs only for a
// finite performance; no render loop survives hiding, unloading or reduced motion.
public sealed class PillEyes : FrameworkElement
{
    private readonly DispatcherTimer nextAct = new();
    private readonly Stopwatch clock = new();
    private bool rendering, surprised, returnToSurprise;
    private double pointerX, pointerY, lastFrame;
    private int lastAct = -1, act = -1;
    private double duration = 1.6;

    public PillEyes()
    {
        nextAct.Tick += (_, _) => { nextAct.Stop(); StartAct(ChooseAct()); };
        Loaded += (_, _) => { SystemParameters.StaticPropertyChanged += MotionChanged; UpdateMotion(); };
        Unloaded += (_, _) => { SystemParameters.StaticPropertyChanged -= MotionChanged; Stop(); };
        IsVisibleChanged += (_, _) => UpdateMotion();
    }
    private void MotionChanged(object? sender, PropertyChangedEventArgs e) => UpdateMotion();
    private void UpdateMotion()
    {
        if (!IsLoaded || !IsVisible || !SystemParameters.ClientAreaAnimation || SystemParameters.HighContrast) { Stop(); InvalidateVisual(); return; }
        if (!rendering && !nextAct.IsEnabled) Schedule();
    }
    private void Schedule()
    {
        if (!IsLoaded || !IsVisible || !SystemParameters.ClientAreaAnimation || SystemParameters.HighContrast) return;
        nextAct.Interval = TimeSpan.FromSeconds(6);
        nextAct.Start();
    }
    private int ChooseAct() => (lastAct + 1) % IvyExpressions.All.Count;
    internal void React(int index, bool restoreSurprise = false)
    {
        if (!IsLoaded || !IsVisible || !SystemParameters.ClientAreaAnimation || SystemParameters.HighContrast) return;
        returnToSurprise = restoreSurprise;
        StartAct(index);
    }
    private void StartAct(int index)
    {
        if (!IsLoaded || !IsVisible || !SystemParameters.ClientAreaAnimation || SystemParameters.HighContrast) return;
        previewProgress = null; nextAct.Stop(); surprised = false;
        act = Math.Clamp(index, 0, IvyExpressions.All.Count - 1); lastAct = act;
        duration = 1.5 + (act % 8) * 0.13;
        clock.Restart(); lastFrame = -1;
        if (!rendering) { rendering = true; CompositionTarget.Rendering += Animate; }
        InvalidateVisual();
    }
    public void Surprise()
    {
        previewProgress = null; surprised = true; returnToSurprise = false; nextAct.Stop();
        if (IsLoaded && IsVisible && SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast)
        {
            act = -1; duration = 1.3; clock.Restart(); lastFrame = -1;
            if (!rendering) { rendering = true; CompositionTarget.Rendering += Animate; }
        }
        InvalidateVisual();
    }
    public void LookAt(double x, double y)
    {
        if (!SystemParameters.ClientAreaAnimation || SystemParameters.HighContrast) { pointerX = 0; pointerY = 0; return; }
        pointerX = Math.Clamp(x, -1, 1); pointerY = Math.Clamp(y, -1, 1);
        if (surprised && IsVisible) InvalidateVisual();
    }
    private void Stop()
    {
        nextAct.Stop();
        if (rendering) CompositionTarget.Rendering -= Animate;
        rendering = false; clock.Stop(); act = -1; surprised = false; returnToSurprise = false;
    }
    private void Animate(object? sender, EventArgs e)
    {
        if (!IsVisible || !SystemParameters.ClientAreaAnimation || SystemParameters.HighContrast) { Stop(); InvalidateVisual(); return; }
        double t = clock.Elapsed.TotalSeconds;
        if (t - lastFrame < 1d / 24) return;
        lastFrame = t;
        if (t >= duration)
        {
            CompositionTarget.Rendering -= Animate; rendering = false; clock.Stop();
            act = -1;
            if (returnToSurprise) { surprised = true; returnToSurprise = false; }
            InvalidateVisual();
            // Hold the completed wow while the pointer remains nearby. Visibility/unload
            // stops it; a fresh approach replays the transition from the start.
            if (!surprised) Schedule();
            return;
        }
        InvalidateVisual();
    }
    // Used by the Windows render smoke test to draw every catalogue entry deterministically.
    internal void PreviewAct(int index, double progress)
    {
        Stop(); act = Math.Clamp(index, 0, IvyExpressions.All.Count - 1);
        previewProgress = Math.Clamp(progress, 0, 1); InvalidateVisual();
    }
    internal void PreviewSurprise(double progress)
    {
        Stop(); surprised = true; previewProgress = Math.Clamp(progress, 0, 1); InvalidateVisual();
    }
    private double? previewProgress;
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        bool large = ActualHeight > 12;
        double scale = large ? Math.Min(ActualHeight / 24.0, 1.35) : 1;
        double cx = ActualWidth / 2, cy = ActualHeight / 2;
        double p = previewProgress ?? (rendering ? Math.Clamp(clock.Elapsed.TotalSeconds / duration, 0, 1) : surprised ? 1 : 0);
        double wave = Math.Sin(Math.PI * p), fast = Math.Sin(Math.PI * p * 4);
        double gx = 0, gy = 0, ry = 2.42, radius = 2.42, angle = 0, offsetY = 0;
        double bodyX = 0, bodyY = 0, leftEye = 1, rightEye = 1, eyeSpacing = 4.8;
        double mouthWidth = 1.7, mouthHeight = 2.1;
        int mouth = 0, extra = 0; double variant = 0;
        if (surprised)
        {
            gx = pointerX * 2.2; gy = pointerY * 0.8;
            if (large)
            {
                var pose = IvyExpressions.SurpriseAt(p);
                radius = pose.EyeRadius; eyeSpacing = pose.EyeHalfSpacing;
                mouthWidth = pose.MouthWidth; mouthHeight = pose.MouthHeight;
            }
            ry = radius; mouth = 3; extra = 1;
        }
        else if (act >= 0)
        {
            var expression = IvyExpressions.All[act]; variant = expression.Variation;
            double direction = expression.Variation % 2 == 0 ? -1 : 1;
            double energy = 0.55 + expression.Variation * 0.075;
            switch (expression.Act)
            {
                case IvyAct.Curious:
                    gx = direction * (1.1 + variant * 0.25) * wave; gy = Math.Sin(p * Math.PI * (1 + variant % 3)) * (variant % 3 - 1) * 0.8;
                    radius += 0.18 * (variant % 3); ry = radius; mouth = 1 + (int)variant % 3; extra = (int)variant % 4 == 0 ? 1 : 0; break;
                case IvyAct.Blink:
                    gx = direction * (variant % 3) * 0.65; ry = Math.Max(0.28, 2.42 * (1 - Math.Abs(Math.Sin(Math.PI * p * (variant % 3 + 1))) * (0.68 + variant * 0.025)));
                    if (variant >= 4) { if (variant % 2 == 0) rightEye = 2.42 / ry; else leftEye = 2.42 / ry; }
                    mouth = 1 + (int)variant % 3; extra = variant >= 4 ? 2 : 0; break;
                case IvyAct.Bounce:
                    offsetY = -Math.Abs(Math.Sin(p * Math.PI * (2 + variant % 3))) * energy * 2; gx = direction * wave * 0.9;
                    if (large) bodyY = -Math.Abs(Math.Sin(p * Math.PI * (2 + variant % 3))) * (2.5 + variant * 0.25);
                    radius += wave * 0.3; ry = radius; mouth = 2 + (int)variant % 2; extra = variant >= 4 ? 3 : 0; break;
                case IvyAct.Dream:
                    gy = 0.6 * wave; ry = 2.42 * (0.28 + 0.4 * (1 - wave)); gx = direction * variant * 0.15;
                    mouth = 1 + (int)variant % 3; extra = variant % 2 == 0 ? 4 : 0; break;
                case IvyAct.Dance:
                    gx = Math.Sin(p * Math.PI * (2 + variant % 3)) * 2; angle = fast * direction * (4 + variant * 2); offsetY = Math.Abs(fast) * -energy;
                    if (large) { bodyX = Math.Sin(p * Math.PI * (2 + variant % 3)) * (5 + variant); bodyY = -Math.Abs(fast) * 2; }
                    mouth = 1 + (int)variant % 3; extra = variant % 2 == 0 ? 3 : 2; break;
                case IvyAct.Peek:
                    gx = direction * (2 + wave); gy = Math.Sin(p * Math.PI * (1 + variant % 2)) * 0.7;
                    if (large) bodyX = direction * (6 + variant) * wave;
                    ry = 2.1 - 0.3 * (variant % 3); mouth = 1 + (int)variant % 3; extra = variant >= 5 ? 3 : 0; break;
                case IvyAct.Celebrate:
                    radius += wave * (0.3 + variant * 0.12); ry = radius; offsetY = -Math.Abs(fast) * energy;
                    if (large) { bodyX = direction * Math.Sin(p * Math.PI * 2) * (2 + variant * 0.5); bodyY = -Math.Abs(fast) * 2; }
                    mouth = 2 + (int)variant % 2; extra = 1 + (int)variant % 3; break;
            }
        }
        gx = Math.Clamp(gx, -3, 3); gy = Math.Clamp(gy + offsetY, large ? -3 : -1, large ? 3 : 1);
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight)));
        dc.PushTransform(new TranslateTransform(cx + bodyX, cy + bodyY));
        dc.PushTransform(new RotateTransform(angle));
        dc.PushTransform(new ScaleTransform(scale, scale));
        // Compact size preserves the previous 4.84 px eye diameter and spacing.
        dc.DrawEllipse(Brushes.White, null, new Point(-eyeSpacing + gx, gy - (large ? 2 : 0)), radius, ry * leftEye);
        dc.DrawEllipse(Brushes.White, null, new Point(eyeSpacing + gx, gy - (large ? 2 : 0)), radius, ry * rightEye);
        if (large && (surprised || act >= 0))
        {
            var pen = new Pen(Brushes.White, 0.9); pen.Freeze();
            if (mouth == 3) dc.DrawEllipse(null, pen, new Point(gx * 0.4, 6 + gy * 0.3), mouthWidth, mouthHeight);
            else if (mouth > 0)
            {
                var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(new Point(-2.3, 4.5), false, false); c.QuadraticBezierTo(new Point(0, 4.5 + (mouth == 2 ? 3.5 : 1.7)), new Point(2.3, 4.5), true, false); } g.Freeze(); dc.DrawGeometry(null, pen, g);
            }
            if (extra == 1) { double star = surprised ? 18 : 12; dc.DrawEllipse(Brushes.White, null, new Point(-star, -6), 1, 1); dc.DrawEllipse(Brushes.White, null, new Point(star, -5), 1, 1); }
            if (extra == 2) { dc.DrawLine(pen, new Point(-12, 1), new Point(-10, 2)); dc.DrawLine(pen, new Point(10, 2), new Point(12, 1)); }
            if (extra == 3) { dc.DrawLine(pen, new Point(-14, 2), new Point(-17, -1 + fast)); dc.DrawLine(pen, new Point(14, 2), new Point(17, -1 - fast)); }
            if (extra == 4) { dc.DrawEllipse(null, pen, new Point(13, -6), 1.4, 1.4); dc.DrawEllipse(null, pen, new Point(16, -9), 0.8, 0.8); }
        }
        dc.Pop(); dc.Pop(); dc.Pop(); dc.Pop();
    }
}
