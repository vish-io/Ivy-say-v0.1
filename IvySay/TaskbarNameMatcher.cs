using System.Text.RegularExpressions;

namespace IvySay;

// Match words and runs of initials, so a spoken abbreviation such as "VS Code" can match
// an accessible name such as "Visual Studio Code" without an app-specific lookup table.
// Multiple candidates are never resolved by guessing.
internal static class TaskbarNameMatcher
{
    private static string[] Words(string value) => Regex.Matches(value.ToLowerInvariant(), @"[\p{L}\p{N}]+", RegexOptions.CultureInvariant).Select(m => m.Value).ToArray();
    internal static bool Matches(string request, string accessibleName)
    {
        if (string.IsNullOrWhiteSpace(request) || string.IsNullOrWhiteSpace(accessibleName) || request.Length > 80 || accessibleName.Length > 200) return false;
        var sought = Words(request); var actual = Words(accessibleName);
        if (sought.Length is < 1 or > 8 || actual.Length is < 1 or > 30) return false;
        bool Match(int i, int j)
        {
            if (i == sought.Length) return true; // Taskbar names can append window status.
            if (j == actual.Length) return false;
            if (sought[i] == actual[j] && Match(i + 1, j + 1)) return true;
            if (sought[i].Length < 2 || sought[i].Length > 6 || j + sought[i].Length > actual.Length) return false;
            for (int k = 0; k < sought[i].Length; k++) if (actual[j + k][0] != sought[i][k]) return false;
            return Match(i + 1, j + sought[i].Length);
        }
        return Match(0, 0);
    }
}
