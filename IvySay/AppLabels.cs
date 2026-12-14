namespace IvySay;

// Process names are what Windows calls an app ("whatsapp", "Code", "chrome"); these are the
// names a person writes on a chip ("WhatsApp", "VS Code", "Chrome"). Unknown apps keep their
// own name with the first letter capitalised, so a chip never reads "slack".
internal static class AppLabels
{
    private static readonly Dictionary<string, string> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        ["whatsapp"] = "WhatsApp",
        ["slack"] = "Slack",
        ["discord"] = "Discord",
        ["telegram"] = "Telegram",
        ["teams"] = "Teams",
        ["ms-teams"] = "Teams",
        ["code"] = "VS Code",
        ["notepad"] = "Notepad",
        ["chrome"] = "Chrome",
        ["msedge"] = "Edge",
        ["firefox"] = "Firefox",
        ["brave"] = "Brave",
        ["opera"] = "Opera",
        ["word"] = "Word",
        ["excel"] = "Excel",
        ["powerpnt"] = "PowerPoint",
        ["outlook"] = "Outlook",
        ["winword"] = "Word",
        ["notion"] = "Notion",
        ["obsidian"] = "Obsidian",
        ["windowsterminal"] = "Terminal",
        ["wt"] = "Terminal",
        ["explorer"] = "File Explorer",
        ["gmail"] = "Gmail",
    };

    // The label for a stored process name, or null when the entry has none.
    public static string? For(string? process)
    {
        string? normalized = AppContextData.Normalize(process);
        if (string.IsNullOrWhiteSpace(normalized)) return null;
        if (Known.TryGetValue(normalized, out var label)) return label;
        return char.ToUpperInvariant(normalized[0]) + normalized[1..];
    }
}
