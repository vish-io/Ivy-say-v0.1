namespace IvySay;

// Nearest-rank percentiles over locally recorded stop-to-insertion durations. This is aggregate
// timing only: it never contains dictated text, paths or identifiers.
internal readonly record struct LatencySummary(int Count, long P50, long P95)
{
    internal static LatencySummary? From(IEnumerable<long> values)
    {
        var samples = values.Where(x => x >= 0 && x <= 3600000).Order().ToArray();
        if (samples.Length == 0) return null;
        long At(double percentile) => samples[Math.Max(0, (int)Math.Ceiling(percentile * samples.Length) - 1)];
        return new LatencySummary(samples.Length, At(.5), At(.95));
    }
}
