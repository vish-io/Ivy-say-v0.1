namespace IvySay;

// One interpretation of stored "heard => intended" rules for display and edits. Work on a copy;
// failed validation must never overwrite the saved rules.
internal static class CorrectionList
{
    internal static List<KeyValuePair<string, string>> Read(string source) => PersonalizationRules.Parse(source).Entries.ToList();

    internal static string Save(string source, string? original, string heard, string written)
    {
        heard = heard.Trim(); written = written.Trim();
        if (heard.Contains('=') || written.Contains('=')) throw new ArgumentException("Phrases cannot contain the equals sign.");
        var rows = Read(source);
        int editing = original == null ? -1 : rows.FindIndex(x => x.Key.Equals(original, StringComparison.OrdinalIgnoreCase));
        if (original != null && editing < 0) throw new ArgumentException("That correction changed. Close the editor and try again.");
        if (rows.Where((_, i) => i != editing).Any(x => x.Key.Equals(heard, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("That spoken phrase already has a correction.");
        var row = new KeyValuePair<string, string>(heard, written);
        if (editing < 0) rows.Add(row); else rows[editing] = row;
        return Serialize(rows);
    }

    internal static string Remove(string source, string heard, string written)
    {
        var rows = Read(source);
        int index = rows.FindIndex(x => x.Key.Equals(heard, StringComparison.OrdinalIgnoreCase) && x.Value == written);
        if (index < 0) throw new ArgumentException("That correction changed. Refresh and try again.");
        rows.RemoveAt(index);
        return Serialize(rows);
    }

    private static string Serialize(IEnumerable<KeyValuePair<string, string>> rows)
    {
        string candidate = string.Join('\n', rows.Select(x => x.Key + " => " + x.Value));
        if (candidate.Length > 4500) throw new ArgumentException("Corrections are too long.");
        PersonalizationRules.Parse(candidate);
        return candidate;
    }
}
