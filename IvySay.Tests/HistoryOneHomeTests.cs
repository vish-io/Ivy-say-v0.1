using Xunit;

namespace IvySay.Tests;

/// <summary>
/// History used to have two homes: a separate window and the Garden page. The page is the only
/// one now, and it has to keep the capabilities the window had — encrypted-by-default copy,
/// per-entry playback with privacy guards, three deletion scopes, focus on entry, and Escape back
/// to Home — without bringing a second window back.
/// </summary>
public class HistoryOneHomeTests
{
    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "IvySay", "GardenWindow.xaml"))) directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found");
    }

    private static string Read(string relative) => File.ReadAllText(Path.Combine(RepoRoot(), relative));

    [Fact]
    public void TheGardenPageIsTheOnlyHistoryHome()
    {
        Assert.False(File.Exists(Path.Combine(RepoRoot(), "IvySay", "HistoryWindow.xaml")));
        Assert.False(File.Exists(Path.Combine(RepoRoot(), "IvySay", "HistoryWindow.xaml.cs")));
        string main = Read("IvySay/MainWindow.xaml.cs");
        Assert.DoesNotContain("new HistoryWindow", main);
        Assert.Contains("garden.ShowHistoryPage()", main);
        string garden = Read("IvySay/GardenWindow.xaml.cs");
        Assert.Contains("internal void ShowHistoryPage()", garden);
        Assert.Contains("_ = LoadHistoryAsync()", garden);
        Assert.DoesNotContain("HistoryWindow", garden);
    }

    [Fact]
    public void ThePageKeepsPlaybackPrivacyAndAllThreeDeletionScopes()
    {
        string garden = Read("IvySay/GardenWindow.xaml.cs");
        Assert.Contains("ToggleHistoryPlayback", garden);
        Assert.Contains("StopHistoryPlayback", garden);
        Assert.Contains("CryptographicOperations.ZeroMemory", garden);
        Assert.Contains("HistoryEntry.AudioExplanation(entry)", garden);
        Assert.Contains("Save your dictations privately on this PC?", garden);
        Assert.Contains("DictationHistory.DeleteAsync", garden);
        Assert.Contains("DictationHistory.ClearAsync", garden);
        Assert.Contains("DictationHistory.ClearAudioAsync", garden);

        string markup = Read("IvySay/GardenWindow.xaml");
        Assert.Contains("x:Name=\"HistoryStatus\"", markup);
        Assert.Contains("x:Name=\"HistoryToggle\"", markup);
        Assert.Contains("x:Name=\"HistoryAudio\"", markup);
        Assert.Contains("Click=\"ToggleHistoryAudio\"", markup);
    }

    [Fact]
    public void HistoryTakesFocusAndEscapeReturnsToHome()
    {
        string garden = Read("IvySay/GardenWindow.xaml.cs");
        Assert.Contains("historyFocusPending", garden);
        Assert.Contains("FocusHistory()", garden);
        Assert.Contains("if (currentPage == HistoryIndex) { ShowPage(0); NavHistory.Focus(); }", garden);
        Assert.Contains("historyFirstAction", garden);

        string markup = Read("IvySay/GardenWindow.xaml");
        Assert.Contains("x:Name=\"HistoryHeading\"", markup);
        Assert.Contains("Focusable=\"True\"", markup);
        Assert.Contains("AutomationProperties.LiveSetting=\"Polite\"", markup);
    }

    [Fact]
    public void SettingsLinksToTheOneHistoryHomeWithoutDuplicatingItsControls()
    {
        string settings = Read("IvySay/SettingsView.xaml");
        Assert.Contains("x:Name=\"OpenHistoryButton\"", settings);
        Assert.Contains("Content=\"Open History\"", settings);
        Assert.Contains("Click=\"OpenHistory\"", settings);
        // The switches, retention picker and audio opt-in have one home: the History page.
        foreach (string moved in new[] { "HistoryEnabled", "HistoryAudioEnabled", "HistoryDays", "HistoryOptions" })
            Assert.DoesNotContain(moved, settings);
        string code = Read("IvySay/SettingsView.xaml.cs");
        foreach (string moved in new[] { "HistoryEnabled", "HistoryAudioEnabled", "HistoryDays", "HistoryOptions", "DictationHistory" })
            Assert.DoesNotContain(moved, code);
        Assert.DoesNotContain("Save your dictations privately", code);
        Assert.DoesNotContain("Also save the audio", code);
        Assert.Contains("OpenHistoryRequested", code);
        Assert.Contains("page.OpenHistoryRequested = ShowHistory", Read("IvySay/MainWindow.xaml.cs"));
        Assert.Contains("ShowHistoryPage", Read("IvySay/MainWindow.xaml.cs"));
    }

    [Fact]
    public void TheSidebarDoesNotShowAFreePlanLabel()
    {
        string garden = Read("IvySay/GardenWindow.xaml");
        Assert.DoesNotContain("PlanTitle", garden);
        Assert.DoesNotContain("Text=\"Free\"", garden);
        Assert.Contains("x:Name=\"PlanWords\"", garden);
        Assert.DoesNotContain("PlanTitle", Read("IvySay/GardenWindow.xaml.cs"));
    }
}
