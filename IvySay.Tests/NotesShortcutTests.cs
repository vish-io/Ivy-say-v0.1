using System.IO;
using IvySay;
using Xunit;

namespace IvySay.Tests;

/// <summary>
/// Notes has to be reachable without the pill, and the shortcut that opens it must not be the
/// same key as the shortcut that records a quick note: two RegisterHotKey calls for one combination
/// means only one of them ever fires, and the failure is silent.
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
    public void EachShortcutUsesItsOwnKey()
    {
        string source = File.ReadAllText(Path.Combine(RepoRoot(), "IvySay", "MainWindow.xaml.cs"));
        // Every RegisterHotKey for the Ctrl+Alt+Win family must use a distinct virtual key.
        var keys = System.Text.RegularExpressions.Regex.Matches(
            source, @"RegisterHotKey\(source\.Handle, (\w+), [^,]*, (0x[0-9A-Fa-f]+)\)");
        var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (System.Text.RegularExpressions.Match match in keys)
        {
            string key = match.Groups[2].Value;
            string name = match.Groups[1].Value;
            Assert.False(seen.TryGetValue(key, out string? other),
                $"{name} and {other} both register {key}; only one of them will ever fire");
            seen[key] = name;
        }
        Assert.True(seen.ContainsKey("0x57"), "the notes shortcut is missing");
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
