namespace IvySay;

// Whisper language hints, not UI translations. Auto omits the provider language parameter.
// Codes are deliberately allowlisted so arbitrary preference text is never sent to a provider.
internal sealed record SpeechLanguage(string Code, string Name, bool Recent = false)
{
    public string Display => Recent ? Name + " · recent" : Name;
}
internal static class SpeechLanguages
{
    internal static readonly SpeechLanguage[] All = {
        new("auto", "Detect automatically"), new("en", "English"), new("hi", "Hindi"), new("pa", "Punjabi"),
        new("ar", "Arabic"), new("bn", "Bengali"), new("zh", "Chinese"), new("nl", "Dutch"),
        new("fr", "French"), new("de", "German"), new("gu", "Gujarati"), new("id", "Indonesian"),
        new("it", "Italian"), new("ja", "Japanese"), new("kn", "Kannada"), new("ko", "Korean"),
        new("ml", "Malayalam"), new("mr", "Marathi"), new("ne", "Nepali"), new("fa", "Persian"),
        new("pl", "Polish"), new("pt", "Portuguese"), new("ru", "Russian"), new("es", "Spanish"),
        new("ta", "Tamil"), new("te", "Telugu"), new("th", "Thai"), new("tr", "Turkish"),
        new("uk", "Ukrainian"), new("ur", "Urdu"), new("vi", "Vietnamese")
    };
    internal static bool Supported(string? code) => All.Any(x => x.Code == code);
    internal static bool IsHint(string? code) => code != "auto" && Supported(code);
    internal static IReadOnlyList<string> Remember(IEnumerable<string>? recent, string code) =>
        (IsHint(code) ? new[] { code } : Array.Empty<string>()).Concat(recent ?? Array.Empty<string>())
            .Where(IsHint).Distinct(StringComparer.Ordinal).Take(5).ToArray();
    internal static IReadOnlyList<SpeechLanguage> Choices(IEnumerable<string>? recent)
    {
        var selected = (recent ?? Array.Empty<string>()).Where(IsHint).Distinct(StringComparer.Ordinal).Take(5).ToArray();
        // Keep the original four indexes stable for existing bindings and automation.
        var first = All.Take(4).Select(x => selected.Contains(x.Code) ? x with { Recent = true } : x);
        var rest = All.Skip(4);
        var recentRest = selected.Select(code => All.First(x => x.Code == code))
            .Where(x => All.Take(4).All(firstItem => firstItem.Code != x.Code)).Select(x => x with { Recent = true });
        return first.Concat(recentRest).Concat(rest.Where(x => !selected.Contains(x.Code))).ToArray();
    }
}
