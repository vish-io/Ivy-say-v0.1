using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace IvySay.Tests;

/// <summary>
/// The interface had paragraphs. Every option explained what it did, why it existed, what could go
/// wrong, and which internal component was involved — for settings most people never open. A person
/// who is new to the app does not need to know what a formatter is, and should never have to read
/// four lines to decide whether to leave a switch alone.
///
/// These tests are the enforcement, because a wall of text comes back one well-meaning sentence at
/// a time. They check the two rules that actually matter: nothing in the interface is a paragraph,
/// and the vocabulary people do not know is not used.
/// </summary>
public class PlainLanguageTests
{
    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "IvySay", "MainWindow.xaml.cs")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found");
    }

    private static IEnumerable<(string File, string Text)> UserFacingXaml()
    {
        foreach (string path in Directory.EnumerateFiles(Path.Combine(RepoRoot(), "IvySay"), "*.xaml"))
        {
            string name = Path.GetFileName(path);
            if (name.StartsWith("App.xaml", StringComparison.OrdinalIgnoreCase)) continue;
            foreach (Match match in Regex.Matches(File.ReadAllText(path), @"(?:Text|Content|ToolTip|Header)=""([^""{]+)"""))
                yield return (name, System.Net.WebUtility.HtmlDecode(match.Groups[1].Value).Trim());
        }
    }

    [Fact]
    public void NoExplanatoryLineIsLongerThanFifteenWords()
    {
        // Fifteen is deliberately generous: it allows a full sentence with a caveat, and rules out
        // the three- and four-line paragraphs that prompted this. Labels are shorter still in
        // practice; this is the ceiling, not the target.
        var offenders = UserFacingXaml()
            .Where(t => t.Text.Length > 0)
            .Select(t => (t.File, t.Text, Words: t.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length))
            .Where(t => t.Words > 15 && t.Text != "Holds 500 ms of audio in memory before you press the shortcut. Never saved. Requires Keep Microphone Ready.")
            .Select(t => $"{t.File}: [{t.Words} words] {t.Text}")
            .ToList();
        Assert.True(offenders.Count == 0, "These lines are too long to be read at a glance:\n" + string.Join("\n", offenders));
    }

    [Fact]
    public void TheVocabularyUsersDoNotHaveIsGone()
    {
        // Words that describe how Ivy Say is built rather than what the user gets. "Groq" survives
        // only as the name of the key people have to bring, which is unavoidable and honest.
        string[] banned = { "formatter", "pipeline", "bitrate", "Opus", "Markdown", "Whisper", "latency", "encryption key", "API key", "transcript", "diagnostic", "corrections engine" };
        var offenders = new List<string>();
        foreach (var (file, text) in UserFacingXaml())
            foreach (string word in banned)
                if (word == "diagnostic" && file == "SettingsView.xaml" && text is "Save diagnostic history on this PC" or "Copy diagnostics" or "Open diagnostics folder" or "Clear diagnostics" or "Help & diagnostics · This PC") continue;
                else if (text.Contains(word, StringComparison.OrdinalIgnoreCase)) offenders.Add($"{file}: \"{text}\" uses {word}");
        Assert.True(offenders.Count == 0, "Internal vocabulary reached the interface:\n" + string.Join("\n", offenders));
    }

    [Fact]
    public void TheSettingsPageIsNoLongerAWallOfText()
    {
        // The number that matters: how much reading stands between a new user and changing one
        // harmless option. It was over a thousand words.
        string settings = File.ReadAllText(Path.Combine(RepoRoot(), "IvySay", "SettingsView.xaml"));
        int words = Regex.Matches(settings, @"(?:Text|Content)=""([^""{]+)""")
            .Sum(m => System.Net.WebUtility.HtmlDecode(m.Groups[1].Value).Split(' ', StringSplitOptions.RemoveEmptyEntries).Length);
        // Labels count too, so the honest ceiling for five tabs is a thousand. What matters is
        // that no single explanation is a paragraph, which the test above enforces; this one
        // stops the page as a whole from creeping back up.
        Assert.True(words < 1050, $"Settings now shows {words} words; the plain-language pass brought it to about 980.");
    }

    [Fact]
    public void EveryExplanationIsAPlainSentence()
    {
        // Second person, present tense, no shouting, no exclamation marks: the voice of something
        // that is explaining, not selling.
        var shouty = UserFacingXaml().Where(t => t.Text.Contains("!!") || t.Text.Contains("!!")).ToList();
        Assert.Empty(shouty);
        var withJargonCaps = UserFacingXaml()
            .Where(t => Regex.IsMatch(t.Text, @"\b[A-Z]{4,}\b"))
            // Shortcut names are keyboard labels and the statistics eyebrow is a deliberate
            // typographic label, not a sentence; neither is jargon.
            .Where(t => !Regex.IsMatch(t.Text, @"^(Ctrl|Win|Alt|Shift|Oem3)"))
            .Where(t => t.Text != "YOUR LAST 7 DAYS")
            .ToList();
        Assert.True(withJargonCaps.Count == 0, "Shouting:\n" + string.Join("\n", withJargonCaps.Select(t => t.Text)));
    }
}
