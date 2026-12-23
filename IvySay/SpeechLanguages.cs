namespace IvySay;

// The eight dictation languages, not UI translations. Auto deliberately omits the provider
// language parameter so a mixed sentence is left to the engine instead of being forced into one
// language. Codes are allowlisted so arbitrary preference text is never sent to a provider.
internal sealed record SpeechLanguage(string Code, string Name, string EnglishName, string Culture, string FirstSentence, bool Rtl = false)
{
    // The picker shows the language in its own script; the English name remains the search term
    // so somebody who only knows "Arabic" can still find العربية. This is not a translation of
    // the interface, and the UI does not claim to be one.
    public string Display => Name == EnglishName ? Name : $"{Name} · {EnglishName}";
    public string Search => Name + " " + EnglishName;
}
internal static class SpeechLanguages
{
    internal static readonly SpeechLanguage[] All =
    {
        new("auto", "Detect automatically", "Detect automatically", "", "This is my first sentence with Ivy Say."),
        new("en", "English", "English", "en-US", "This is my first sentence with Ivy Say."),
        new("hi", "हिन्दी", "Hindi", "hi-IN", "यह Ivy Say के साथ मेरा पहला वाक्य है।"),
        new("pa", "ਪੰਜਾਬੀ", "Punjabi", "pa-IN", "ਇਹ Ivy Say ਨਾਲ ਮੇਰਾ ਪਹਿਲਾ ਵਾਕ ਹੈ।"),
        new("es", "Español", "Spanish", "es-ES", "Esta es mi primera frase con Ivy Say."),
        new("fr", "Français", "French", "fr-FR", "C'est ma première phrase avec Ivy Say."),
        new("ar", "العربية", "Arabic", "ar-SA", "هذه أول جملة لي مع Ivy Say.", true),
        new("he", "עברית", "Hebrew", "he-IL", "זה המשפט הראשון שלי עם Ivy Say.", true),
        new("ur", "اردو", "Urdu", "ur-PK", "یہ Ivy Say کے ساتھ میرا پہلا جملہ ہے۔", true)
    };
    internal static bool Supported(string? code) => All.Any(x => x.Code == code);
    internal static bool IsHint(string? code) => code != "auto" && Supported(code);
    internal static string? Prompt(string? code) => IsHint(code) ? code : null;
    internal static string? CultureFor(string? code) => All.FirstOrDefault(x => x.Code == code && x.Code != "auto")?.Culture;

    // Recent languages are suggestions, never a second allowlist: unknown codes fall out here,
    // duplicates collapse, and the list stays small enough for a picker.
    internal static List<string> Remember(IEnumerable<string>? recent, string code)
    {
        var result = new List<string>();
        if (IsHint(code)) result.Add(code);
        foreach (string item in recent ?? Array.Empty<string>())
            if (IsHint(item) && !result.Contains(item, StringComparer.Ordinal)) result.Add(item);
        return result.Take(5).ToList();
    }

    // Keep the first four choices in place and lift recent languages above the rest, so a
    // remembered choice is easy to reach without making the picker jump around for everyone.
    internal static IReadOnlyList<SpeechLanguage> Choices(IEnumerable<string>? recent)
    {
        var ordered = new List<SpeechLanguage>();
        ordered.AddRange(All.Take(4));
        foreach (string code in Remember(recent, "auto"))
        {
            var language = All.FirstOrDefault(x => x.Code == code);
            if (language != null && !ordered.Contains(language)) ordered.Add(language);
        }
        foreach (var language in All)
            if (!ordered.Contains(language)) ordered.Add(language);
        return ordered;
    }
    internal static bool IsRtl(string? code) => All.FirstOrDefault(x => x.Code == code)?.Rtl == true;
    internal static string SentenceFor(string? code) => All.FirstOrDefault(x => x.Code == code)?.FirstSentence ?? All[1].FirstSentence;

    // These are app-level evidence, not a claim about recognition accuracy: auto sends no language
    // hint, so Hinglish, Spanglish and Arabic/English mixtures are not forced into one language.
    internal static readonly string[] CodeSwitchExamples =
    {
        "kal meeting hai at 5 pm",
        "vamos a la office después",
        "هذا meeting الأسبوع"
    };
}
