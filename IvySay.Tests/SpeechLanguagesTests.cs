using IvySay;
using Xunit;

public class SpeechLanguagesTests
{
    [Fact]
    public void CatalogIsBoundedUniqueAndPreservesPreviousLanguages()
    {
        Assert.True(SpeechLanguages.All.Length >= 26);
        Assert.Equal(SpeechLanguages.All.Length, SpeechLanguages.All.Select(x => x.Code).Distinct().Count());
        Assert.Equal(new[] { "auto", "en", "hi", "pa" }, SpeechLanguages.Choices(null).Take(4).Select(x => x.Code));
        Assert.False(SpeechLanguages.IsHint("auto"));
        Assert.False(SpeechLanguages.IsHint("../../private"));
        Assert.True(SpeechLanguages.IsHint("es"));
    }
    [Fact]
    public void RecentLanguagesAreDeduplicatedBoundedAndUntrustedValuesAreRemoved()
    {
        var result = SpeechLanguages.Remember(new[] { "en", "auto", "es", "xx", "hi", "es", "pa", "fr" }, "ar");
        Assert.Equal(new[] { "ar", "en", "es", "hi", "pa" }, result);
        Assert.True(SpeechLanguages.Choices(result).Single(x => x.Code == "ar").Recent);
        Assert.Equal(new[] { "ar", "es" }, SpeechLanguages.Choices(result).Skip(4).Take(2).Select(x => x.Code));
    }
    [Fact]
    public void PreferencesKeepSupportedLanguageAndFilterUnknownRecents()
    {
        var p = Preferences.ParseExisting("""{"Language":"es","RecentLanguages":["ar","xx","ar"]}""");
        Assert.Equal("es", p.Language);
        Assert.Equal(new[] { "ar" }, p.RecentLanguages);
    }
}
