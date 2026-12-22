using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace IvySay.Tests;

/// <summary>
/// Guards the Living Ivy design system: warm paper windows, one amber action colour, leaf green for
/// growth, and a dark floating pill. These tests run on CI without a desktop, so they inspect the
/// markup and the code instead of rendering pixels.
/// </summary>
public class ThemeTests
{
    private static readonly string[] Windows =
    {
        "MainWindow.xaml", "SettingsView.xaml", "IvyDialog.xaml", "ReviewWindow.xaml",
        "RecoveryWindow.xaml", "ComparisonWindow.xaml",
        "WelcomeWindow.xaml", "NotesWindow.xaml", "NoteVersionsWindow.xaml", "SnippetDraftWindow.xaml",
        "GardenWindow.xaml", "CommandPreviewWindow.xaml", "SelectionBubble.xaml",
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
        foreach (var token in new[] { "background", "foreground", "card", "popover", "primary", "primaryForeground", "secondary", "muted", "mutedForeground", "accent", "destructive", "border", "input", "ring", "leaf", "StatusSuccess", "StatusWarning", "StatusDanger" })
            Assert.Contains(token, keys);
        // The floating pill has its own dark set. It is never the light page palette, because it
        // sits over other people's applications on whatever colour those applications use.
        foreach (var token in new[] { "budSurface", "budRaised", "budBorder", "budText", "budMutedForeground", "budAccent", "budLeaf", "budDanger", "LeafCorners", "ControlCorners", "PanelCorners", "ChipCorners" })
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
        // The deleted files must stay deleted, or two systems drift apart again.
        foreach (var gone in new[] { "ObsidianTheme.xaml", "NightGlowTheme.xaml", "KineticGrid.cs", "SettingsWindow.xaml", "SettingsWindow.xaml.cs", "HistoryWindow.xaml", "HistoryWindow.xaml.cs" })
            Assert.False(File.Exists(Path.Combine(RepoRoot(), "IvySay", gone)), gone + " is back");
    }

    [Fact]
    public void NoWindowHardCodesAColourOutsideThePalette()
    {
        // The allowed literals are exactly the token values in LivingIvyTheme.xaml: the paper set
        // every window is drawn on, plus the dark set the floating pill and the tray are allowed
        // to use. Nothing else may appear in a window's markup.
        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            // Paper: every window surface.
            "#FAF8F4", // background
            "#FFFFFF", // card / popover / on-accent
            "#F2EFE9", // muted / secondary / accent / raised
            "#E3DED5", // border
            "#85827B", // input
            "#17181B", // foreground
            "#5C5F66", // muted foreground
            "#A25700", // primary / ring
            "#18794E", // leaf / success
            "#7A5B00", // warning
            "#C62F3B", // destructive
            // The floating pill, and the tray icon beside it.
            "#1A1C20", // budSurface
            "#23262B", // budRaised
            "#2E3238", // pill hover and dividers
            "#6B7078", // budBorder: 3.4:1 on the pill and 4.2:1 on black
            "#F4F2EE", // budText
            "#A6A9B0", // budMutedForeground
            "#FFB454", // budAccent
            "#8EC5C0", // voice input and undo
            "#5FD39A", // budLeaf
            "#FF6B6B", // budDanger
            "#F2D35E", // budWarning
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
        // The pill is the one floating overlay in the app and carries the design system's ambient
        // shadow (0 8px 24px rgba(0,0,0,0.30)); nothing else in the window gets an effect.
        var shadowed = Regex.Matches(Read("IvySay/MainWindow.xaml"), "DropShadowEffect");
        Assert.Single(shadowed);
        Assert.Contains("BlurRadius=\"24\" ShadowDepth=\"8\" Direction=\"270\" Opacity=\"0.30\"", Read("IvySay/MainWindow.xaml"));
    }

