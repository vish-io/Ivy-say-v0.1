namespace IvySay;
// A textual change summary, not an assessment of meaning or safety.
internal static class ReviewDifference
{
    public static (string Removed, string Added) Compare(string before, string after)
    {
        int prefix = 0;
        while (prefix < before.Length && prefix < after.Length && before[prefix] == after[prefix]) prefix++;
        int suffix = 0;
        while (suffix < before.Length - prefix && suffix < after.Length - prefix && before[before.Length - 1 - suffix] == after[after.Length - 1 - suffix]) suffix++;
        return (before.Substring(prefix, before.Length - prefix - suffix), after.Substring(prefix, after.Length - prefix - suffix));
    }
}
