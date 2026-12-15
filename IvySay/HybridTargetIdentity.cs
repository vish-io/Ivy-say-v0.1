namespace IvySay;

// A matching accessibility identity can detect a changed target, but is not proof that
// the provider's label, bounds, or semantics are correct.
internal static class HybridTargetIdentity
{
    internal readonly record struct Bounds(double X, double Y, double Width, double Height)
    {
        internal bool Valid => double.IsFinite(X) && double.IsFinite(Y) && double.IsFinite(Width) && double.IsFinite(Height) && Width > 0 && Height > 0;
        internal bool Near(Bounds b) => Valid && b.Valid && Math.Abs(X - b.X) <= 2 && Math.Abs(Y - b.Y) <= 2 && Math.Abs(Width - b.Width) <= 2 && Math.Abs(Height - b.Height) <= 2;
    }
    internal sealed record Element(int ProcessId, int[] RuntimeId, string ControlType, Bounds? Rectangle = null);
    internal sealed record Snapshot(Element Primary, Element? Destination);
    internal static bool Matches(Element a, Element b) => a.ProcessId == b.ProcessId && a.ControlType == b.ControlType && a.RuntimeId.Length > 0 && a.RuntimeId.SequenceEqual(b.RuntimeId) && ((a.Rectangle is null && b.Rectangle is null) || (a.Rectangle is Bounds first && b.Rectangle is Bounds second && first.Near(second)));
    internal static bool Matches(Snapshot a, Snapshot b) => Matches(a.Primary, b.Primary) &&
        ((a.Destination is null && b.Destination is null) || (a.Destination is not null && b.Destination is not null && Matches(a.Destination, b.Destination)));
}