    [Fact]
    public void PillIsADarkCapsuleWithTheBud()
    {
        var markup = Read("IvySay/MainWindow.xaml");
        var pill = Regex.Match(markup, "<Border x:Name=\"PillSurface\"[^>]*>").Value;
        Assert.Contains("Canvas.Left=\"0\"", pill);
        Assert.Contains("BorderBrush=\"#6B7078\"", pill);
        Assert.Contains("<SolidColorBrush Color=\"#1A1C20\"/>", markup);
        Assert.DoesNotContain("Gradient", markup);
        // The menu is a dark popover with a hairline border and no shadow; the pill's own
        // ambient shadow is the only effect in the window.
        Assert.Contains("HasDropShadow=\"False\"", markup);
        // No backdrop band: it was an 18px strip wider than the bar and read as a bug.
        Assert.DoesNotContain("TopBand", markup);
        // The signature mark replaced the mic glyph, the ring and the tick. One mark, one state.
        Assert.Contains("<local:IvyBudView x:Name=\"Bud\"", markup);
        foreach (var gone in new[] { "StatusIcon", "StatusRing", "StateGlyph", "StateDisc", "MicGlyph" })
            Assert.DoesNotContain(gone, markup);
        // The pill's one gesture hint is the mock's «Ctrl+, », not the old full chord.
        Assert.Contains("Text=\"Ctrl+, \"", markup);
    }

    [Fact]
    public void PillIsTheMocksBottomFloatingBar()
    {
        // The mock's floating pill, in the order it draws it: the tone chip, the voice
        // wave, the timer, and the stop disc. The idle mark is a leaf bud in a dark capsule.
        var markup = Read("IvySay/MainWindow.xaml");
        int chip = markup.IndexOf("x:Name=\"ModeChip\"", StringComparison.Ordinal);
        int wave = markup.IndexOf("x:Name=\"InputMeter\"", StringComparison.Ordinal);
        int timer = markup.IndexOf("x:Name=\"TimerChip\"", StringComparison.Ordinal);
        int stop = markup.IndexOf("x:Name=\"StopButton\"", StringComparison.Ordinal);
        Assert.True(chip > 0 && wave > chip && timer > wave && stop > timer, "The pill's controls are out of the mock's order");
        // The stop is a filled sea-glass disc with a dark square inside, not an outlined ring.
        var stopButton = Regex.Match(markup, "<Button x:Name=\"StopButton\"[^>]*>.*?</Button>", RegexOptions.Singleline).Value;
        Assert.Contains("Ellipse Fill=\"#8EC5C0\"", stopButton);
        Assert.Contains("Rectangle Fill=\"#1A1C20\"", stopButton);
        // The wave is the mock's 24-bar waveform, not a five-bar level meter.
        Assert.Contains("Wave = { 0.28, 0.42, 0.70", Read("IvySay/PillMeter.cs"));
        Assert.Contains("Wave.Length", Read("IvySay/PillMeter.cs"));
        Assert.Contains("Palette.BudVoice", Read("IvySay/PillMeter.cs"));
        Assert.Contains("BudVoice = FromHex(0x8EC5C0)", Read("IvySay/Palette.cs"));
        var undoButton = Regex.Match(markup, "<Button x:Name=\"UndoButton\"[^>]*>").Value;
        Assert.Contains("Background=\"#8EC5C0\"", undoButton);
        Assert.Contains("problem ? Palette.BudDanger : Palette.BudBorder", Read("IvySay/MainWindow.xaml.cs"));
        // The resting capsule is the mock's idle bud: a leaf inside a 48 x 16 surface.
        Assert.Contains("x:Name=\"IdleDot\" Width=\"10\" Height=\"10\"", markup);
        Assert.Contains("Width=\"48\" Height=\"16\" CornerRadius=\"8\"", markup);
        // And it floats 24 px above the taskbar, not on the top edge.
        Assert.Contains("BottomGap = 24", Read("IvySay/IslandGeometry.cs"));
        Assert.DoesNotContain("TopBand", markup);
    }

