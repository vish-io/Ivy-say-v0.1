namespace IvySay;

internal enum IvyMood { Happy, Curious, Surprised, Playful, Pleased, Thinking, Sleepy, Concerned }

// Original, bounded, offline phrases. No user audio or text is involved.
internal static class IvyVoiceSynth
{
    internal const int SampleRate = 22050;
    internal static short[] Render(IvyMood mood, int variant, double volume)
    {
        volume = double.IsFinite(volume) ? Math.Clamp(volume, 0, 1) : 0;
        int count = mood is IvyMood.Playful or IvyMood.Happy ? 3 : 2;
        int noteLength = (int)(SampleRate * .15), gap = (int)(SampleRate * .025);
        var samples = new short[count * (noteLength + gap)];
        double[] steps = mood switch {
            IvyMood.Happy => new[] { 1.0, 1.23, 1.38 }, IvyMood.Curious => new[] { 1.0, 1.28 },
            IvyMood.Surprised => new[] { 1.18, 1.46 }, IvyMood.Playful => new[] { 1.12, .94, 1.32 },
            IvyMood.Pleased => new[] { 1.17, 1.0 }, IvyMood.Thinking => new[] { 1.0, 1.04 },
            IvyMood.Sleepy => new[] { .90, .74 }, _ => new[] { .90, .82 }
        };
        double basePitch = 410 * (1 + Math.Clamp(variant, -2, 2) * .012);
        var noise = new Random(173 + (int)mood * 17 + variant);
        double filtered = 0;
        for (int note = 0; note < count; note++)
        for (int i = 0; i < noteLength; i++)
        {
            double t = i / (double)SampleRate, p = i / (double)noteLength;
            double env = Math.Min(1, t / .025) * Math.Min(1, (noteLength - i) / (SampleRate * .045));
            double pitch = basePitch * steps[note] * (1 + .035 * Math.Sin(Math.PI * p));
            double phase = 2 * Math.PI * pitch * t;
            filtered = .88 * filtered + .12 * (noise.NextDouble() * 2 - 1);
            double breath = mood is IvyMood.Sleepy or IvyMood.Concerned ? .06 * filtered : 0;
            double tone = Math.Sin(phase + .32 * Math.Sin(phase * 2.01)) + .08 * Math.Sin(phase * 2) + breath;
            samples[note * (noteLength + gap) + i] = (short)(tone * env * volume * 1900);
        }
        return samples;
    }
}

internal static class IvyVoicePolicy
{
    internal static bool Allowed(bool blocked, bool enabled, bool quiet, bool interaction, bool hover, bool isHover, bool preview, bool idle = false, bool isIdle = false) =>
        !blocked && !quiet && (preview || (enabled && (isIdle ? idle : isHover ? hover : interaction)));
}
