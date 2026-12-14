using IvySay;
using Xunit;

namespace IvySay.Tests;

public class AppLabelsTests
{
    [Theory]
    [InlineData("whatsapp", "WhatsApp")]
    [InlineData("WhatsApp", "WhatsApp")]
    [InlineData("slack", "Slack")]
    [InlineData("msedge", "Edge")]
    [InlineData("Code", "VS Code")]
    [InlineData("notion", "Notion")]
    public void KnownAppsGetTheNamePeopleWrite(string process, string expected) =>
        Assert.Equal(expected, AppLabels.For(process));

    [Fact]
    public void UnknownAppsAreCapitalisedNotShouted()
    {
        Assert.Equal("Zerodha", AppLabels.For("zerodha"));
        Assert.Equal("My app", AppLabels.For("my app"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("../evil")]
    [InlineData("<script>")]
    public void MissingOrUnsafeNamesHaveNoChip(string? process) =>
        Assert.Null(AppLabels.For(process));

    [Fact]
    public void TheChipFallsBackToIvySayWhenTheAppIsUnknown()
    {
        // Entries saved before the app was recorded, and ones typed into a protected field,
        // have no app. The row still renders and says nothing it cannot know.
        var source = File.ReadAllText(Path.Combine(Repo(), "IvySay", "GardenWindow.xaml.cs"));
        Assert.Contains("AppLabels.For(entry.App) ?? \"Ivy Say\"", source);
        Assert.DoesNotContain("Text = \"Ivy Say\", Style = (Style)FindResource(\"ChipText\")", source);
    }

    private static string Repo()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "IvySay", "MainWindow.xaml.cs")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found");
    }
}
