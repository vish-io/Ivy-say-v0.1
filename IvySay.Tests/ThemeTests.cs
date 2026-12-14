using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace IvySay.Tests;

/// <summary>
/// Guards the Living Ivy design system (Paper windows, Moss Bud). These tests run on CI without a desktop,
/// so they inspect the markup and code instead of rendering pixels.
/// </summary>
public class ThemeTests
{
    private static readonly string[] Windows =
    {
        "MainWindow.xaml", "SettingsView.xaml", "IvyDialog.xaml", "ReviewWindow.xaml",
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
        // The allowed literals are exactly the token values in LivingIvyTheme.xaml: the Paper set
        // every window is drawn on, plus the Moss set the floating Bud and tray are allowed to use.
        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            // Paper
            "#F3F6EC", // background
            "#FFFFFF", // card / popover / on-accent
            "#E8EEDD", // muted / secondary / accent / raised
            "#D5DEC8", // border
            "#718270", // input (the darker control outline)
            "#14221B", // foreground
            "#4D6155", // muted foreground
            "#2F6B3A", // primary / ring / success
            "#725400", // warning
            "#B3261E", // destructive
            // Moss, for the Bud and the tray only
            "#10201A", // budSurface
            "#1F372C", // bud raised
            "#2C4A3B", // budBorder
            "#6F8F7D", // bud control outline
            "#EEF3E6", // budText
            "#A9BCAE", // bud muted foreground
            "#B7E26B", // budAccent / lime
            "#F2D35E", // bud warning
            "#FF8A80", // bud danger
            "#000000", // transparent-ish fills in the morphing pill background only
        };
        foreach (var window in Windows)
            foreach (Match match in Regex.Matches(Read("IvySay/" + window), "#[0-9A-Fa-f]{6,8}"))
                Assert.True(allowed.Contains(match.Value), $"{window} hard-codes {match.Value}, which is outside the Living Ivy palettes");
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
        foreach (var file in new[] { "IvySay/MainWindow.xaml.cs", "IvySay/SettingsView.xaml.cs" })
            Assert.DoesNotContain("ColorConverter.ConvertFromString", Read(file));
        var palette = Read("IvySay/Palette.cs");
        // Paper is the window palette, Moss is the floating Bud's: both are named in one file so a
        // window cannot quietly pick up the Bud's dark surface.
        Assert.Contains("Background = FromHex(0xF3F6EC)", palette);
        Assert.Contains("Foreground = FromHex(0x14221B)", palette);
        Assert.Contains("Primary = FromHex(0x2F6B3A)", palette);
        Assert.Contains("BudSurface = FromHex(0x10201A)", palette);
        Assert.Contains("BudAccent = FromHex(0xB7E26B)", palette);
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
    public void EveryWindowIsDrawnOnPaperAndOnlyTheBudIsMoss()
    {
        // The three greens the screenshots caught: a window rendered dark when the mock is light,
        // and a Bud that rendered in the window's green on its own dark backing. Both are the
        // same mistake -- one palette leaking into the other -- so both are pinned here.
        var theme = Read("IvySay/LivingIvyTheme.xaml");
        foreach (var (token, hex) in new[]
                 {
                     ("background", "#F3F6EC"), ("card", "#FFFFFF"), ("foreground", "#14221B"),
                     ("mutedForeground", "#4D6155"), ("primary", "#2F6B3A"), ("border", "#D5DEC8"),
                     ("input", "#718270"), ("secondary", "#E8EEDD"), ("destructive", "#B3261E"),
                 })
            Assert.Contains($"x:Key=\"{token}\" Color=\"{hex}\"", theme);
        // Moss is only ever the floating surfaces, and it is still exactly the mock's Moss.
        foreach (var (token, hex) in new[] { ("budSurface", "#10201A"), ("budBorder", "#2C4A3B"), ("budText", "#EEF3E6"), ("budAccent", "#B7E26B") })
            Assert.Contains($"x:Key=\"{token}\" Color=\"{hex}\"", theme);
        // The pill draws its own colours inline (it merges no dictionary), so its file is the one
        // place outside the theme that has to agree with the Bud tokens.
        var pill = Read("IvySay/MainWindow.xaml");
        Assert.Contains("Color=\"#10201A\"", pill);
        Assert.Contains("#B7E26B", pill);
        Assert.DoesNotContain("#F3F6EC", pill);
    }

