using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace IvySay;

// GitHub lists by publication time, not version. Inspect every bounded page and
// compare numeric stable versions; never treat a truncated list as complete.
internal static class UpdateReleaseSelection
{
    internal const int PageSize = 100;
    internal const int MaxPages = 10;
    internal sealed record Page(int Count, Version? Highest);

    internal static Page ParsePage(ReadOnlySpan<byte> json)
    {
        using var doc = JsonDocument.Parse(json.ToArray());
        if (doc.RootElement.ValueKind != JsonValueKind.Array || doc.RootElement.GetArrayLength() > PageSize)
            throw new InvalidDataException("Invalid release list.");
        Version? highest = null;
        foreach (var entry in doc.RootElement.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object ||
                !entry.TryGetProperty("draft", out var draft) || draft.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
                !entry.TryGetProperty("prerelease", out var pre) || pre.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                throw new InvalidDataException("Invalid release entry.");
            if (draft.GetBoolean() || pre.GetBoolean()) continue;
            if (!entry.TryGetProperty("tag_name", out var tag) || tag.ValueKind != JsonValueKind.String) continue;
            string value = tag.GetString() ?? "";
            if (!Regex.IsMatch(value, @"^v(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)) ||
                !Version.TryParse(value[1..], out var v) || v.Major > 65534 || v.Minor > 65534 || v.Build > 65534) continue;
            if (highest == null || v > highest) highest = v;
        }
        return new Page(doc.RootElement.GetArrayLength(), highest);
    }
}
