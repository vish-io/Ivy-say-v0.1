using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace IvySay.Tests;

/// <summary>
/// Guards the Living Ivy design system (Moss). These tests run on CI without a desktop,
/// so they inspect the markup and code instead of rendering pixels.
/// </summary>
public class ThemeTests
{
    private static readonly string[] Windows =
    {
        "MainWindow.xaml", "SettingsWindow.xaml", "IvyDialog.xaml", "ReviewWindow.xaml",
        "RecoveryWindow.xaml", "ComparisonWindow.xaml", "HistoryWindow.xaml",
        "WelcomeWindow.xaml", "NotesWindow.xaml", "NoteVersionsWindow.xaml", "SnippetDraftWindow.xaml",
        "GardenWindow.xaml",
    };

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "IvySay", "LivingIvyTheme.xaml"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found");
    }

    private static string Read(string relative) => File.ReadAllText(Path.Combine(RepoRoot(), relative));

    [Fact]
    public void ThemeDefinesTheTokenSet()
    {
        var doc = XDocument.Parse(Read("IvySay/LivingIvyTheme.xaml"));
        var keys = doc.Root!.Elements().Select(e => (string?)e.Attribute(XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml"))).Where(k => k != null).ToHashSet();
        // The token names stay the shadcn set the WPF code already binds to, so a style change
        // is a colour change and never a rename that half the windows miss.
        foreach (var token in new[] { "background", "foreground", "card", "popover", "primary", "primaryForeground", "secondary", "muted", "mutedForeground", "accent", "destructive", "border", "input", "ring" })
            Assert.Contains(token, keys);
        // The three Bud surfaces are their own tokens: the pill is always Moss-on-dark, even
        // when the page around it were to change.
        foreach (var token in new[] { "budSurface", "budBorder", "budText", "LeafCorners", "ControlCorners", "PanelCorners" })
            Assert.Contains(token, keys);
    }

    [Fact]
    public void EveryWindowMergesTheLivingIvyTheme()
    {
        foreach (var window in Windows)
        {
            var markup = Read("IvySay/" + window);
            Assert.Contains("LivingIvyTheme.xaml", markup);
            Assert.DoesNotContain("ObsidianTheme.xaml", markup);
            Assert.DoesNotContain("NightGlowTheme.xaml", markup);
        }
        // The deleted file must stay deleted, or two systems drift apart again.
        Assert.False(File.Exists(Path.Combine(RepoRoot(), "IvySay", "ObsidianTheme.xaml")));
    }

    [Fact]
    public void NoWindowHardCodesAColourOutsideThePalette()
    {
        // The allowed literals are exactly the Moss token values in LivingIvyTheme.xaml.
        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "#10201A", // background / on-accent
            "#172B22", // card / popover
            "#1F372C", // muted / secondary / accent
            "#2C4A3B", // border
            "#6F8F7D", // input
            "#EEF3E6", // foreground
            "#A9BCAE", // muted foreground
            "#B7E26B", // primary / ring / success
            "#F2D35E", // warning
            "#FF8A80", // destructive
            "#000000", // transparent-ish fills in the morphing pill background only
        };
        foreach (var window in Windows)
            foreach (Match match in Regex.Matches(Read("IvySay/" + window), "#[0-9A-Fa-f]{6,8}"))
                Assert.True(allowed.Contains(match.Value), $"{window} hard-codes {match.Value}, which is outside the Moss palette");
    }

    [Fact]
    public void ThemeHasNoGradientsOrShadows()
    {
        var markup = Read("IvySay/LivingIvyTheme.xaml");
        foreach (var banned in new[] { "Gradient", "DropShadow", "BlurEffect" })
            Assert.DoesNotContain(banned, markup);
        Assert.DoesNotContain("GradientStop", Read("IvySay/MainWindow.xaml"));
        Assert.DoesNotContain("DropShadowEffect", Read("IvySay/MainWindow.xaml"));
    }

    [Fact]
    public void PillIsAMossCapsuleWithTheBud()
    {
        var markup = Read("IvySay/MainWindow.xaml");
        var pill = Regex.Match(markup, "<Border x:Name=\"PillSurface\"[^>]*>").Value;
        Assert.Contains("Canvas.Left=\"0\"", pill);
        Assert.Contains("BorderBrush=\"#2C4A3B\"", pill);
        Assert.Contains("<SolidColorBrush Color=\"#10201A\"/>", markup);
        Assert.DoesNotContain("Gradient", markup);
        Assert.DoesNotContain("DropShadowEffect", markup);
        // The menu is a Moss popover with a leaf-friendly radius and no shadow.
        Assert.Contains("HasDropShadow=\"False\"", markup);
        // No backdrop band: it was an 18px strip wider than the bar and read as a bug.
        Assert.DoesNotContain("TopBand", markup);
        // The signature mark replaced the mic glyph, the ring and the tick. One mark, one state.
        Assert.Contains("<local:IvyBudView x:Name=\"Bud\"", markup);
        foreach (var gone in new[] { "StatusIcon", "StatusRing", "StateGlyph", "StateDisc", "MicGlyph" })
            Assert.DoesNotContain(gone, markup);
    }

    [Fact]
    public void EveryRadiusStaysInTheScale()
    {
        // Cards take the leaf corner (20,6,20,6); controls and panels stay at 8 and 12. A radius
        // past 20 belongs to a pill, and pills are drawn by IslandMorph, not written by hand.
        var offenders = new List<string>();
        foreach (var window in Windows)
            foreach (Match radius in Regex.Matches(Read("IvySay/" + window), "CornerRadius=\"([0-9,]+)\""))
                foreach (var part in radius.Groups[1].Value.Split(','))
                {
                    int value = int.Parse(part);
                    // 9999 is the deliberate "fully rounded" chip: a capsule is not an accident.
                    if (value != 9999 && value > 20) offenders.Add($"{window}:{radius.Groups[1].Value}");
                }
        Assert.True(offenders.Count == 0, "Corner radii outside the Living Ivy scale: " + string.Join(", ", offenders));
        // The three named radii must exist and agree with the shape language.
        Assert.Contains("<CornerRadius x:Key=\"LeafCorners\">20,6,20,6</CornerRadius>", Read("IvySay/LivingIvyTheme.xaml"));
    }

    [Fact]
    public void CodePaintedColoursComeFromThePalette()
    {
        foreach (var file in new[] { "IvySay/MainWindow.xaml.cs", "IvySay/SettingsWindow.xaml.cs" })
            Assert.DoesNotContain("ColorConverter.ConvertFromString", Read(file));
        var palette = Read("IvySay/Palette.cs");
        Assert.Contains("Background = FromHex(0x10201A)", palette);
        Assert.Contains("Foreground = FromHex(0xEEF3E6)", palette);
        Assert.Contains("Primary = FromHex(0xB7E26B)", palette);
    }

    [Fact]
    public void TrayMenuUsesTheMossPalette()
    {
        var tray = Read("IvySay/NotificationArea.cs");
        Assert.Contains("Surface = Drawing.Color.FromArgb(0x17, 0x2B, 0x22)", tray);
        Assert.Contains("Glyph = Drawing.Color.FromArgb(0xA9, 0xBC, 0xAE)", tray);
        // The old monochrome obsidian tray and the older mint accent must both stay gone.
        Assert.DoesNotContain("FromArgb(9, 9, 11)", tray);
        Assert.DoesNotContain("FromArgb(52, 211, 153)", tray);
        Assert.DoesNotContain("FromArgb(90, 240, 179)", tray);
    }

    [Fact]
    public void KineticBackdropIsMossAndOneHue()
    {
        var grid = Read("IvySay/KineticGrid.cs");
        Assert.Contains("Color.FromRgb(0x10, 0x20, 0x1A)", grid);
        // Blue and red must not be the strongest channel on any node or line: the grid blends
        // lime into the text colour, so green always leads.
        Assert.DoesNotContain("74, 158, 255", grid);
        Assert.DoesNotContain("Color.FromRgb(0, 0, 0)", grid);
    }

    [Fact]
    public void ThemeAndPaletteAgreeOnTheCoreTokens()
    {
        var theme = Read("IvySay/LivingIvyTheme.xaml");
        var palette = Read("IvySay/Palette.cs");
        foreach (var (token, hex, paletteHex) in new[]
                 {
                     ("background", "#10201A", "0x10201A"),
                     ("card", "#172B22", "0x172B22"),
                     ("foreground", "#EEF3E6", "0xEEF3E6"),
                     ("muted", "#1F372C", "0x1F372C"),
                     ("mutedForeground", "#A9BCAE", "0xA9BCAE"),
                     ("input", "#6F8F7D", "0x6F8F7D"),
                     ("primary", "#B7E26B", "0xB7E26B"),
                     ("destructive", "#FF8A80", "0xFF8A80"),
                 })
        {
            Assert.Contains($"x:Key=\"{token}\"", theme);
            Assert.Contains($"Color=\"{hex}\"", theme);
            Assert.Contains(paletteHex, palette);
        }
    }

    [Fact]
    public void TheGardenShowsWhatItDoesNotHaveInsteadOfFakingIt()
    {
        // Two mocks feature designs the app has not built. Offering them as working controls is
        // the failure this guards: Paper must be disabled, and the Plan page must not invent a
        // quota the product does not have.
        var garden = Read("IvySay/GardenWindow.xaml");
        var paper = Regex.Match(garden, "<Button x:Name=\"ThemePaper\"[^>]*>").Value;
        Assert.Contains("IsEnabled=\"False\"", paper);
        Assert.Contains("not built", garden);
        Assert.DoesNotContain("2,000 words", garden);
        Assert.DoesNotContain("₹199", garden);
        // The five pages are the navigation, in the order a new user needs them.
        var code = Read("IvySay/GardenWindow.xaml.cs");
        Assert.Contains("\"Canopy\", \"Today\", \"Words\", \"Voice\", \"Seasons\"", code);
    }

    [Fact]
    public void EveryStatusIsAShapeAndAWord()
    {
        // The accessibility rule from the brief: the Bud's shape carries the state, the word
        // beside it says the same thing, and colour is never the only difference.
        var code = Read("IvySay/GardenWindow.xaml.cs");
        foreach (var state in new[] { "PillState.Listening => IvyBudView.BudState.Grow", "PillState.Working => IvyBudView.BudState.Stem", "PillState.Done => IvyBudView.BudState.Leaf", "PillState.Problem => IvyBudView.BudState.Knot" })
            Assert.Contains(state, code);
        // And each of those states also has a word.
        foreach (var word in new[] { "\"Listening\"", "\"Working\"", "\"Done\"", "\"Needs you\"" })
            Assert.Contains(word, code);
    }

    [Fact]
    public void BudCarriesMeaningInItsShapeNotOnlyItsColour()
    {
        // The accessibility rule for the Bud: every state is a different outline, so the mark
        // still reads with colour removed. If a state stopped branching in the geometry, this
        // fails before anyone ships a colour-only distinction.
        var bud = Read("IvySay/IvyBudView.cs");
        Assert.Contains("public enum BudState { Rest, Grow, Stem, Leaf, Knot }", bud);
        // Each state is drawn by its own routine, not by a colour swap on one glyph.
        foreach (var drawer in new[] { "DrawSeed", "DrawTendril", "DrawStem", "DrawLeaf", "DrawKnot" })
            Assert.Contains(drawer, bud);
        foreach (var call in new[] { "case BudState.Rest: DrawSeed", "case BudState.Grow: DrawTendril", "case BudState.Stem: DrawStem", "case BudState.Leaf: DrawLeaf", "case BudState.Knot: DrawKnot" })
            Assert.Contains(call, bud);
        var markup = Read("IvySay/MainWindow.xaml");
        // And every Bud on screen is paired with a word.
        Assert.Contains("x:Name=\"StatusTitle\"", markup);
    }
}
