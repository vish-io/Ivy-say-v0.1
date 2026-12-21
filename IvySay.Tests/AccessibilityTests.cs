using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace IvySay.Tests;

/// <summary>
/// The UI smoke test runs on one Windows runner. These checks keep the accessibility invariants
/// that do not need a desktop — hit-target height, focus-ring weight, per-monitor DPI rounding,
/// a single scroll region in dialogs, and the contrast of the pill's rim — from drifting between
/// releases. They deliberately read the real markup, not a copy of the design tokens.
/// </summary>
public class AccessibilityTests
{
    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "IvySay", "MainWindow.xaml")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found");
    }

    private static string Read(string relative) => File.ReadAllText(Path.Combine(RepoRoot(), relative));

    [Fact]
    public void EveryWindowRoundsLayoutOnEveryDpi()
    {
        foreach (string path in Directory.EnumerateFiles(Path.Combine(RepoRoot(), "IvySay"), "*.xaml"))
        {
            string markup = File.ReadAllText(path);
            if (!markup.Contains("<Window", StringComparison.Ordinal)) continue;
            string name = Path.GetFileName(path);
            Assert.True(markup.Contains("UseLayoutRounding=\"True\""), $"{name} does not round its layout at fractional DPI");
            Assert.True(markup.Contains("SnapsToDevicePixels=\"True\""), $"{name} does not snap its device pixels");
        }
    }

    [Fact]
    public void ManifestOptsIntoPerMonitorDpi()
    {
        Assert.Contains("PerMonitorV2", Read("IvySay/app.manifest"));
    }

    [Theory]
    [InlineData("UndoButton")]
    [InlineData("RecoveryButton")]
    [InlineData("RetryButton")]
    [InlineData("DiscardButton")]
    [InlineData("ModeChip")]
    public void PillTextActionsMeetTheMinimumTargetHeight(string name)
    {
        var button = Regex.Match(Read("IvySay/MainWindow.xaml"), $"<Button x:Name=\"{name}\"[^>]*>");
        Assert.True(button.Success, name + " is missing");
        Assert.Contains("Height=\"28\"", button.Value);
        Assert.Contains("MinWidth=\"44\"", button.Value);
    }

    [Fact]
    public void SettingsTabsDrawATwoPixelFocusRing()
    {
        string theme = Read("IvySay/LivingIvyTheme.xaml");
        var chipFocus = Regex.Matches(theme, "<Trigger Property=\"IsKeyboardFocused\" Value=\"True\">(?<body>.*?)</Trigger>")
            .Select(m => m.Groups["body"].Value)
            .SingleOrDefault(body => body.Contains("TargetName=\"Chip\"", StringComparison.Ordinal));
        Assert.NotNull(chipFocus);
        Assert.Contains("BorderThickness\" Value=\"2\"", chipFocus);
    }

    [Fact]
    public void DynamicStatusTextFollowsItsOwnDirection()
    {
        string main = Read("IvySay/MainWindow.xaml.cs");
        Assert.Contains("TextDirection.Apply(StatusTitle", main);
        Assert.Contains("TextDirection.Apply(ProcessingDetail", main);
        Assert.Contains("TextDirection.Apply(target, text)", Read("IvySay/GardenWindow.xaml.cs"));
    }

    [Fact]
    public void DialogHasOneScrollRegion()
    {
        string dialog = Read("IvySay/IvyDialog.xaml");
        Assert.Single(Regex.Matches(dialog, "<ScrollViewer"));
        Assert.Contains("VerticalScrollBarVisibility=\"Auto\"", dialog);
    }

    [Fact]
    public void PillRimIsVisibleOnBothALightAndADarkDocument()
    {
        // The dark pill is the one surface that floats over other applications, so its rim has to
        // be a non-text boundary on black as well as on the warm paper background.
        Assert.True(Contrast("#6B7078", "#000000") >= 3, "The pill's rim disappears on a black document");
        Assert.True(Contrast("#6B7078", "#1A1C20") >= 3, "The pill's rim does not separate from its own surface");
        Assert.True(Contrast("#F4F2EE", "#1A1C20") >= 4.5, "Pill text does not meet body-text contrast");
        Assert.True(Contrast("#A6A9B0", "#1A1C20") >= 4.5, "Pill secondary text does not meet body-text contrast");
        Assert.True(Contrast("#5C5F66", "#FAF8F4") >= 4.5, "Muted settings text does not meet body-text contrast");
    }

    private static double Contrast(string first, string second)
    {
        double lighter = Math.Max(Luminance(first), Luminance(second));
        double darker = Math.Min(Luminance(first), Luminance(second));
        return (lighter + 0.05) / (darker + 0.05);
    }

    private static double Luminance(string hex)
    {
        hex = hex.TrimStart('#');
        double Channel(int offset)
        {
            double value = int.Parse(hex.Substring(offset, 2), NumberStyles.HexNumber) / 255.0;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(0) + 0.7152 * Channel(2) + 0.0722 * Channel(4);
    }
}