    [Fact]
    public void EveryRadiusStaysInTheScale()
    {
        // Cards take the panel corner (12), controls 8, and a fact chip takes the control corner
        // too. A literal radius past 20 in a hand-written window is a shape nobody designed; the
        // Ask Ivy selection bubble is the one capsule, and it takes ChipCorners by name.
        var offenders = new List<string>();
        foreach (var window in Windows)
            foreach (Match radius in Regex.Matches(Read("IvySay/" + window), "CornerRadius=\"([0-9,]+)\""))
                foreach (var part in radius.Groups[1].Value.Split(','))
                {
                    int value = int.Parse(part);
                    if (value > 20) offenders.Add($"{window}:{radius.Groups[1].Value}");
                }
        Assert.True(offenders.Count == 0, "Corner radii outside the Living Ivy scale: " + string.Join(", ", offenders));
        // The named radii must exist and agree with the shape language.
        var theme = Read("IvySay/LivingIvyTheme.xaml");
        Assert.Contains("<CornerRadius x:Key=\"LeafCorners\">12</CornerRadius>", theme);
        Assert.Contains("<CornerRadius x:Key=\"ControlCorners\">8</CornerRadius>", theme);
        // A fact chip (the Edge badge in history, a language, a device) is a control, not a
        // capsule, so it must share ControlCorners rather than hand-picking a radius.
        var chip = Regex.Match(theme, "<Style x:Key=\"Chip\"[^>]*>.*?</Style>", RegexOptions.Singleline).Value;
        Assert.Contains("Value=\"{StaticResource ControlCorners}\"", chip);
    }

    [Fact]
    public void PillMenuKeepsOnlyTheSessionActions()
    {
        // The menu had grown into a second navigation pane. Opening the Garden covers How to use,
        // the style chip in the pill cycles the mode, and Settings / Notes each keep one row.
        var markup = Read("IvySay/MainWindow.xaml");
        Assert.DoesNotContain("Formatting style", markup);
        Assert.DoesNotContain("How to use Ivy Say", markup);
        foreach (var kept in new[] { "Open Ivy Say", "Settings", "Session recovery", "Notes", "Quit Ivy Say" })
            Assert.Contains(kept, markup);
        // Recovery is a row only while there is something to recover, not a permanent badge.
        Assert.Contains("x:Name=\"RecoveryMenuItem\" Visibility=\"Collapsed\"", markup);
        Assert.DoesNotContain("RecoveryBadge", markup);
        Assert.DoesNotContain("<MenuItem IsEnabled=\"False\"><MenuItem.Header><Grid Style=\"{StaticResource MenuRow}\">", markup);
        Assert.Contains("x:Name=\"VersionBadge\" Grid.Column=\"2\"", markup);
    }

    [Fact]
    public void CodePaintedColoursComeFromThePalette()
    {
        foreach (var file in new[] { "IvySay/MainWindow.xaml.cs", "IvySay/SettingsView.xaml.cs", "IvySay/GardenWindow.xaml.cs" })
            Assert.DoesNotContain("ColorConverter.ConvertFromString", Read(file));
        var palette = Read("IvySay/Palette.cs");
        // Paper is the window palette, the dark set is the floating pill's: both are named in one
        // file so a window cannot quietly pick up the pill's dark surface.
        Assert.Contains("Background = FromHex(0xFAF8F4)", palette);
        Assert.Contains("Foreground = FromHex(0x17181B)", palette);
        Assert.Contains("Primary = FromHex(0xA25700)", palette);
        Assert.Contains("Leaf = FromHex(0x18794E)", palette);
        Assert.Contains("BudSurface = FromHex(0x1A1C20)", palette);
        Assert.Contains("BudAccent = FromHex(0xFFB454)", palette);
    }

    [Fact]
    public void TrayMenuUsesTheDarkPalette()
    {
        var tray = Read("IvySay/NotificationArea.cs");
        Assert.Contains("Surface = Drawing.Color.FromArgb(0x1A, 0x1C, 0x20)", tray);
        Assert.Contains("Glyph = Drawing.Color.FromArgb(0xA6, 0xA9, 0xB0)", tray);
        // The old dark green tray, and the older mint accent, must both stay gone.
        Assert.DoesNotContain("FromArgb(0x17, 0x2B, 0x22)", tray);
        Assert.DoesNotContain("FromArgb(0xB7, 0xE2, 0x6B)", tray);
        Assert.DoesNotContain("FromArgb(9, 9, 11)", tray);
        Assert.DoesNotContain("FromArgb(52, 211, 153)", tray);
    }

