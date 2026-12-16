using System.Diagnostics;

namespace IvySay;

// A task owns its approvals. A newly proposed step invalidates the preceding one;
// Stop, lock, task completion and a new task invalidate every outstanding lease.
// Target/screenshot/focus checks remain the executor's responsibility.
internal sealed class ActionApprovalCoordinator
{
    internal sealed class Proposal
    {
        internal readonly long Session, Step;
        internal Proposal(long session, long step) { Session = session; Step = step; }
    }
    internal sealed class Lease
    {
        internal readonly Proposal Proposal;
        internal readonly long IssuedAt;
        internal Lease(Proposal proposal, long issuedAt) { Proposal = proposal; IssuedAt = issuedAt; }
    }
    private readonly object sync = new();
    private readonly Func<long> timestamp;
    private readonly long ttl;
    private long session, step;
    private bool active;
    private Proposal? pending;
    private Lease? issued;
    internal ActionApprovalCoordinator() : this(Stopwatch.GetTimestamp, Stopwatch.Frequency * 45) { }
    internal ActionApprovalCoordinator(Func<long> timestamp, long ttl) { this.timestamp = timestamp; this.ttl = ttl; }
    internal void Start()
    {
        lock (sync) { session++; step = 0; active = true; pending = null; issued = null; }
    }
    internal void Invalidate()
    {
        lock (sync) { session++; active = false; pending = null; issued = null; }
    }
    internal Proposal? Propose()
    {
        lock (sync)
        {
            if (!active) return null;
            issued = null;
            return pending = new Proposal(session, ++step);
        }
    }
    internal Lease? Approve(Proposal proposal)
    {
        lock (sync)
        {
            if (!active || !ReferenceEquals(proposal, pending) || proposal.Session != session || proposal.Step != step) return null;
            pending = null;
            return issued = new Lease(proposal, timestamp());
        }
    }
    internal bool Consume(Lease lease)
    {
        lock (sync)
        {
            if (!active || !ReferenceEquals(issued, lease) || lease.Proposal.Session != session || lease.Proposal.Step != step) return false;
            issued = null; // One attempt only, including an expired attempt.
            long now = timestamp();
            return now >= lease.IssuedAt && now - lease.IssuedAt <= ttl;
        }
    }
}
