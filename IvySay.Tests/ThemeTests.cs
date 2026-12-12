using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace IvySay.Tests;

/// <summary>
/// Guards the obsidian shadcn design system. These tests run on CI without a desktop,
/// so they inspect the markup and code instead of rendering pixels.
/// </summary>
public class ThemeTests
{
    private static readonly string[] Windows =
    {
        "MainWindow.xaml", "SettingsWindow.xaml", "IvyDialog.xaml", "ReviewWindow.xaml",
        "RecoveryWindow.xaml", "ComparisonWindow.xaml", "CommandReviewWindow.xaml", "HistoryWindow.xaml",
    };

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "IvySay", "ObsidianTheme.xaml"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found");
    }

    private static string Read(string relative) => File.ReadAllText(Path.Combine(RepoRoot(), relative));

    [Fact]
    public void ThemeDefinesTheShadcnTokenSet()
    {
        var doc = XDocument.Parse(Read("IvySay/ObsidianTheme.xaml"));
        var keys = doc.Root!.Elements().Select(e => (string?)e.Attribute(XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml"))).Where(k => k != null).ToHashSet();
        foreach (var token in new[] { "background", "foreground", "card", "popover", "primary", "primaryForeground", "secondary", "muted", "mutedForeground", "accent", "destructive", "border", "input", "ring" })
            Assert.Contains(token, keys);
    }

    [Fact]
    public void EveryWindowMergesTheObsidianTheme()
    {
        foreach (var window in Windows.Where(w => w != "MainWindow.xaml"))
        {
            var markup = Read("IvySay/" + window);
            Assert.Contains("ObsidianTheme.xaml", markup);
            Assert.DoesNotContain("NightGlowTheme.xaml", markup);
        }
    }

    [Fact]
    public void NoWindowHardCodesANonObsidianColour()
    {
        // The allowed literals are exactly the token values from ObsidianTheme.xaml.
        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "#000000", "#09090B", "#18181B", "#27272A", "#3F3F46", "#52525B",
            "#A1A1AA", "#71717A", "#FAFAFA", "#F87171", "#FEE2E2", "#7F1D1D",
            "#4ADE80", "#FBBF24", "#08090C", "#1F1F23",
        };
        foreach (var window in Windows)
        {
            foreach (Match match in Regex.Matches(Read("IvySay/" + window), "#[0-9A-Fa-f]{6,8}"))
                Assert.True(allowed.Contains(match.Value), $"{window} hard-codes {match.Value}, which is outside the obsidian palette");
        }
    }

    [Fact]
    public void ThemeHasNoGradientsOrShadows()
    {
        var markup = Read("IvySay/ObsidianTheme.xaml");
        foreach (var banned in new[] { "Gradient", "DropShadow", "BlurEffect" })
            Assert.DoesNotContain(banned, markup);
        Assert.DoesNotContain("GradientStop", Read("IvySay/MainWindow.xaml"));
        Assert.DoesNotContain("DropShadowEffect", Read("IvySay/MainWindow.xaml"));
    }

    [Fact]
    public void PillAndItsMenuAreFlatObsidian()
    {
        var markup = Read("IvySay/MainWindow.xaml");
        var pill = Regex.Match(markup, "<Border x:Name=\"PillSurface\"[^>]*>").Value;
        Assert.Contains("Canvas.Left=\"0\"", pill);
        Assert.Contains("BorderBrush=\"#3F3F46\"", pill);
        Assert.DoesNotContain("Gradient", markup);
        Assert.DoesNotContain("DropShadowEffect", markup);
        // The popover menu uses the shadcn dropdown geometry: radius 8, 4px padding, no shadow.
        Assert.Contains("HasDropShadow=\"False\"", markup);
        // No backdrop band: it was an 18px black strip wider than the bar and read as a bug.
        Assert.DoesNotContain("TopBand", markup);
        Assert.Contains("CornerRadius=\"8\" Padding=\"{TemplateBinding Padding}\"", markup);
    }

    [Fact]
    public void EveryRadiusStaysInTheObsidianScale()
    {
        // shadcn radii are small. Anything rounded past 14px reads as a bubble, not a control.
        var offenders = new List<string>();
        foreach (var window in Windows)
            foreach (Match radius in Regex.Matches(Read("IvySay/" + window), "CornerRadius=\"([0-9,]+)\""))
                foreach (var part in radius.Groups[1].Value.Split(','))
                    if (int.Parse(part) > 14) offenders.Add($"{window}:{radius.Groups[1].Value}");
        Assert.True(offenders.Count == 0, "Corner radii outside the obsidian scale: " + string.Join(", ", offenders));
    }

    [Fact]
    public void CodePaintedColoursComeFromThePalette()
    {
        foreach (var file in new[] { "IvySay/MainWindow.xaml.cs", "IvySay/SettingsWindow.xaml.cs" })
            Assert.DoesNotContain("ColorConverter.ConvertFromString", Read(file));
        var palette = Read("IvySay/Palette.cs");
        Assert.Contains("Card = FromHex(0x09090B)", palette);
        Assert.Contains("Foreground = FromHex(0xFAFAFA)", palette);
    }

    [Fact]
    public void TrayMenuUsesTheObsidianPalette()
    {
        var tray = Read("IvySay/NotificationArea.cs");
        Assert.Contains("Surface = Drawing.Color.FromArgb(9, 9, 11)", tray);
        Assert.Contains("Glyph = Drawing.Color.FromArgb(161, 161, 170)", tray);
        // The old mint accent must not come back.
        Assert.DoesNotContain("FromArgb(52, 211, 153)", tray);
        Assert.DoesNotContain("FromArgb(90, 240, 179)", tray);
    }

    [Fact]
    public void KineticBackdropIsMonochrome()
    {
        var grid = Read("IvySay/KineticGrid.cs");
        Assert.DoesNotContain("74, 158, 255", grid);
        Assert.Contains("Color.FromRgb(0, 0, 0)", grid);
    }

    [Fact]
    public void ThemeAndPaletteAgreeOnTheCoreTokens()
    {
        var theme = Read("IvySay/ObsidianTheme.xaml");
        var palette = Read("IvySay/Palette.cs");
        foreach (var (token, hex) in new[] { ("background", "0x000000"), ("card", "0x09090B"), ("foreground", "0xFAFAFA"), ("secondary", "0x27272A"), ("mutedForeground", "0xA1A1AA"), ("input", "0x3F3F46") })
        {
            Assert.Contains($"x:Key=\"{token}\"", theme);
            Assert.Contains(hex, palette);
        }
    }
}