    [Fact]
    public void TheGardenIsOneCentredColumnWithNoSeparateSettingsWindow()
    {
        // The two layout failures from the screenshot: a page confined to a narrow left column
        // with an empty right half, and Settings opening as its own OS window over the top.
        var garden = Read("IvySay/GardenWindow.xaml");
        Assert.Contains("MaxWidth=\"720\"", garden);
        // Stretch with a MaxWidth is what centres the column: a centred Grid sizes to its content
        // instead and leaves a dead half, which the smoke run caught at 532 px in a 954 px viewport.
        Assert.Contains("MaxWidth=\"720\" HorizontalAlignment=\"Stretch\"", garden);
        // The vine is a gutter inside the column, not a sidebar beside it.
        Assert.Contains("<ColumnDefinition Width=\"120\"/>", garden);
        Assert.DoesNotContain("<ColumnDefinition Width=\"200\"/>", garden);
        // Settings is a page hosted by the Garden, and the old window is gone.
        Assert.Contains("x:Name=\"SettingsHost\"", garden);
        Assert.False(File.Exists(Path.Combine(RepoRoot(), "IvySay", "SettingsWindow.xaml")));
        Assert.False(File.Exists(Path.Combine(RepoRoot(), "IvySay", "SettingsWindow.xaml.cs")));
        // And the drawer is a drawer, not a second column: it appears only when opened.
        Assert.Contains("x:Name=\"Drawer\"", garden);
        Assert.Contains("Visibility=\"Collapsed\"", garden);
    }

    [Fact]
    public void ThemeAndPaletteAgreeOnTheCoreTokens()
    {
        var theme = Read("IvySay/LivingIvyTheme.xaml");
        var palette = Read("IvySay/Palette.cs");
        foreach (var (token, hex, paletteHex) in new[]
                 {
                     ("background", "#F3F6EC", "0xF3F6EC"),
                     ("card", "#FFFFFF", "0xFFFFFF"),
                     ("foreground", "#14221B", "0x14221B"),
                     ("muted", "#E8EEDD", "0xE8EEDD"),
                     ("mutedForeground", "#4D6155", "0x4D6155"),
                     ("input", "#718270", "0x718270"),
                     ("primary", "#2F6B3A", "0x2F6B3A"),
                     ("destructive", "#B3261E", "0xB3261E"),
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
        // Paper is built now, so the honest thing is that both segments exist and the copy says
        // what each one actually covers. What must never come back is a quota the product does
        // not have: the mock's plan card is designed, not implemented.
        Assert.Contains("x:Name=\"ThemePaper\"", garden);
        Assert.Contains("x:Name=\"ThemeMoss\"", garden);
        Assert.DoesNotContain("2,000 words", garden);
        Assert.DoesNotContain("₹199", garden);
        Assert.DoesNotContain("Pro ₹", garden);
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
        // And each of those states also has a word. The word now leads a sentence ("Listening.
        // Speak normally."), because the Garden had room for the whole state and not just its
        // name; what matters is that the state is still spelled out beside the shape.
        foreach (var word in new[] { "Listening.", "Working.", "Done.", "Needs you." })
            Assert.Contains($"\"{word}", code);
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

    [Fact]
    public void EverySettingsPageIsIntroducedAndEveryCardDoesSomething()
    {
        // Two failures from the screenshots: page titles that were clipped or unreadable, and
        // cards that were only prose with nothing to click. A settings page is a story with
        // controls in it, so each tab opens with its own display title and a one-sentence lead,
        // and every card holds at least one real control. Explanations live in the page's
        // "About this page" FAQ and nowhere else.
        var settings = Read("IvySay/SettingsView.xaml");
        var doc = XDocument.Parse(settings);
        XNamespace w = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        var tabs = doc.Descendants(w + "TabItem").ToArray();
        Assert.Equal(5, tabs.Length);
        string[] controlTags = { "Button", "CheckBox", "ComboBox", "TextBox", "PasswordBox", "Expander", "Slider", "RadioButton" };
        foreach (var tab in tabs)
        {
            string header = (string?)tab.Attribute("Header") ?? "";
            var first = tab.Descendants(w + "TextBlock").First();
            Assert.Equal(header, (string?)first.Attribute("Text"));
            Assert.Contains("Display", (string?)first.Attribute("Style") ?? "");
            var lead = tab.Descendants(w + "TextBlock").Skip(1).First();
            Assert.Contains("SectionLead", (string?)lead.Attribute("Style") ?? "");
            foreach (var card in tab.Descendants(w + "Border").Where(b => ((string?)b.Attribute("Style") ?? "").Contains("Card")))
            {
                bool hasControl = card.Descendants().Any(d => controlTags.Contains(d.Name.LocalName));
                Assert.True(hasControl, $"{header}: a card holds no control, so it is a paragraph pretending to be a setting");
            }
        }
        // The button styles must be declared after the implicit Button style they build on: a
        // BasedOn that resolves to nothing painted ghost buttons black on transparent, which read
        // as missing controls.
        var theme = Read("IvySay/LivingIvyTheme.xaml");
        Assert.True(theme.IndexOf("<Style TargetType=\"Button\">", StringComparison.Ordinal) <
                    theme.IndexOf("x:Key=\"SecondaryButton\"", StringComparison.Ordinal),
            "Ghost button styles must come after the implicit style they build on");
        // A tab header row aligned Left clips its own labels; it has to fill the row.
        Assert.Contains("TabPanel IsItemsHost=\"True\" HorizontalAlignment=\"Stretch\"", theme);
    }
}
