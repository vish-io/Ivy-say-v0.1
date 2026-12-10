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
        // Keep whole word-like sequences visible, including the unchanged tail of a changed word.
        while (prefix > 0 && ((prefix < before.Length && char.IsLetterOrDigit(before[prefix - 1]) && char.IsLetterOrDigit(before[prefix])) || (prefix < after.Length && char.IsLetterOrDigit(after[prefix - 1]) && char.IsLetterOrDigit(after[prefix])))) prefix--;
        while (suffix > 0 && ((before.Length > suffix && char.IsLetterOrDigit(before[before.Length - suffix - 1]) && char.IsLetterOrDigit(before[before.Length - suffix])) || (after.Length > suffix && char.IsLetterOrDigit(after[after.Length - suffix - 1]) && char.IsLetterOrDigit(after[after.Length - suffix])))) suffix--;
        return (before.Substring(prefix, before.Length - prefix - suffix), after.Substring(prefix, after.Length - prefix - suffix));
    }
}
