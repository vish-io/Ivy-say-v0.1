using IvySay;
using Xunit;

namespace IvySay.Tests;

public class SpeechLanguagesTests
{
    [Fact]
    public void CatalogHasEightExplicitLanguagesPlusAuto()
    {
        Assert.Equal(8, SpeechLanguages.All.Count(x => x.Code != "auto"));
        Assert.Equal(new[] { "auto", "en", "hi", "pa", "es", "fr", "ar", "he", "ur" }, SpeechLanguages.All.Select(x => x.Code));
        Assert.Equal(9, SpeechLanguages.All.Select(x => x.Code).Distinct().Count());
        Assert.True(SpeechLanguages.IsHint("es"));
        Assert.False(SpeechLanguages.IsHint("auto"));
        Assert.False(SpeechLanguages.IsHint("../../private"));
        Assert.Null(SpeechLanguages.Prompt("xx"));
        Assert.Equal("es", SpeechLanguages.Prompt("es"));
    }

    [Fact]
    public void RightToLeftLanguagesAreMarkedAndHaveCultures()
    {
        Assert.Equal(new[] { "ar", "he", "ur" }, SpeechLanguages.All.Where(x => x.Rtl).Select(x => x.Code));
        Assert.Equal("ar-SA", SpeechLanguages.CultureFor("ar"));
        Assert.Equal("he-IL", SpeechLanguages.CultureFor("he"));
        Assert.Equal("العربية · Arabic", SpeechLanguages.All.Single(x => x.Code == "ar").Display);
        Assert.Equal("English", SpeechLanguages.All.Single(x => x.Code == "en").Display);
        Assert.Contains("Arabic", SpeechLanguages.All.Single(x => x.Code == "ar").Search);
        Assert.Equal(8, SpeechLanguages.All.Count(x => x.Code != "auto" && x.FirstSentence.Length > 0));
        Assert.All(SpeechLanguages.All, x => Assert.False(InsertionGuard.HasUnsafeCharacters(x.FirstSentence)));
        Assert.NotEqual(SpeechLanguages.SentenceFor("en"), SpeechLanguages.SentenceFor("hi"));
        Assert.Equal("هذه أول جملة لي مع Ivy Say.", SpeechLanguages.SentenceFor("ar"));
    }

    [Fact]
    public void RecentLanguagesAreHintsOnlyAndStaySmall()
    {
        Assert.Equal(new[] { "ar", "en", "es", "hi", "pa" }, SpeechLanguages.Remember(new[] { "en", "auto", "es", "xx", "hi", "es", "pa", "fr" }, "ar"));
        var preferences = Preferences.ParseExisting("""{"Language":"es","RecentLanguages":["ar","xx","ar"]}""");
        Assert.Equal("es", preferences.Language);
        Assert.Equal(new[] { "ar" }, preferences.RecentLanguages);
        Assert.Equal(new[] { "auto", "en", "hi", "pa", "ar", "es", "fr", "he", "ur" }, SpeechLanguages.Choices(preferences.RecentLanguages).Select(x => x.Code));
    }

    [Fact]
    public void PreferencesRejectUnknownLanguagesAndModes()
    {
        var preferred = Preferences.ParseExisting("""{"Language":"es","TranscriptionMode":"local"}""");
        Assert.Equal("es", preferred.Language);
        Assert.Equal("local", preferred.TranscriptionMode);
        var fallback = Preferences.ParseExisting("""{"Language":"xx","TranscriptionMode":"somewhere"}""");
        Assert.Equal("auto", fallback.Language);
        Assert.Equal("auto", fallback.TranscriptionMode);
        var oldFile = Preferences.ParseExisting("""{"Language":"pa"}""");
        Assert.Equal("pa", oldFile.Language);
        Assert.Equal("auto", oldFile.TranscriptionMode);
    }

    [Fact]
    public void CodeSwitchSamplesAreSafeAndAutoNeverForcesALanguage()
    {
        Assert.Null(SpeechLanguages.Prompt("auto"));
        foreach (string sample in SpeechLanguages.CodeSwitchExamples)
        {
            Assert.False(InsertionGuard.HasUnsafeCharacters(sample));
            Assert.False(sample.Contains('\u202A'));
            Assert.False(sample.Contains('\u202E'));
        }
        Assert.False(TextDirection.IsRightToLeft("kal meeting hai at 5 pm"));
        Assert.False(TextDirection.IsRightToLeft("vamos a la office después"));
        Assert.True(TextDirection.IsRightToLeft("هذا meeting الأسبوع"));
    }
}