    [Fact]
    public void EveryWindowIsDrawnOnPaperAndOnlyThePillIsDark()
    {
        // The failure this pins: one palette leaking into the other, so a light window rendered on
        // the pill's dark surface or the pill rendered in the page's paper.
        var theme = Read("IvySay/LivingIvyTheme.xaml");
        foreach (var (token, hex) in new[]
                 {
                     ("background", "#FAF8F4"), ("card", "#FFFFFF"), ("foreground", "#17181B"),
                     ("mutedForeground", "#5C5F66"), ("primary", "#A25700"), ("border", "#E3DED5"),
                     ("input", "#85827B"), ("secondary", "#F2EFE9"), ("destructive", "#C62F3B"),
                     ("leaf", "#18794E"), ("StatusWarning", "#7A5B00"),
                 })
            Assert.Contains($"x:Key=\"{token}\" Color=\"{hex}\"", theme);
        // The dark set is only ever the floating surfaces, and it is exactly the mock's dark set.
        foreach (var (token, hex) in new[] { ("budSurface", "#1A1C20"), ("budBorder", "#6B7078"), ("budText", "#F4F2EE"), ("budAccent", "#FFB454"), ("budLeaf", "#5FD39A"), ("budDanger", "#FF6B6B") })
            Assert.Contains($"x:Key=\"{token}\" Color=\"{hex}\"", theme);
        // The pill draws its own colours inline (it merges no dictionary), so its file is the one
        // place outside the theme that has to agree with the dark tokens.
        var pill = Read("IvySay/MainWindow.xaml");
        Assert.Contains("Color=\"#1A1C20\"", pill);
        Assert.Contains("#8EC5C0", pill);
        Assert.DoesNotContain("#FAF8F4", pill);
    }

    [Fact]
    public void ThemeAndPaletteAgreeOnTheCoreTokens()
    {
        var theme = Read("IvySay/LivingIvyTheme.xaml");
        var palette = Read("IvySay/Palette.cs");
        foreach (var (token, hex, paletteHex) in new[]
                 {
                     ("background", "#FAF8F4", "0xFAF8F4"),
                     ("card", "#FFFFFF", "0xFFFFFF"),
                     ("foreground", "#17181B", "0x17181B"),
                     ("muted", "#F2EFE9", "0xF2EFE9"),
                     ("mutedForeground", "#5C5F66", "0x5C5F66"),
                     ("input", "#85827B", "0x85827B"),
                     ("primary", "#A25700", "0xA25700"),
                     ("destructive", "#C62F3B", "0xC62F3B"),
                     ("leaf", "#18794E", "0x18794E"),
                 })
        {
            Assert.Contains($"x:Key=\"{token}\"", theme);
            Assert.Contains($"Color=\"{hex}\"", theme);
            Assert.Contains(paletteHex, palette);
        }
    }

    [Fact]
    public void TheShellIsASidebarAndSixPages()
    {
        // The mock's shell: a fixed 200 px sidebar of six rows, and one centred reading column of
        // 680 px for the page. Everything else in the app is a page in that column.
        var garden = Read("IvySay/GardenWindow.xaml");
        Assert.Contains("<ColumnDefinition Width=\"200\"/>", garden);
        Assert.Contains("MaxWidth=\"680\" HorizontalAlignment=\"Stretch\"", garden);
        // Stretch with a MaxWidth is what centres the column: a centred Grid sizes to its content
        // instead and leaves a dead half.
        Assert.Contains("x:Name=\"PageScroll\"", garden);
        foreach (var page in new[] { "PageHome", "PageWords", "PageStyle", "PageGarden", "PageHistory", "PageSettings" })
            Assert.Contains($"x:Name=\"{page}\"", garden);
        foreach (var nav in new[] { "NavHome", "NavWords", "NavStyle", "NavGarden", "NavHistory", "NavSettings" })
            Assert.Contains($"x:Name=\"{nav}\"", garden);
        // Settings is a page hosted by the shell, and the old separate window stays gone.
        Assert.Contains("x:Name=\"SettingsSlot\"", garden);
        Assert.False(File.Exists(Path.Combine(RepoRoot(), "IvySay", "SettingsWindow.xaml")));
        Assert.False(File.Exists(Path.Combine(RepoRoot(), "IvySay", "SettingsWindow.xaml.cs")));
    }

