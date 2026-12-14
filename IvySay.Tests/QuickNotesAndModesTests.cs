using IvySay;
using Xunit;
public class QuickNotesAndModesTests
{
    [Fact] public void ModesAreWhitelistedAndCycle()
    {
        Assert.Equal("clean", FormattingModes.Normalize("other"));
        Assert.Equal("concise", FormattingModes.Next("clean"));
        Assert.Equal("structured", FormattingModes.Next("concise"));
        Assert.Equal("clean", FormattingModes.Next("structured"));
        var p = new Preferences(); Assert.False(p.QuickNotesEnabled); Assert.True(p.StatusSounds);
    }
    [Fact] public void QuickNotesHasNoSwitchLeftToTurnOn()
    {
        // The separate Quick Notes recording had exactly one entry point, a shortcut that is gone.
        // A switch for an unreachable feature is worse than no switch, so the setting is retired
        // and the notes window is the only door: open it and dictate into it.
        string root = RepoRoot();
        Assert.DoesNotContain("QuickNotesEnabled.IsChecked", File.ReadAllText(Path.Combine(root, "IvySay", "SettingsWindow.xaml.cs")));
        Assert.DoesNotContain("QuickNotesEnabled", File.ReadAllText(Path.Combine(root, "IvySay", "SettingsWindow.xaml")));
        // Direct streaming into a note still appends as it goes; what must be gone is the
        // separate inbox.md recording.
        Assert.DoesNotContain("QuickNotes.AppendAsync", File.ReadAllText(Path.Combine(root, "IvySay", "MainWindow.xaml.cs")));
        Assert.False(File.Exists(Path.Combine(root, "IvySay", "QuickNotes.cs")));
        Assert.False(new Preferences().QuickNotesEnabled);
    }

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "IvySay", "MainWindow.xaml.cs")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found");
    }
}
