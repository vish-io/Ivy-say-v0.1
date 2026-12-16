using System.Diagnostics;

namespace IvySay;

// Session-only aggregate timings; no transcript, screenshot, app names or audio.
internal sealed class ActionLatencyMetrics
{
    private readonly object sync = new();
    private readonly Dictionary<string, Queue<double>> samples = new();
    private const int MaxSamples = 500;
    internal void Add(string name, double milliseconds)
    {
        if (!double.IsFinite(milliseconds) || milliseconds < 0) return;
        lock (sync)
        {
            if (!samples.TryGetValue(name, out var queue)) samples[name] = queue = new();
            if (queue.Count == MaxSamples) queue.Dequeue();
            queue.Enqueue(milliseconds);
        }
    }
    internal static double Percentile(IReadOnlyList<double> values, double percentile)
    {
        if (values.Count == 0 || percentile < 0 || percentile > 1) throw new ArgumentOutOfRangeException();
        var ordered = values.Order().ToArray();
        return ordered[Math.Clamp((int)Math.Ceiling(percentile * ordered.Length) - 1, 0, ordered.Length - 1)];
    }
    internal string Report()
    {
        lock (sync)
        {
            if (samples.Count == 0) return "No completed Actions timing samples yet. Timings remain in memory until Ivy exits.";
            return "Session-only milliseconds, nearest-rank percentiles (small samples are not representative):\n" + string.Join("\n", samples.OrderBy(x => x.Key).Select(x => {
                var data = x.Value.ToArray();
                return $"{x.Key}: n={data.Length}, p50={Percentile(data, .50):F0}, p95={Percentile(data, .95):F0}, p99={Percentile(data, .99):F0}";
            })) + "\nEnd-to-end includes speaking and approval time. No content is stored.";
        }
    }
}
internal sealed class ActionLatencySession
{
    private readonly ActionLatencyMetrics metrics;
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private double? speechEnd, transcript, proposal, approval;
    internal ActionLatencySession(ActionLatencyMetrics metrics) => this.metrics = metrics;
    internal void SpeechEnded() => speechEnd ??= clock.Elapsed.TotalMilliseconds;
    internal void TranscriptReady()
    {
        transcript = clock.Elapsed.TotalMilliseconds;
        if (speechEnd is double start) metrics.Add("Speech end → transcript", transcript.Value - start);
    }
    internal void ProposalReady()
    {
        proposal = clock.Elapsed.TotalMilliseconds; approval = null;
        if (transcript is double start) metrics.Add("Transcript → proposal (each step)", proposal.Value - start);
        if (speechEnd is double end) metrics.Add("Speech end → proposal (each step)", proposal.Value - end);
    }
    internal void Approved() { if (proposal.HasValue) approval = clock.Elapsed.TotalMilliseconds; }
    internal void Dispatch()
    {
        if (approval is double start) metrics.Add("Approval → dispatch start", clock.Elapsed.TotalMilliseconds - start);
        approval = null;
    }
    internal void Complete()
    {
        if (speechEnd is double start) metrics.Add("Speech end → task end", clock.Elapsed.TotalMilliseconds - start);
        metrics.Add("Task start → task end", clock.Elapsed.TotalMilliseconds);
    }
}