    [Fact]
    public void TheShellShowsWhatItDoesNotHaveInsteadOfFakingIt()
    {
        // The mock's plan card and quota are designed, not built. What must never appear is a
        // number or tier the product cannot honour, or a second palette switch that changes
        // nothing. The footer states only what is true: the words written so far.
        var garden = Read("IvySay/GardenWindow.xaml");
        Assert.DoesNotContain("2,000 words", garden);
        Assert.DoesNotContain("₹199", garden);
        Assert.DoesNotContain("Pro ₹", garden);
        Assert.DoesNotContain("PlanTitle", garden);
        Assert.DoesNotContain("Text=\"Free\"", garden);
        Assert.Contains("x:Name=\"PlanWords\"", garden);
        var code = Read("IvySay/GardenWindow.xaml.cs");
        Assert.DoesNotContain("PlanTitle", code);
        Assert.Contains("\"Home\", \"Your words\", \"Style\", \"Garden\", \"History\", \"Settings\"", code);
    }

    [Fact]
    public void GardenArtworkIsDecorativeAndTheNumbersComeFromRealUsage()
    {
        var markup = Read("IvySay/GardenWindow.xaml");
        Assert.DoesNotContain("garden-scene.png", markup);
        Assert.Contains("GardenBreezeLayer", markup);
        Assert.Contains("GardenBreeze", markup);
        Assert.DoesNotContain("<local:VineCanvas", markup);
        Assert.DoesNotContain("SaveVineImage", markup);
        var garden = Read("IvySay/GardenWindow.xaml.cs");
        Assert.Contains("UsageStatistics.Default.WordsThisWeek(now)", garden);
        Assert.Contains("SproutHistory.Default.Read(now)", garden);
        Assert.Contains("weekly.Aggregate(0L", garden);
        Assert.Contains("GardenBreezeLayer.SetWords(words)", garden);
        var mark = Read("IvySay/IvyMark.cs");
        foreach (var type in new[] { "IvyMark", "VineSprig", "LevelBars" })
            Assert.Contains("class " + type, mark);
    }

