namespace IvySay;

// Tolerate small visual noise in sampled pixels near the target. This is only a heuristic,
// not a semantic check or a guarantee that a changed overlay is harmless.
internal static class TargetImagePolicy
{
    internal static bool MateriallyChanged(byte[] before, byte[] after)
    {
        if (before.Length == 0 || before.Length != after.Length || before.Length % 3 != 0) return true;
        int changed = 0, pixels = before.Length / 3;
        for (int i = 0; i < before.Length; i += 3)
            if (Math.Abs(before[i] - after[i]) > 35 || Math.Abs(before[i + 1] - after[i + 1]) > 35 || Math.Abs(before[i + 2] - after[i + 2]) > 35) changed++;
        return changed * 5 > pixels; // More than 20% noticeably different.
    }
}
