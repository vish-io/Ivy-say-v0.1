using System.Text.RegularExpressions;

namespace IvySay;

// A word-level preview of what Ask Ivy changed. The comparison is deliberately textual: it says
// which words were removed and added, never whether the rewrite is good or safe.
internal enum CommandDiffKind { Same, Removed, Added }

internal sealed record CommandDiffSegment(string Text, CommandDiffKind Kind);

internal static class CommandDiff
{
    // Selections are capped at 16,000 characters before they reach the provider. A quadratic
    // comparison on every word of a long selection would stall the UI, so long inputs fall back
    // to the whole-span comparison the review window already uses.
    private const int MaxTokens = 600;

    private static readonly Regex Token = new(
        @"\s+|[\p{L}\p{M}\p{N}_']+|[^\s\p{L}\p{M}\p{N}_']",
        RegexOptions.CultureInvariant,
        TimeSpan.FromMilliseconds(100));

    public static IReadOnlyList<CommandDiffSegment> Build(string? before, string? after)
    {
        string left = before ?? "";
        string right = after ?? "";
        if (left == right) return left.Length == 0 ? Array.Empty<CommandDiffSegment>() : new[] { new CommandDiffSegment(left, CommandDiffKind.Same) };
        try
        {
            var a = Tokens(left);
            var b = Tokens(right);
            if (a.Count > MaxTokens || b.Count > MaxTokens) return Fallback(left, right);
            var segments = new List<CommandDiffSegment>();
            int[,] lengths = new int[a.Count + 1, b.Count + 1];
            for (int i = 1; i <= a.Count; i++)
                for (int j = 1; j <= b.Count; j++)
                    lengths[i, j] = a[i - 1] == b[j - 1]
                        ? lengths[i - 1, j - 1] + 1
                        : Math.Max(lengths[i - 1, j], lengths[i, j - 1]);
            int x = a.Count, y = b.Count;
            var reversed = new List<CommandDiffSegment>();
            while (x > 0 || y > 0)
            {
                if (x > 0 && y > 0 && a[x - 1] == b[y - 1])
                {
                    reversed.Add(new(a[x - 1], CommandDiffKind.Same));
                    x--; y--;
                }
                else if (y > 0 && (x == 0 || lengths[x, y - 1] >= lengths[x - 1, y]))
                {
                    reversed.Add(new(b[y - 1], CommandDiffKind.Added));
                    y--;
                }
                else
                {
                    reversed.Add(new(a[x - 1], CommandDiffKind.Removed));
                    x--;
                }
            }
            for (int i = reversed.Count - 1; i >= 0; i--) Add(segments, reversed[i]);
            return segments;
        }
        catch (RegexMatchTimeoutException)
        {
            return Fallback(left, right);
        }
    }

    private static List<string> Tokens(string text)
    {
        var result = new List<string>();
        foreach (Match match in Token.Matches(text)) result.Add(match.Value);
        return result;
    }

    private static IReadOnlyList<CommandDiffSegment> Fallback(string before, string after)
    {
        // Above the token cap, keep the preview complete: show the unchanged prefix and suffix as
        // context and only highlight the span between them. A fallback that shows just the changed
        // words would stop being a preview of what will be inserted.
        int prefix = 0;
        while (prefix < before.Length && prefix < after.Length && before[prefix] == after[prefix]) prefix++;
        int suffix = 0;
        while (suffix < before.Length - prefix && suffix < after.Length - prefix &&
               before[before.Length - 1 - suffix] == after[after.Length - 1 - suffix]) suffix++;
        var segments = new List<CommandDiffSegment>();
        if (prefix > 0) Add(segments, new(before[..prefix], CommandDiffKind.Same));
        int beforeLength = before.Length - prefix - suffix;
        int afterLength = after.Length - prefix - suffix;
        if (beforeLength > 0) Add(segments, new(before.Substring(prefix, beforeLength), CommandDiffKind.Removed));
        if (afterLength > 0) Add(segments, new(after.Substring(prefix, afterLength), CommandDiffKind.Added));
        if (suffix > 0) Add(segments, new(after[^suffix..], CommandDiffKind.Same));
        if (segments.Count == 0) segments.Add(new(before, CommandDiffKind.Same));
        return segments;
    }

    private static void Add(List<CommandDiffSegment> segments, CommandDiffSegment next)
    {
        if (next.Text.Length == 0) return;
        if (segments.Count > 0 && segments[^1].Kind == next.Kind)
        {
            segments[^1] = segments[^1] with { Text = segments[^1].Text + next.Text };
            return;
        }
        segments.Add(next);
    }
}
