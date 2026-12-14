using System.IO;
using IvySay;
using Xunit;

namespace IvySay.Tests;

/// <summary>
/// Notes has to be reachable without the pill, and the two shipped shortcuts must not collide:
/// two RegisterHotKey calls for one id or one combination means only one of them ever fires, and
/// the failure is silent.
/// </summary>
public class NotesShortcutTests
{
    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "IvySay", "MainWindow.xaml.cs")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found");
    }

    [Fact]
    public void EveryHotkeyHasItsOwnId()
    {
        // Two RegisterHotKey calls sharing an id means the second silently replaces the first,
        // or only one of the two ever fires. The product ships exactly two shortcuts (undo and
        // dictation) plus the way back into the menu, and each must own a distinct id.
        string source = File.ReadAllText(Path.Combine(RepoRoot(), "IvySay", "MainWindow.xaml.cs"));
        var ids = System.Text.RegularExpressions.Regex.Matches(
            source, @"RegisterHotKey\(source\.Handle, (\w+),");
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (System.Text.RegularExpressions.Match match in ids)
            Assert.True(seen.Add(match.Groups[1].Value), $"{match.Groups[1].Value} is registered more than once");
        // The dictation id is chosen at runtime, so it is checked where it is defined.
        Assert.Contains("undoHotkeyId", seen);
        Assert.Contains("menuHotkeyId", seen);
        Assert.Contains("private int hotkeyId", source);
    }

    [Fact]
    public void NoShortcutOtherThanUndoAndTheMenuIsPreAssigned()
    {
        // The retired keys must not creep back in: the user is asked to choose their dictation
        // key, and the only keys that work before they do are undo (Oem3) and the menu.
        string root = RepoRoot();
        string source = File.ReadAllText(Path.Combine(root, "IvySay", "MainWindow.xaml.cs"));
        foreach (var retired in new[] { "selectionHotkeyId", "quickNoteHotkeyId", "modeHotkeyId", "notesHotkeyId" })
            Assert.DoesNotContain(retired, source);
        var preferences = new Preferences();
        Assert.False(ShortcutBinding.From(preferences).Valid);
        Assert.Equal(0xC0, preferences.UndoShortcutKey);
        Assert.Equal(0u, preferences.UndoShortcutModifiers);
    }

    [Fact]
    public void NotesIsReachableFromTheTrayAndThePillMenu()
    {
        string root = RepoRoot();
        Assert.Contains("Notes", File.ReadAllText(Path.Combine(root, "IvySay", "NotificationArea.cs")));
        Assert.Contains("OpenNotes", File.ReadAllText(Path.Combine(root, "IvySay", "MainWindow.xaml")));
    }

    [Fact]
    public void OpeningNotesNeverNeedsAFolderToHaveBeenChosen()
    {
        // The old Quick Notes path refused to run without a chosen folder. Neither doing so is
        // acceptable now: the folder is created before it is needed.
        string source = File.ReadAllText(Path.Combine(RepoRoot(), "IvySay", "MainWindow.xaml.cs"));
        Assert.DoesNotContain("choose a folder", source, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("NotesStore.EnsureFolder", source);
    }
}
