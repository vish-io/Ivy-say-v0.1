using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace IvySay;

// The formatter only sees approved descriptions and opaque markers; expansion values remain local.
internal sealed class SmartSnippets
{
    private readonly Dictionary<string, string> markers = new(StringComparer.Ordinal);
    public string PromptData { get; }
    public SmartSnippets(IReadOnlyList<KeyValuePair<string, string>> entries)
    {
        var sb = new StringBuilder();
        foreach (var entry in entries)
        {
            string marker = "IVYSNIP" + Convert.ToHexString(RandomNumberGenerator.GetBytes(12)) + "END";
            markers.Add(marker, entry.Value);
            sb.Append("<snippet marker=\"").Append(marker).Append("\">").Append(SecurityElement.Escape(entry.Key)).AppendLine("</snippet>");
        }
        PromptData = sb.ToString();
    }
    // Fail closed on malformed, invented, or repeated markers; never leak marker text to the target.
    public bool TryExpand(string formatted, out string expanded, out bool matched)
    {
        expanded = formatted; matched = false;
        var matches = Regex.Matches(formatted, @"IVYSNIP[A-Za-z0-9]*END", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match match in matches)
        {
            if (!markers.ContainsKey(match.Value) || !seen.Add(match.Value)) return false;
        }
        string remainder = Regex.Replace(formatted, @"IVYSNIP[A-Za-z0-9]*END", "", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
        if (remainder.Contains("IVYSNIP", StringComparison.OrdinalIgnoreCase)) return false;
        foreach (Match match in matches) expanded = expanded.Replace(match.Value, markers[match.Value], StringComparison.Ordinal);
        matched = matches.Count > 0;
        return true;
    }
}
