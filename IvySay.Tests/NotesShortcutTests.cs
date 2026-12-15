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
    public void EveryHotkeyIdIsDifferent()
    {
        // Two hotkeys sharing an id means the second silently replaces the first: only one of the
        // two ever fires, and nothing reports it. The product ships undo, dictation and the way
        // back into the menu, and each has to own a number of its own.
        string source = File.ReadAllText(Path.Combine(RepoRoot(), "IvySay", "MainWindow.xaml.cs"));
        var declared = System.Text.RegularExpressions.Regex.Matches(
            source, @"(\w*[hH]otkeyId|hotkeyId)\s*=\s*(\d+)");
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (System.Text.RegularExpressions.Match match in declared)
        {
            string id = match.Groups[2].Value;
            Assert.False(values.TryGetValue(id, out string? other),
                $"{match.Groups[1].Value} and {other} both use hotkey id {id}; only one of them will ever fire");
            values[id] = match.Groups[1].Value;
        }
        // Undo, the menu, and the first of the two ids dictation alternates between (its partner
        // is the other branch of the same expression, so it is not an assignment here).
        Assert.Equal(5, values.Count);
        Assert.Contains("actionsHotkeyId", values.Values);
        Assert.Contains("commandHotkeyId", values.Values);
        Assert.Contains("undoHotkeyId", values.Values);
        Assert.Contains("menuHotkeyId", values.Values);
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
        Assert.Equal(0, preferences.CommandShortcutKey);
        Assert.Equal(0, preferences.ActionsShortcutKey);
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
        // The store creates the folder on its way to a note; MainWindow only has to not ask.
        Assert.Contains("public static string EnsureFolder", File.ReadAllText(Path.Combine(RepoRoot(), "IvySay", "NotesStore.cs")));
    }
}
