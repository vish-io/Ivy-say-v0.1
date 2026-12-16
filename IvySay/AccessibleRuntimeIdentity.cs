namespace IvySay;

// UIA runtime IDs are scoped to the live desktop session and are never persisted.
// A previously selected candidate must still match its original ID and metadata.
internal static class AccessibleRuntimeIdentity
{
    internal static bool Matches(int[]? expected, int[]? observed) =>
        observed is { Length: > 0 } && (expected == null || (expected.Length > 0 && expected.SequenceEqual(observed)));
}
