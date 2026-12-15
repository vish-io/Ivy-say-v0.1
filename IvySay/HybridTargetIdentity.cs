namespace IvySay;

// A matching accessibility identity can detect a changed target, but is not proof that
// the provider's label, bounds, or semantics are correct.
internal static class HybridTargetIdentity
{
    internal sealed record Element(int ProcessId, int[] RuntimeId, string ControlType);
    internal sealed record Snapshot(Element Primary, Element? Destination);
    internal static bool Matches(Element a, Element b) => a.ProcessId == b.ProcessId && a.ControlType == b.ControlType && a.RuntimeId.Length > 0 && a.RuntimeId.SequenceEqual(b.RuntimeId);
    internal static bool Matches(Snapshot a, Snapshot b) => Matches(a.Primary, b.Primary) &&
        ((a.Destination is null && b.Destination is null) || (a.Destination is not null && b.Destination is not null && Matches(a.Destination, b.Destination)));
}