    [Fact]
    public void BrandSurfacesShareTheSuppliedLogo()
    {
        Assert.True(File.Exists(Path.Combine(RepoRoot(), "IvySay/Assets/Brand/IvySayLogo.svg")));
        Assert.Contains("Assets\\Brand\\*.svg", Read("IvySay/IvySay.csproj"));
        Assert.Contains("IvySayLogo.svg", Read("IvySay/BrandLogo.cs"));
        Assert.Contains("BrandLogo.Draw", Read("IvySay/IvyMark.cs"));
        Assert.Contains("BrandLogo.Draw", Read("IvySay/IvyBudView.cs"));
        var svg = XDocument.Parse(Read("IvySay/Assets/Brand/IvySayLogo.svg"));
        Assert.Equal("0 0 512 512", (string?)svg.Root!.Attribute("viewBox"));
        Assert.All(svg.Root.Elements(), e => Assert.Equal("path", e.Name.LocalName));
        Assert.DoesNotContain("#FFFFFF", Read("IvySay/Assets/Brand/IvySayLogo.svg"), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("backing:", Read("IvySay/IvyBudView.cs"));
        Assert.Contains("SetupIconFile=..\\IvySay\\IvySay.ico", Read("installer/IvySay.iss"));
        // ICO contains a multi-size image directory for the tray, windows and installer.
        byte[] icon = File.ReadAllBytes(Path.Combine(RepoRoot(), "IvySay/IvySay.ico"));
        Assert.Equal(0, BitConverter.ToUInt16(icon, 0));
        Assert.Equal(1, BitConverter.ToUInt16(icon, 2));
        Assert.True(BitConverter.ToUInt16(icon, 4) >= 6);
    }

    [Fact]
    public void EveryStatusIsAShapeAndAWord()
    {
        // The accessibility rule from the brief: the Bud's shape carries the state, the word
        // beside it says the same thing, and colour is never the only difference.
        var code = Read("IvySay/MainWindow.xaml.cs");
        foreach (var state in new[] { "listening ? IvyBudView.BudState.Grow", "processing ? IvyBudView.BudState.Stem", "done ? IvyBudView.BudState.Leaf", "problem ? IvyBudView.BudState.Knot" })
            Assert.Contains(state, code);
        // And each status also has a word. The Home page states the same four states in full.
        var garden = Read("IvySay/GardenWindow.xaml.cs");
        foreach (var word in new[] { "Listening. Speak normally.", "Working. Tidying what you said.", "Needs you. " })
            Assert.Contains(word, garden);
    }

    [Fact]
    public void BudCarriesMeaningInItsShapeNotOnlyItsColour()
    {
        // The accessibility rule for the Bud: every state is a different outline, so the mark
        // still reads with colour removed. If a state stopped branching in the geometry, this
        // fails before anyone ships a colour-only distinction.
        var bud = Read("IvySay/IvyBudView.cs");
        Assert.Contains("public enum BudState { Rest, Grow, Stem, Leaf, Knot }", bud);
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
        // controls in it, so each section opens with its own display title and a one-sentence
        // lead, and every card holds at least one real control. Explanations live in the page's
        // collapsible FAQ and nowhere else.
        var settings = Read("IvySay/SettingsView.xaml");
        var doc = XDocument.Parse(settings);
        XNamespace w = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        var tabs = doc.Descendants(w + "TabItem").ToArray();
        Assert.Equal(3, tabs.Length);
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

    [Fact]
    public void SubTabChipKeepsItsOutline()
    {
        // TabPanel subtracts a TabItem's margin from both Measure and Arrange, so a right margin
        // on the TabItem squeezes the template by 8 px and clips the selected chip's right border
        // while the left border stays visible. The gap belongs on the template Border.
        var style = Regex.Match(Read("IvySay/LivingIvyTheme.xaml"),
            "<Style x:Key=\"SubTabItem\"[^>]*>.*?</Style>", RegexOptions.Singleline).Value;
        Assert.DoesNotContain("Property=\"Margin\"", style);
        Assert.Contains("x:Name=\"Chip\"", style);
        Assert.Contains("Margin=\"0,0,8,0\"", style);
    }

    [Fact]
    public void OnboardingIsOneTaskWithTheDesignSystemsStepsAndMark()
    {
        // Onboarding step 5 in the mock: six step dots with the current one as a bar, the leaf
        // mark in the corner, "Say it messy." at display size, the key field, and the same
        // sentence before and after tidy-up.
        var welcome = Read("IvySay/WelcomeWindow.xaml");
        Assert.Contains("<local:IvyMark", welcome);
        Assert.Contains("Text=\"Say it messy.\"", welcome);
        Assert.Contains("x:Name=\"StepLabel\"", welcome);
        Assert.Contains("x:Name=\"SpokenSample\"", welcome);
        Assert.Contains("x:Name=\"SettledSample\"", welcome);
        // Step 5 of 6: four dots behind us, the amber bar for the step you are on, one ahead.
        Assert.Equal(4, Regex.Matches(welcome, "<Ellipse Width=\"8\" Height=\"8\"").Count - 1);
        // Settings is one click away, and the window is drawn on paper with the one amber action.
        Assert.Contains("x:Name=\"DoneButton\"", welcome);
        Assert.Contains("PrimaryButton", welcome);
        Assert.DoesNotContain("IvyBudView x:Name=\"Bud\"", welcome);
    }
}
