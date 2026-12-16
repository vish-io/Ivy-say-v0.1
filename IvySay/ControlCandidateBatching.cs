namespace IvySay;

// A selection is usable only when every complete page was considered, exactly one
// page selected an item, and all other pages confidently selected none. Scores from
// separate model calls are never compared. null is uncertain; -1 is confident none.
internal static class ControlCandidateBatching
{
    internal const int PageSize = 40;
    internal const int MaximumOptions = 160;

    internal static async Task<int?> SelectAsync(int count, Func<int, int, CancellationToken, Task<int?>> decide, CancellationToken token)
    {
        if (count is < 1 or > MaximumOptions) return null;
        token.ThrowIfCancellationRequested();
        var pages = Enumerable.Range(0, (count + PageSize - 1) / PageSize)
            .Select(page => (Start: page * PageSize, Count: Math.Min(PageSize, count - page * PageSize))).ToArray();
        var tasks = pages.Select(p => decide(p.Start, p.Count, token)).ToArray();
        int?[] results = await Task.WhenAll(tasks);
        token.ThrowIfCancellationRequested();
        int? winner = null;
        for (int i = 0; i < pages.Length; i++)
        {
            int? item = results[i];
            if (item == null || item < -1 || item >= pages[i].Count) return null;
            if (item == -1) continue;
            if (winner != null) return null;
            winner = pages[i].Start + item.Value;
        }
        return winner;
    }
}
