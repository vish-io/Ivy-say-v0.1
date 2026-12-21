using System.Text.Json;
using IvySay;
using Xunit;

namespace IvySay.Tests;

public class PreRollOfferTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DecisionIsOncePerInstallationAndPreservesKeeperChoice(bool accept)
    {
        var prefs = new Preferences { KeepMicrophoneReady = false };
        Assert.False(PreRollOffer.ShouldOffer(false, prefs));
        Assert.True(PreRollOffer.ShouldOffer(true, prefs));
        Assert.False(prefs.PreRollOfferSeen);
        PreRollOffer.RecordDecision(prefs, accept);
        var reloaded = Preferences.ParseExisting(JsonSerializer.Serialize(prefs));
        Assert.False(PreRollOffer.ShouldOffer(true, reloaded));
        Assert.Equal(accept, reloaded.PreRollEnabled);
        Assert.False(reloaded.KeepMicrophoneReady);
    }

    [Fact]
    public void OnlyComplaintSurfacesQueueTheOffer()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "IvySay", "MainWindow.xaml.cs"))) directory = directory.Parent;
        Assert.NotNull(directory);
        string window = File.ReadAllText(Path.Combine(directory!.FullName, "IvySay", "MainWindow.xaml.cs")).Replace("\r\n", "\n");
        string menu = File.ReadAllText(Path.Combine(directory.FullName, "IvySay", "MainWindow.xaml"));
        Assert.Contains("recovery.Closed += (_, _) => QueuePreRollOffer();", window);
        Assert.Contains("MissedFirstWordClicked(object sender, RoutedEventArgs e) => QueuePreRollOffer();", window);
        Assert.Contains("Missed the first word?", menu);
        Assert.Contains("SetStatus(\"Didn't catch that\", advice.Explanation, PillState.Problem);\n                    QueuePreRollOffer();", window);
        Assert.Equal(3, window.Split("QueuePreRollOffer();").Length - 1);
    }

    [Fact]
    public void MenuIsVisibleOnlyForAnAvailableIdleOffer()
    {
        var preferences = new Preferences();
        Assert.True(PreRollOffer.ShowMenu(preferences, recordingOrProcessing: false, offerPending: false));
        Assert.False(PreRollOffer.ShowMenu(preferences, recordingOrProcessing: true, offerPending: false));
        Assert.False(PreRollOffer.ShowMenu(preferences, recordingOrProcessing: false, offerPending: true));
        preferences.PreRollOfferSeen = true;
        Assert.False(PreRollOffer.ShowMenu(preferences, false, false));
        preferences.PreRollOfferSeen = false;
        preferences.PreRollEnabled = true;
        Assert.False(PreRollOffer.ShowMenu(preferences, false, false));
    }

    [Fact]
    public void AlreadyEnabledIsNeverOffered()
    {
        Assert.False(PreRollOffer.ShouldOffer(true, new Preferences { PreRollEnabled = true }));
    }
}
