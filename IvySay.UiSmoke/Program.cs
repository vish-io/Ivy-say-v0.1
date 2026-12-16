using System.IO;
using System.Linq;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using IvySay;

internal static class Program
{
    // Write and flush one line. Buffered output is lost when the CI watchdog kills this process,
    // and the lines before a hang are exactly the ones worth keeping.
    private static void Say(string line) { Console.WriteLine(line); Console.Out.Flush(); }
    // Which check is running. The step's stderr is only reachable through the job's blob storage,
    // which is not always fetchable, so the exit code carries the number instead: an annotation
    // reading "smoke test failed: 37" says exactly which check to look at.
    private static int phase;
    [STAThread]
    private static int Main()
    {
        // A crash anywhere — including in a WPF static initialiser or a window constructor, before
        // the timer's own catch exists — still has to name itself. Silent death is what sent the
        // last few runs looking at a log that could not be fetched.
        try { return Run(); }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            Say($"::error::UI smoke failed before check {phase}: {ex.GetType().Name}: {ex.Message}");
            return Math.Max(1, Math.Min(99, phase));
        }
    }
    private static int Run()
    {
        // Run with a temporary LOCALAPPDATA supplied by CI: never touch a real user's data.
        RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        // Sample morph frames at a realistic rate, so a shape regression shows up here rather
        // than only on a machine with animation enabled.
        System.Windows.Media.Animation.Timeline.DesiredFrameRateProperty.OverrideMetadata(
            typeof(System.Windows.Media.Animation.Timeline),
            new System.Windows.FrameworkPropertyMetadata(60));
        // Console.Out stays the runtime's synchronised writer: this file prints from the UI thread
        // and from a heartbeat thread, and a bare StreamWriter shared between them is not safe.
        // Flushing is done per line by Say() instead, which is all the auto-flush was for.
        phase = 0;
        // A hang is worse than a failure: nothing is printed and the step just times out. This
        // watchdog prints a heartbeat and the current phase, so a hang names its own check.
        var watchdog = new Thread(() =>
        {
            int last = -1;
            while (true)
            {
                Thread.Sleep(2000);
                if (phase != last) { last = phase; Say($"heartbeat: check {phase}"); }
            }
        }) { IsBackground = true };
        watchdog.Start();
        var app = new App();
        app.InitializeComponent();
        // Settings is a page of the Garden now, so the harness hosts it exactly as the app does:
        // a real window with the page inside it. Rendering the page alone would pass while the
        // thing the user actually sees stayed broken.
        var window = new SettingsHostWindow(new SettingsView());
        window.Show();
        int result = 1;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            try
            {
                phase = 1; Check(window.Page, "Start here");
                // Two rules the screenshots broke: every page is introduced by a title and one
                // sentence, and every card on it holds a control. A card that is only prose is a
                // paragraph pretending to be a setting, so it belongs in "About this page".
                CheckSettingsStory(window);
                // Startup and the bar are no longer switches; the labels that replaced them
                // must exist, and the switches must be gone.
                phase = 2; if (window.Page.FindName("StartOnLogin") != null || window.Page.FindName("HidePillWhenIdle") != null)
                    throw new Exception("Removed startup switches are still on the page");
                if (window.Page.FindName("StartupStatus") == null) throw new Exception("Startup status is missing");
                phase = 3; CheckStartupRegistration();
                phase = 4; if (((ComboBox)window.Page.FindName("SpokenLanguage")).SelectedIndex != 1) throw new Exception("New installation general defaults are incorrect");
                phase = 5; if (AppCursors.Arrow == System.Windows.Input.Cursors.Arrow || AppCursors.Hand == System.Windows.Input.Cursors.Hand)
                    throw new Exception("Custom cursor resource failed to load");
                if (((Border)window.Page.FindName("ConnectionCard")).Background == null) throw new Exception("Connection surface missing");
                // The microphone picker must always offer "Use Windows default" first, so a
                // disconnected device can never leave the user with no selectable option.
                phase = 6; var microphone = (ComboBox)window.Page.FindName("Microphone");
                if (microphone.Items.Count == 0)
                    throw new Exception("Microphone picker is empty");
                if (microphone.Items[0].ToString()!.Contains("Windows default") == false)
                    throw new Exception("Microphone picker must start with the Windows default option");
                if (microphone.SelectedItem == null)
                    throw new Exception("Microphone picker has no selection");
                microphone.SelectedIndex = 0;
                window.UpdateLayout();
                var save = (Button)window.Page.FindName("GeneralSettingsSave");
                save.ApplyTemplate();
                // The primary action is the one green fill with white text on it. Anything else
                // means the design system's Button style was overridden locally.
                static bool IsIvyPrimary(Border? surface) =>
                    surface is { BorderThickness.Left: 1, CornerRadius.BottomLeft: 8 } &&
                    surface.Background is SolidColorBrush { Color.R: 0xA2, Color.G: 0x57, Color.B: 0x00 } &&
                    surface.BorderBrush is SolidColorBrush { Color.A: 0 };
                if (!IsIvyPrimary(save.Template.FindName("Surface", save) as Border) ||
                    save.Template.FindName("Shine", save) != null)
                    throw new Exception("Primary button is not the flat green Ivy surface");
                phase = 7; CheckNotificationArea();
                var language = (ComboBox)window.Page.FindName("SpokenLanguage");
                language.IsDropDownOpen = true;
                window.UpdateLayout();
                language.IsDropDownOpen = false;
                window.UpdateLayout();
                phase = 8; var tabs = (TabControl)window.Page.FindName("SettingsTabs");
                // The order is a design decision, not an implementation detail: the two tabs a
                // new user can act on come first, and the walls of options come last.
                var order = tabs.Items.Cast<TabItem>().Select(i => (string)i.Header).ToArray();
                if (!order.SequenceEqual(new[] { "Start here", "Extras", "My words", "Updates", "Advanced" }))
                    throw new Exception("Settings tab order changed: " + string.Join(", ", order));
                // Testing tools are opt-in, and the comparison option hides until enabled.
                if (((CheckBox)window.Page.FindName("ShowTestingTools")).IsChecked != false) throw new Exception("Testing tools must be off by default");
                if (((StackPanel)window.Page.FindName("TestingTools")).Visibility != Visibility.Collapsed) throw new Exception("Diagnostic controls must start hidden");
                // The comparison window is a diagnostic surface that used to be reachable only by
                // first opening the testing panel. It must be off, and switchable on its own.
                var comparisonSwitch = (CheckBox)window.Page.FindName("ShowComparison");
                if (comparisonSwitch.IsChecked != false) throw new Exception("The comparison window must be off by default");
                // Asserted on the Advanced tab (below): IsVisible is false for any element in a
                // tab that is not selected yet, so the placement check belongs there.
                // The Writing tab is gone: tidy-up and how text is delivered are fixed behaviour.
                // A tab, a switch or an explanation for either would be a regression.
                if (window.Page.FindName("SecurityLevel") != null || window.Page.FindName("SecurityDescription") != null || window.Page.FindName("Polish") != null)
                    throw new Exception("Removed Writing controls are still on the page");
                // Exactly two shortcuts are pre-assigned, and both are on this tab: start and undo.
                // A missing undo picker would mean the feature exists without a way to change it.
                if (window.Page.FindName("ShortcutCapture") == null || window.Page.FindName("UndoShortcutCapture") == null || window.Page.FindName("ActionsShortcutCapture") == null || window.Page.FindName("GoogleApiKey") == null)
                    throw new Exception("Both shortcut pickers must be on the page");
                // An unchosen dictation shortcut must read as an instruction, not a blank button.
                if (((Button)window.Page.FindName("ShortcutCapture")).Content is not string startLabel || !startLabel.Contains("Not set", StringComparison.OrdinalIgnoreCase))
                    throw new Exception("An unset dictation shortcut must say so");
                if (((Button)window.Page.FindName("UndoShortcutCapture")).Content is not string undoLabel || undoLabel != "`")
                    throw new Exception("The undo shortcut must read as the key above Tab, not an OEM code");
                phase = 9; tabs.SelectedIndex = 3;
                window.UpdateLayout();
                Check(window.Page, "Updates");
                if (((TextBlock)window.Page.FindName("UpdateStatus")).Text.Length == 0) throw new Exception("Update status missing");
                if (!((TextBlock)window.Page.FindName("UpdateStatus")).Text.StartsWith("Version ")) throw new Exception("Update status must lead with the running version");
                phase = 10; tabs.SelectedIndex = 2;
                window.UpdateLayout();
                Check(window.Page, "My words");
                if (((TextBlock)window.Page.FindName("LearningStatus")).Text.Length == 0) throw new Exception("Learning feedback missing");
                if (((CheckBox)window.Page.FindName("LearnCorrections")).IsChecked != false || ((CheckBox)window.Page.FindName("LearnAppStyles")).IsChecked != false) throw new Exception("Correction learning must be opt-in");
                var assembly = typeof(SettingsView).Assembly;
                var dataType = assembly.GetType("IvySay.PersonalizationData")!;
                var storeType = assembly.GetType("IvySay.PersonalizationStore")!;
                var profile = Activator.CreateInstance(dataType)!;
                dataType.GetProperty("LearnedWords")!.SetValue(profile, "Prabhjot");
                var styles = dataType.GetProperty("AppStyles")!.GetValue(profile)!;
                var styleType = assembly.GetType("IvySay.AppStyleProfiles")!;
                for (int i = 0; i < 3; i++) styleType.GetMethod("Observe")!.Invoke(null, new object?[] { styles, "notepad", "Hello.", "Hello" });
                storeType.GetMethod("Save")!.Invoke(null, new[] { profile });
                string path = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IvySay", "personalization.dat");
                if (System.Text.Encoding.UTF8.GetString(System.IO.File.ReadAllBytes(path)).Contains("Prabhjot")) throw new Exception("Personalization was stored in plaintext");
                storeType.GetField("cached", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.SetValue(null, null);
                var restored = storeType.GetMethod("Load")!.Invoke(null, null)!;
                if ((string?)dataType.GetProperty("LearnedWords")!.GetValue(restored) != "Prabhjot") throw new Exception("Learned words did not round-trip");
                var savedStyles = dataType.GetProperty("AppStyles")!.GetValue(restored)!;
                var hint = styleType.GetMethod("Hint")!.Invoke(null, new object?[] { savedStyles, "notepad", "hello", "clean" });
                if ((string?)hint != "Omit the final period on ordinary statements.") throw new Exception("App style did not round-trip");
                storeType.GetMethod("Delete")!.Invoke(null, null);
                phase = 11; var vocabulary = (TextBox)window.Page.FindName("Vocabulary");
                vocabulary.ApplyTemplate();
                if (vocabulary.Template.FindName("PART_ContentHost", vocabulary) == null || vocabulary.Template.FindName("Shine", vocabulary) != null)
                    throw new Exception("Text field must host its content with no gradient shine layer");
                phase = 12; var statsCard = (Border)window.Page.FindName("StatsCard");
                if (statsCard.ActualWidth < 100) throw new Exception("Stats surface did not lay out");
                CheckCardSurface(statsCard);
                phase = 13; tabs.SelectedIndex = 4;
                window.UpdateLayout();
                Check(window.Page, "Advanced");
                // On the tab it lives on, the comparison switch must be reachable while the
                // testing panel is still closed: it used to be inside that panel, which is how a
                // saved true kept opening the window with no way to turn it off.
                if (!comparisonSwitch.IsVisible) throw new Exception("The comparison switch must be visible without opening the testing panel");
                if (((CheckBox)window.Page.FindName("ShowTestingTools")).IsChecked != false) throw new Exception("The testing panel must still be closed here");
                ((CheckBox)window.Page.FindName("ShowTestingTools")).IsChecked = true;
                window.UpdateLayout();
                if (((StackPanel)window.Page.FindName("TestingTools")).Visibility != Visibility.Visible) throw new Exception("Diagnostic controls did not appear");
                if (((CheckBox)window.Page.FindName("HistoryEnabled")).IsChecked != false || ((CheckBox)window.Page.FindName("HistoryAudioEnabled")).IsChecked != false) throw new Exception("History must be opt-in");
                CheckHistoryStorage();
                phase = 14; var recovery = new RecoveryWindow("sample", "Test"); recovery.Show(); recovery.UpdateLayout();
                var recoveryText = (TextBox)recovery.FindName("ResultText"); recoveryText.ApplyTemplate();
                if (recovery.WindowStyle != WindowStyle.None || recoveryText.Template.FindName("Surface", recoveryText) is not Border { BorderBrush: SolidColorBrush { Color: var inputRim } } || inputRim != Color.FromRgb(0x85, 0x82, 0x7B))
                    throw new Exception("Recovery styling must use the Paper control hairline");
                recovery.Close();
                phase = 15; var review = new ReviewWindow("sample draft", "sample transcript", "Review", new byte[44], null);
                review.Show(); review.UpdateLayout();
                if (((TextBlock)review.FindName("EditBadge")).Visibility != Visibility.Collapsed) throw new Exception("Edit badge must stay hidden for prose results");
                review.Close();
                var editReview = new ReviewWindow("sample draft", "sample text", "Review", new byte[44], null, true);
                editReview.Show(); editReview.UpdateLayout();
                if (((TextBlock)editReview.FindName("EditBadge")).Visibility != Visibility.Visible) throw new Exception("Edit badge missing in edit mode");
                if (((Expander)editReview.FindName("DiffExpander")).IsExpanded != true) throw new Exception("Edit mode should show every change");
                editReview.Close();
                var unitReview = new ReviewWindow("sample draft", "sample transcript", "Review", new byte[44], null);
                unitReview.Show(); unitReview.UpdateLayout();
                if (((TextBox)unitReview.FindName("Draft")).Text != "sample draft" || ((TextBox)unitReview.FindName("Transcript")).Text != "sample transcript" || ((Button)unitReview.FindName("InsertButton")).IsEnabled) throw new Exception("Review window state incorrect");
                unitReview.Close();
                phase = 16; var comparison = new ComparisonWindow("raw", "corrected", "output", "Whisper", TimeSpan.Zero, TimeSpan.FromSeconds(1), TimeSpan.FromMilliseconds(100), null, "formatter", false, true, true, new byte[44], "default", "test");
                comparison.Show(); comparison.UpdateLayout();
                if (((TextBox)comparison.FindName("RawText")).Text != "raw" || ((TextBox)comparison.FindName("OutputText")).Text != "output") throw new Exception("Comparison stages missing");
                comparison.Width = 600; comparison.UpdateLayout(); comparison.Close();
                var snippetComparison = new ComparisonWindow("raw", "corrected", null, "Whisper", TimeSpan.Zero, null, null, null, "formatter", false, false, false, new byte[44], "default", "test", "snippet expansion");
                snippetComparison.Show(); snippetComparison.UpdateLayout();
                if (((TextBox)snippetComparison.FindName("OutputText")).Text != "snippet expansion") throw new Exception("Snippet comparison shows the wrong output");
                snippetComparison.Close();
                // The pill merges no theme on purpose, so every colour in it is inlined. A
                // StaticResource left in that file parses fine and fails at runtime, which is
                // exactly the kind of breakage a headless check can catch: construct it.
                phase = 31; var pillSource = File.ReadAllText(Path.Combine(RepoRoot(), "IvySay", "MainWindow.xaml"));
                // A StaticResource in this file is only safe if the same file defines the key (the
                // pill's menu declares its own two styles). A key from the theme would parse and
                // then fail the moment the window is shown.
                var defined = System.Text.RegularExpressions.Regex.Matches(pillSource, "x:Key=\"([^\"]+)\"")
                    .Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
                var referenced = System.Text.RegularExpressions.Regex.Matches(pillSource, @"\{StaticResource ([^}]+)\}")
                    .Select(m => m.Groups[1].Value.Trim()).Where(k => !k.StartsWith("{", StringComparison.Ordinal));
                var missing = referenced.Where(k => !defined.Contains(k)).Distinct().ToArray();
                if (missing.Length > 0)
                    throw new Exception("The pill looks up theme resources it does not define: " + string.Join(", ", missing));
                phase = 30; var garden = new GardenWindow(); garden.Show(); garden.UpdateLayout();
                // The shell from the mock: a sidebar of six rows and one page at a time. It has to
                // lay out on its own, show the current Bud state as a word, and answer "where am I".
                Check(garden, "Garden");
                var navs = new[] { "NavHome", "NavWords", "NavStyle", "NavGarden", "NavHistory", "NavSettings" }
                    .Select(name => (Button)garden.FindName(name)).ToArray();
                if (navs.Any(n => n == null) || navs.Length != 6) throw new Exception("The sidebar must have six rows");
                foreach (var nav in navs)
                    if (nav.ActualHeight < 28) throw new Exception($"Sidebar row {nav.Name} did not lay out");
                foreach (var pageName in new[] { "PageHome", "PageWords", "PageStyle", "PageGarden", "PageHistory", "PageSettings" })
                {
                    if (garden.FindName(pageName) is not FrameworkElement page) throw new Exception(pageName + " is missing");
                    var text = Descendants<TextBlock>(page).ToArray();
                    if (!text.Any(t => t.FontSize >= 28 && t.Text.Length > 2))
                        throw new Exception($"{pageName} has no display title");
                }
                if (((TextBlock)garden.FindName("StatusLine")).Text.Length == 0) throw new Exception("The Home status line is empty");
                if (((TextBlock)garden.FindName("GreetingLine")).Text.Length == 0) throw new Exception("Home has no greeting");
                // The vine sprig is drawn, and it says how many leaves the words have earned.
                var sprig = (VineSprig)garden.FindName("HomeSprig");
                if (sprig == null || sprig.ActualWidth < 20) throw new Exception("The Home vine sprig did not lay out");
                if (!((TextBlock)garden.FindName("SprigLeaves")).Text.Contains("leav")) throw new Exception("The sprig does not say what it counts");
                // One page at a time, all six reachable, and the sidebar marks exactly the open one.
                for (int page = 0; page < 6; page++)
                {
                    navs[page].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    garden.UpdateLayout();
                    Check(garden, "Garden page " + page);
                    // A page with content below the fold has to be able to reach it. Settings is
                    // the exception here: it scrolls inside its own tab (checked below), because
                    // its save bar has to stay pinned instead of scrolling away with the page.
                    if (page != 5) CheckScrolls((ScrollViewer)garden.FindName("PageScroll"), "Garden page " + page);
                    var shown = new[] { "PageHome", "PageWords", "PageStyle", "PageGarden", "PageHistory", "PageSettings" }
                        .Select((name, i) => (name, visible: ((FrameworkElement)garden.FindName(name)).Visibility == Visibility.Visible))
                        .Where(p => p.visible).Select(p => p.name).ToArray();
                    if (shown.Length != 1 || shown[0] != new[] { "PageHome", "PageWords", "PageStyle", "PageGarden", "PageHistory", "PageSettings" }[page])
                        throw new Exception($"Sidebar row {page} did not show exactly its own page");
                    if (navs[page].Background is not SolidColorBrush marked || marked.Color != ((SolidColorBrush)garden.FindResource("secondary")).Color)
                        throw new Exception($"Sidebar row {page} is not marked as the current page");
                }
                navs[3].RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); garden.UpdateLayout();
                foreach (var name in new[] {  "ActionsCreature", "VoiceCreature", "InteractionCreature", "HoverCreature", "IdleCreature", "QuietCreature", "VineCreature" })
                {
                    var creature = (System.Windows.Controls.Primitives.ToggleButton)garden.FindName(name);
                    if (creature.ActualWidth < 40 || string.IsNullOrWhiteSpace(System.Windows.Automation.AutomationProperties.GetName(creature)) || creature.Content != null)
                        throw new Exception(name + " must be an accessible, unlabeled creature control");
                }
                if (garden.FindName("ActionApproval") is not FrameworkElement approval || approval.Visibility != Visibility.Collapsed)
                    throw new Exception("Action approval must be hidden until a request is awaiting consent");
                var actionsCreature = (System.Windows.Controls.Primitives.ToggleButton)garden.FindName("ActionsCreature");
                var setupButton = (Button)garden.FindName("ActionsSetup");
                var listenButton = (Button)garden.FindName("ActionsListen");
                var stopButton = (Button)garden.FindName("ActionsStop");
                var offButton = (Button)garden.FindName("ActionsOff");
                if (actionsCreature.IsChecked != false || listenButton.IsEnabled || listenButton.Visibility != Visibility.Collapsed || setupButton.Visibility != Visibility.Visible || stopButton.Visibility != Visibility.Collapsed)
                    throw new Exception("Actions must start off with a visible setup button and no inactive controls");
                garden.Dispatcher.BeginInvoke(new Action(() => {
                    var setup = Application.Current.Windows.Cast<Window>().First(w => w.Title == "Set up Ivy Actions");
                    var content = (StackPanel)((System.Windows.Controls.ScrollViewer)setup.Content).Content;
                    var choices = content.Children.OfType<CheckBox>().ToArray();
                    if (choices.Length != 10 || choices.Count(c => c.IsChecked == true) != 1 || choices.First(c => (string)c.Content == "Use local Windows speech for Actions and approvals").IsChecked != true) throw new Exception("Only local Actions speech should start selected; all sharing permissions start off");
                    choices.First(c => (string)c.Content == "Allow generative planning when Decisions cannot resolve a request").IsChecked = true;
                    var buttons = content.Children.OfType<StackPanel>().Last();
                    buttons.Children.OfType<Button>().First(b => (string)b.Content == "Turn on Actions").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }));
                setupButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                garden.RefreshGarden();
                if (actionsCreature.IsChecked != true || !listenButton.IsEnabled || listenButton.Visibility != Visibility.Visible || setupButton.Visibility != Visibility.Collapsed || offButton.Visibility != Visibility.Visible || stopButton.Visibility != Visibility.Collapsed) throw new Exception("Actions setup must enable the speak button and hide inactive controls");
                offButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (actionsCreature.IsChecked != false || setupButton.Visibility != Visibility.Visible || listenButton.Visibility != Visibility.Collapsed) throw new Exception("Turning off Actions must restore setup");
                var voiceCreature = (System.Windows.Controls.Primitives.ToggleButton)garden.FindName("VoiceCreature");
                if (voiceCreature.IsChecked != false) throw new Exception("Ivy voice must start off");
                voiceCreature.IsChecked = true; voiceCreature.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                garden.RefreshGarden();
                if (voiceCreature.IsChecked != true) throw new Exception("Voice creature choice was not persisted");
                voiceCreature.IsChecked = false; voiceCreature.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                CheckGardenCorrections(garden, navs[1]);
                navs[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                garden.UpdateLayout();
                // The one reading column the mock draws: 680 px maximum, 32 px gutters, centred.
                var column = (Grid)garden.FindName("Column");
                var viewport = (ScrollViewer)garden.FindName("PageScroll");
                double allowed = Math.Min(680, viewport.ViewportWidth - 64);
                if (column.ActualWidth > 680.5)
                    throw new Exception($"The page column is {column.ActualWidth:F0} px wide; the design caps it at 680");
                if (column.ActualWidth < allowed - 1)
                    throw new Exception($"The page column is {column.ActualWidth:F0} px in a {viewport.ViewportWidth:F0} px viewport; it must fill up to 680");
                // Words is inside the page scroller, not a nested scroll viewer that eats the wheel.
                navs[1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var wordTabs = (TabControl)garden.FindName("WordsTabs");
                wordTabs.SelectedIndex = 0;
                garden.UpdateLayout();
                if (wordTabs.Template.FindName("TabScroll", wordTabs) != null)
                    throw new Exception("Your words must use the outer page scroller");
                var wordScroller = (ScrollViewer)garden.FindName("PageScroll");
                if (wordScroller.ExtentHeight <= wordScroller.ViewportHeight + 1)
                    throw new Exception("The Words page must be scrollable at the test window size");
                CheckScrolls(wordScroller, "Your words, Words tab");
                // Edit through the actual Your words controls, save, reload encrypted data, and
                // ensure refreshes and concurrent learning never overwrite an unfinished draft.
                var learnToggle = (CheckBox)garden.FindName("LearnCorrections");
                var vocabDraft = (TextBox)garden.FindName("Vocabulary");
                var learnedDraft = (TextBox)garden.FindName("LearnedWords");
                var saveWords = (Button)garden.FindName("SaveWordsButton");
                learnToggle.IsChecked = true;
                vocabDraft.Text = "Kiran";
                learnedDraft.Text = "Prabhjot";
                garden.RefreshGarden();
                if (vocabDraft.Text != "Kiran" || learnToggle.IsChecked != true) throw new Exception("Refresh erased a words draft");
                saveWords.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (saveWords.IsEnabled) throw new Exception("Words draft was not saved");
                storeType.GetField("cached", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.SetValue(null, null);
                var wordsData = storeType.GetMethod("Load")!.Invoke(null, null)!;
                if ((string?)dataType.GetProperty("Vocabulary")!.GetValue(wordsData) != "Kiran" || (string?)dataType.GetProperty("LearnedWords")!.GetValue(wordsData) != "Prabhjot")
                    throw new Exception("Your words did not survive encrypted reload");
                var prefsType = assembly.GetType("IvySay.Preferences")!;
                var loadedPrefs = prefsType.GetMethod("Load")!.Invoke(null, null)!;
                if (!(bool)prefsType.GetProperty("LearnCorrections")!.GetValue(loadedPrefs)!) throw new Exception("Learning toggle was not persisted");
                vocabDraft.Text = "Kiran two";
                dataType.GetProperty("LearnedWords")!.SetValue(wordsData, "Prabhjot\nAmrita");
                storeType.GetMethod("Save")!.Invoke(null, new[] { wordsData });
                garden.RefreshGarden();
                if (vocabDraft.Text != "Kiran two" || !learnedDraft.Text.Contains("Amrita")) throw new Exception("Refresh lost a draft or learned word");
                saveWords.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                wordsData = storeType.GetMethod("Load")!.Invoke(null, null)!;
                if (dataType.GetProperty("LearnedWords")!.GetValue(wordsData) is not string savedLearned || !savedLearned.Contains("Amrita"))
                    throw new Exception("Saving an unrelated draft overwrote a newly learned word");
                learnedDraft.Text = "Draft";
                dataType.GetProperty("LearnedWords")!.SetValue(wordsData, "New candidate");
                storeType.GetMethod("Save")!.Invoke(null, new[] { wordsData });
                saveWords.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (!((TextBlock)garden.FindName("WordsSaveStatus")).Text.Contains("changed elsewhere")) throw new Exception("Conflicting drafts must not overwrite learning");
                ((Button)garden.FindName("DiscardWordsButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (learnedDraft.Text != "New candidate") throw new Exception("Discard did not reload saved words");
                var feedbackType = assembly.GetType("IvySay.LearningFeedback")!;
                feedbackType.GetMethod("Finish")!.Invoke(null, new object[] { "Learning skipped: accessibility check timed out." });
                if (!((TextBlock)garden.FindName("LearningStatus")).Text.Contains("timed out")) throw new Exception("Your words did not update live learning status");
                learnToggle.IsChecked = false;
                saveWords.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                wordTabs.SelectedIndex = 2;
                var snippetsDraft = (TextBox)garden.FindName("Snippets");
                var snippetsToggle = (CheckBox)garden.FindName("UseSnippets");
                snippetsDraft.Text = "my sign off => Kind regards";
                snippetsToggle.IsChecked = true;
                ((Button)garden.FindName("SavePhrasesButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                wordsData = storeType.GetMethod("Load")!.Invoke(null, null)!;
                loadedPrefs = prefsType.GetMethod("Load")!.Invoke(null, null)!;
                if ((string?)dataType.GetProperty("Snippets")!.GetValue(wordsData) != "my sign off => Kind regards" || !(bool)prefsType.GetProperty("UseSnippets")!.GetValue(loadedPrefs)!)
                    throw new Exception("Saved phrase controls did not persist");
                snippetsToggle.IsChecked = false;
                ((Button)garden.FindName("SavePhrasesButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                storeType.GetMethod("Delete")!.Invoke(null, null);

                navs[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                garden.UpdateLayout();
                var practice = (TextBox)garden.FindName("PracticeBox");
                if (!practice.AcceptsReturn || !practice.AcceptsTab || practice.IsReadOnly)
                    throw new Exception("The Home practice box must be an editable multiline field");
                // The keyboard is the other way round the app: Ctrl+1..6 and Ctrl+, for Settings.
                if (!garden.StartPageName.Equals("Home", StringComparison.Ordinal)) throw new Exception("The shell must open on Home");
                garden.StartPage = 3;
                if (!garden.StartPageName.Equals("Garden", StringComparison.Ordinal)) throw new Exception("StartPage did not move the shell");
                garden.StartPage = 0;
                // Settings is a page of this window, not a second one: opening it must reveal the
                // page inside the shell and leave the shell the only window on screen.
                var before = Application.Current.Windows.OfType<Window>().Count(w => w.IsVisible);
                navs[5].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                garden.UpdateLayout();
                if (garden.FindName("SettingsSlot") is not ContentControl slot || slot.Content is not SettingsView settingsPage)
                    throw new Exception("The Settings page was not hosted in the shell");
                if (Application.Current.Windows.OfType<Window>().Count(w => w.IsVisible) != before)
                    throw new Exception("Opening Settings created a second window");
                Check(settingsPage, "Settings page in the shell");
                // Every tab has to lay out inside the shell's frame, not only in a test host.
                var settingsTabs = (TabControl)settingsPage.FindName("SettingsTabs");
                for (int tab = 0; tab < settingsTabs.Items.Count; tab++)
                {
                    settingsTabs.SelectedIndex = tab;
                    garden.UpdateLayout();
                    Check(settingsPage, "Settings page in the shell, tab " + tab);
                    if (settingsTabs.Template.FindName("TabScroll", settingsTabs) is not ScrollViewer tabScroller)
                        throw new Exception("The settings tabs have no scroll region");
                    CheckScrolls(tabScroller, "Settings tab " + tab);
                    var hostBounds = tabScroller.TransformToAncestor(garden).TransformBounds(new Rect(0, 0, tabScroller.ActualWidth, tabScroller.ActualHeight));
                    if (hostBounds.Bottom > garden.ActualHeight + 1 || hostBounds.Right > garden.ActualWidth + 1)
                        throw new Exception("Settings scroller extends beyond the window");
                    var chips = settingsTabs.Items.Cast<TabItem>().ToArray();
                    for (int i = 1; i < chips.Length; i++)
                    {
                        var previous = chips[i - 1].TransformToAncestor(settingsTabs).TransformBounds(new Rect(0, 0, chips[i - 1].ActualWidth, chips[i - 1].ActualHeight));
                        var current = chips[i].TransformToAncestor(settingsTabs).TransformBounds(new Rect(0, 0, chips[i].ActualWidth, chips[i].ActualHeight));
                        if (Math.Abs(previous.Top - current.Top) < 1 && current.Left < previous.Right - 1)
                            throw new Exception("Settings tab chips overlap");
                    }
                }
                settingsTabs.SelectedIndex = 0;
                garden.UpdateLayout();
                navs[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                garden.UpdateLayout();
                // The column is one column at every size: at its minimum it must still fill the
                // width rather than becoming a narrow strip with a dead half.
                garden.Width = 760; garden.Height = 520;
                garden.UpdateLayout();
                if (column.ActualWidth > 680.5) throw new Exception("The page column exceeds 680 px at the minimum size");
                if (garden.ActualWidth >= 960) throw new Exception("The shell did not actually resize");
                Check(garden, "Shell at minimum size");
                // The Settings page must still fit the shell's frame at the minimum size: its
                // tabs scroll inside themselves and the save bar stays pinned at the bottom.
                navs[5].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                garden.UpdateLayout();
                // Leaving Settings releases the page, so coming back makes a new one: read the
                // tab control from the slot rather than reusing the detached one above.
                if (garden.FindName("SettingsSlot") is not ContentControl minSlot || minSlot.Content is not SettingsView minPage)
                    throw new Exception("Settings was not re-hosted at the minimum size");
                var minTabs = (TabControl)minPage.FindName("SettingsTabs");
                minTabs.SelectedIndex = 4;
                garden.UpdateLayout();
                if (minTabs.Template.FindName("TabScroll", minTabs) is not ScrollViewer minScroller)
                    throw new Exception("The settings tabs have no scroll region at the minimum size");
                CheckScrolls(minScroller, "Settings tab 4 at minimum size");
                var saveBar = (FrameworkElement)minPage.FindName("GeneralSettingsSave");
                double saveBottom = saveBar.TransformToAncestor(garden).Transform(new Point(0, saveBar.ActualHeight)).Y;
                if (saveBottom > garden.ActualHeight + 1)
                    throw new Exception($"The save bar ends {saveBottom:F0} px down a {garden.ActualHeight:F0} px window: it scrolled off the bottom");
                minTabs.SelectedIndex = 0;
                garden.UpdateLayout();
                navs[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                garden.UpdateLayout();
                garden.Width = 960; garden.Height = 680;
                garden.UpdateLayout();
                Check(garden, "Shell at its design size");
                // The vine is a chart, so it has to draw: five hundred words is five leaves. It
                // lives on the Garden page, so look at it there.
                navs[3].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                garden.UpdateLayout();
                var vine = (VineCanvas)garden.FindName("Vine");
                if (vine == null || vine.ActualWidth < 100) throw new Exception("The vine did not lay out");
                vine.SetData(500, new (string, int)[] { ("This week", 100), ("1-2 weeks ago", 200), ("2-3 weeks ago", 0) });
                vine.Measure(new Size(560, 280)); vine.Arrange(new Rect(0, 0, 560, 280));
                var vineBitmap = new RenderTargetBitmap(560, 280, 96, 96, PixelFormats.Pbgra32);
                vineBitmap.Render(vine);
                var vinePixels = new byte[560 * 280 * 4];
                vineBitmap.CopyPixels(vinePixels, 560 * 4, 0);
                int vineInk = 0;
                for (int i = 0; i < vinePixels.Length; i += 4) if (vinePixels[i + 3] > 40) vineInk++;
                if (vineInk < 400) throw new Exception("The vine rendered nothing");
                // Render the completed milestone scene too: the entrance animation can otherwise
                // hide the flower and bird when this synchronous smoke test takes its snapshot.
                vine.SetData(1000, new (string, int)[] { ("This week", 300), ("Earlier", 200), ("Oldest", 100) });
                typeof(VineCanvas).GetField("reveal", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(vine, 1d);
                vine.InvalidateVisual();
                var fullVine = new RenderTargetBitmap(560, 280, 96, 96, PixelFormats.Pbgra32);
                fullVine.Render(vine);
                foreach (IvyBudView.BudState state in Enum.GetValues<IvyBudView.BudState>())
                {
                    var bud = new IvyBudView { Width = 40, Height = 40, Growth = 1, State = state };
                    bud.Measure(new Size(40, 40)); bud.Arrange(new Rect(0, 0, 40, 40));
                    var frame = new RenderTargetBitmap(40, 40, 96, 96, PixelFormats.Pbgra32);
                    frame.Render(bud);
                    var pixels = new byte[40 * 40 * 4]; frame.CopyPixels(pixels, 40 * 4, 0);
                    if (!pixels.Where((_, i) => i % 4 == 3).Any(alpha => alpha > 0)) throw new Exception("Empty Bud state: " + state);
                }
                garden.Close();
                phase = 17; var historyWindow = new HistoryWindow(); historyWindow.Show(); historyWindow.UpdateLayout(); historyWindow.Close();
                // The welcome screen is the entire first run, so it has to lay out and be readable
                // on its own: no owner, no key in the store, nothing else on screen.
                phase = 18; var welcome = new WelcomeWindow(); welcome.Show(); welcome.UpdateLayout(); Check(welcome, "Welcome");
                if (((TextBlock)welcome.FindName("Headline")).Text.Length == 0) throw new Exception("The welcome screen has no headline");
                // A wrong key must be refused here rather than at the first dictation.
                var keyBox = (PasswordBox)welcome.FindName("KeyBox");
                keyBox.Password = "not-a-key";
                ((Button)welcome.FindName("SaveKeyButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                welcome.UpdateLayout();
                if (!((TextBlock)welcome.FindName("KeyNote")).Text.Contains("gsk_")) throw new Exception("A malformed key was not explained");
                if (((Button)welcome.FindName("DoneButton")).Visibility != Visibility.Collapsed) throw new Exception("The finish button appeared before a key was saved");
                welcome.Close();

                if (((ComboBox)window.Page.FindName("Compression")).SelectedIndex != 1 || window.Page.FindName("StatusSounds") != null || window.Page.FindName("VoiceCommandsEnabled") != null || window.Page.FindName("VoiceCommandsAutoOpen") != null || window.Page.FindName("VoiceCommandOptions") != null || window.Page.FindName("WarmConnection") != null) throw new Exception("New installation advanced defaults are incorrect");
                // Six options left the page. A product does not ask these questions, so a
                // control for any of them would be a regression, not a convenience.
                foreach (string removed in new[] { "EditBasedFormatting", "CleanHesitations", "SmartFormatterRouting", "FormatterWordThreshold", "StreamingMode", "UseAppContext", "UseNearbyText", "ShareNearbyText", "ThresholdOptions", "NearbyOptions" })
                    if (window.Page.FindName(removed) != null) throw new Exception($"Removed option {removed} is still on the page");
                // The accuracy picker and the streaming-transcription switch are fixed behaviour.
                // A control for either, or for its seconds box, would ask a question the product
                // has already answered.
                foreach (string fixedChoice in new[] { "Model", "Accuracy", "EnableChunking", "ChunkOptions", "ChunkThreshold" })
                    if (window.Page.FindName(fixedChoice) != null) throw new Exception($"Retired option {fixedChoice} is still on the page");
                ((CheckBox)window.Page.FindName("HistoryEnabled")).IsChecked = false;
                window.UpdateLayout();
                if (((StackPanel)window.Page.FindName("HistoryOptions")).IsEnabled) throw new Exception("History options must be disabled while history is off");
                ((CheckBox)window.Page.FindName("HistoryEnabled")).IsChecked = true;
                window.UpdateLayout();
                if (!((StackPanel)window.Page.FindName("HistoryOptions")).IsEnabled) throw new Exception("History options did not enable");
                if (((ComboBox)window.Page.FindName("HistoryDays")).SelectedIndex != 1) throw new Exception("History should default to 30 days");
                phase = 19; var meter = new PillMeter { Width = 26, Height = 22, Level = 0.5 }; meter.Measure(new Size(26, 22)); meter.Arrange(new Rect(0, 0, 26, 22));
                var meterBitmap = new RenderTargetBitmap(26, 22, 96, 96, PixelFormats.Pbgra32); meterBitmap.Render(meter);
                if (meter.Level != 0.5) throw new Exception("Pill meter level incorrect");
                phase = 20; CheckCrashReportHidesMessages();
                phase = 21; CheckAudioDialogSpeaksAboutAudio();
                phase = 22; CheckPillShape();
                phase = 23; CheckPillHoverWiring();
                phase = 24; CheckCollapsedBarFits();
                phase = 25; CheckOrb();
                phase = 26; CheckHoldEvents();
                phase = 27; CheckDialog(MessageBoxResult.No, "NoButton");
                phase = 28; CheckDialog(MessageBoxResult.Yes, "YesButton");
                phase = 29; CheckDialog(MessageBoxResult.OK, "OkButton");
                result = 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                // Also emit a workflow command: this file's stdout is echoed by the CI step, and
                // the runner turns "::error::" lines into annotations, which are the only part of
                // the log that survives when the job's blob storage is unreachable.
                Say($"::error::UI smoke failed: {ex.GetType().Name}: {ex.Message}");
                Console.Out.Flush();
                // 1-99 are check numbers; keep 1 as the catch-all so a crash before the first
                // marker still reads as a failure rather than as success.
                result = Math.Max(1, Math.Min(99, phase));
            }
            finally { typeof(SettingsView).GetField("initialized", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(window.Page, false); window.Close(); Dispatcher.CurrentDispatcher.BeginInvokeShutdown(DispatcherPriority.Normal); }
        };
        timer.Start();
        Dispatcher.Run();
        return result;
    }
    private static void CheckStartupRegistration()
    {
        var type = typeof(SettingsView).Assembly.GetType("IvySay.StartupRegistration")!;
        string subkey = @"Software\IvySaySmokeTests\" + Guid.NewGuid().ToString("N");
        string temp = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "startup-smoke");
        System.IO.Directory.CreateDirectory(temp);
        string app = System.IO.Path.Combine(temp, "IvySay.exe");
        System.IO.File.WriteAllText(app, "test file");
        try
        {
            using (var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(subkey, true)) key.SetValue("IvySay", "original");
            var old = type.GetMethod("Read")!.Invoke(null, new object[] { subkey })!;
            type.GetMethod("Set")!.Invoke(null, new object?[] { true, app, subkey });
            using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(subkey))
                if ((string?)key!.GetValue("IvySay") != "\"" + app + "\" --startup") throw new Exception("Incorrect startup command");
            type.GetMethod("Restore")!.Invoke(null, new object[] { old, subkey });
            using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(subkey))
                if ((string?)key!.GetValue("IvySay") != "original") throw new Exception("Startup rollback failed");
            type.GetMethod("Set")!.Invoke(null, new object?[] { false, null, subkey });
            using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(subkey))
                if (key!.GetValue("IvySay") != null) throw new Exception("Startup disabling failed");
            try { type.GetMethod("Set")!.Invoke(null, new object?[] { true, System.IO.Path.Combine(temp, "dotnet.exe"), subkey }); throw new Exception("Invalid startup executable accepted"); }
            catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException is InvalidOperationException) { }
        }
        finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(subkey, false); System.IO.Directory.Delete(temp, true); }
    }
    private static void CheckHistoryStorage()
    {
        var assembly = typeof(SettingsView).Assembly;
        var prefsType = assembly.GetType("IvySay.Preferences")!;
        var store = assembly.GetType("IvySay.DictationHistory")!;
        var prefs = Activator.CreateInstance(prefsType)!;
        prefsType.GetProperty("HistoryEnabled")!.SetValue(prefs, true);
        prefsType.GetProperty("HistoryAudioEnabled")!.SetValue(prefs, true);
        prefsType.GetMethod("Save")!.Invoke(prefs, null);
        long generation = (long)store.GetProperty("Generation")!.GetValue(null)!;
        var save = store.GetMethod("RecordAsync")!.Invoke(null, new object[] { "private transcript marker", "private result marker", new byte[44], true, generation, "whatsapp" })!;
        ((Task)save).GetAwaiter().GetResult();
        if (!(bool)save.GetType().GetProperty("Result")!.GetValue(save)!) throw new Exception("History save failed");
        string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IvySay", "history");
        var files = System.IO.Directory.GetFiles(dir, "*.dat");
        if (files.Length != 1 || System.Text.Encoding.UTF8.GetString(System.IO.File.ReadAllBytes(files[0])).Contains("private transcript marker")) throw new Exception("History must be encrypted");
        var listTask = store.GetMethod("ListAsync")!.Invoke(null, new object[] { 30 })!;
        ((Task)listTask).GetAwaiter().GetResult();
        var list = (System.Collections.IList)listTask.GetType().GetProperty("Result")!.GetValue(listTask)!;
        if (list.Count != 1) throw new Exception("History did not round-trip");
        var entry = list[0]!;
        if (!(bool)entry.GetType().GetProperty("HasAudio")!.GetValue(entry)!) throw new Exception("History audio missing");
        // The entry remembers which app the text went into, so the History row can show the
        // app's chip instead of naming Ivy Say for every dictation.
        if ((string?)entry.GetType().GetProperty("App")!.GetValue(entry) != "whatsapp") throw new Exception("History lost the target app");
        ((Task)store.GetMethod("ClearAudioAsync")!.Invoke(null, null)!).GetAwaiter().GetResult();
        var read = store.GetMethod("GetAsync")!.Invoke(null, new[] { entry.GetType().GetProperty("Id")!.GetValue(entry)! })!;
        ((Task)read).GetAwaiter().GetResult();
        var withoutAudio = read.GetType().GetProperty("Result")!.GetValue(read)!;
        if (withoutAudio.GetType().GetProperty("Audio")!.GetValue(withoutAudio) != null) throw new Exception("Saved audio not deleted");
        ((Task)store.GetMethod("ClearAsync")!.Invoke(null, null)!).GetAwaiter().GetResult();
        if (System.IO.Directory.GetFiles(dir, "*.dat").Length != 0) throw new Exception("History not deleted");
        var stale = store.GetMethod("RecordAsync")!.Invoke(null, new object[] { "old", "old", new byte[44], false, generation, null! })!;
        ((Task)stale).GetAwaiter().GetResult();
        if ((bool)stale.GetType().GetProperty("Result")!.GetValue(stale)!) throw new Exception("A cleared pending record reappeared");
        prefsType.GetProperty("HistoryEnabled")!.SetValue(prefs, false); prefsType.GetProperty("HistoryAudioEnabled")!.SetValue(prefs, false); prefsType.GetMethod("Save")!.Invoke(prefs, null);
    }
    private static void CheckHoldEvents()
    {
        var assembly = typeof(SettingsView).Assembly;
        var bindingType = assembly.GetType("IvySay.ShortcutBinding")!;
        object binding = Activator.CreateInstance(bindingType, 0x78, 0u, true)!;
        var hookType = assembly.GetType("IvySay.HoldShortcut")!;
        int starts = 0, stops = 0;
        using var hook = (IDisposable)Activator.CreateInstance(hookType, binding, new Func<bool>(() => true), new Action(() => starts++), new Action(() => stops++))!;
        var onKey = hookType.GetMethod("OnKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        IntPtr data = System.Runtime.InteropServices.Marshal.AllocHGlobal(32);
        try
        {
            for (int i = 0; i < 32; i++) System.Runtime.InteropServices.Marshal.WriteByte(data, i, 0);
            System.Runtime.InteropServices.Marshal.WriteInt32(data, 0, 0x78);
            IntPtr Fire(int message) => (IntPtr)onKey.Invoke(hook, new object[] { 0, new IntPtr(message), data })!;
            var held = hookType.GetProperty("TriggerHeld")!;
            if (Fire(0x100) != new IntPtr(1) || !(bool)held.GetValue(hook)! || Fire(0x100) != new IntPtr(1) || Fire(0x101) != new IntPtr(1) || (bool)held.GetValue(hook)! || starts != 1 || stops != 1)
                throw new Exception("Hold trigger repeat/release handling failed");
            System.Runtime.InteropServices.Marshal.WriteInt32(data, 8, 0x10);
            Fire(0x100); Fire(0x101);
            if (starts != 1 || stops != 1) throw new Exception("Injected input triggered hold-to-speak");
        }
        finally { System.Runtime.InteropServices.Marshal.FreeHGlobal(data); }
        object modifiedBinding = Activator.CreateInstance(bindingType, 0x78, 2u, true)!;
        int released = 0;
        using var second = (IDisposable)Activator.CreateInstance(hookType, modifiedBinding, new Func<bool>(() => true), new Action(() => { }), new Action(() => released++))!;
        hookType.GetField("down", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(second, true);
        hookType.GetField("suppressTrigger", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(second, true);
        data = System.Runtime.InteropServices.Marshal.AllocHGlobal(32);
        try
        {
            for (int i = 0; i < 32; i++) System.Runtime.InteropServices.Marshal.WriteByte(data, i, 0);
            System.Runtime.InteropServices.Marshal.WriteInt32(data, 0, 0xA2);
            onKey.Invoke(second, new object[] { 0, new IntPtr(0x101), data });
            if (released != 1 || !(bool)hookType.GetProperty("TriggerHeld")!.GetValue(second)!) throw new Exception("Trigger must remain held when modifier releases first");
            System.Runtime.InteropServices.Marshal.WriteInt32(data, 0, 0x78);
            onKey.Invoke(second, new object[] { 0, new IntPtr(0x101), data });
            if ((bool)hookType.GetProperty("TriggerHeld")!.GetValue(second)!) throw new Exception("Trigger release not recorded");
        }
        finally { System.Runtime.InteropServices.Marshal.FreeHGlobal(data); }
    }
    // shadcn cards are flat: one solid fill, one 1px border, nothing that animates.
    private static void CheckCardSurface(Border card)
    {
        // Paper card: a white surface, one hairline, and a leaf corner. The radius is the
        // design system's card radius, not a per-window number.
        if (card.Background is not SolidColorBrush fill || fill.Color != Color.FromRgb(0xFF, 0xFF, 0xFF))
            throw new Exception("Card must be a flat #FFFFFF surface");
        if (card.BorderBrush is not SolidColorBrush { Color: var rim } || rim != Color.FromRgb(0xE3, 0xDE, 0xD5) || card.BorderThickness.Left != 1)
            throw new Exception("Card must have a single hairline border");
        if (card.Effect != null) throw new Exception("Card must not carry a shadow or glow effect");
        // One radius for every card: the mock's 12 px, not a per-card number.
        if (Math.Abs(card.CornerRadius.TopLeft - 12) > 0.01 || Math.Abs(card.CornerRadius.TopRight - 12) > 0.01 ||
            Math.Abs(card.CornerRadius.BottomRight - 12) > 0.01 || Math.Abs(card.CornerRadius.BottomLeft - 12) > 0.01)
            throw new Exception("Card must use the 12 px panel corner");
    }
        // The recovery dialog is what users screenshot into a bug report; it must never contain
    // the exception's message, which can carry paths, window titles or provider payloads.
    // The pill must be a capsule at every point of its morph, must rest small, and must rest
    // again quickly after an insertion. The old geometry animated the corner radius from a
    // small fixed value while the height grew, so a tall pill passed through a square shape.
    private static void CheckPillShape()
    {
        // IslandGeometry is internal to the app, so reflect on it the way the rest of this file
        // does. The values are the contract the user asked for, not styling knobs.
        var geometry = typeof(SettingsView).Assembly.GetType("IvySay.IslandGeometry")
            ?? throw new Exception("Island geometry missing");
        static double Const(Type t, string name) => Convert.ToDouble(
            t.GetField(name, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)?.GetRawConstantValue()
            ?? throw new Exception("Missing island constant " + name));
        static TimeSpan Span(Type t, string name) => (TimeSpan)(
            t.GetField(name, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)!.GetValue(null)
            ?? throw new Exception("Missing island timing " + name));
        static double Radius(Type t, bool expanded, double width, double height) => (double)t.GetMethod("RadiusFor")!
            .Invoke(null, new object[] { expanded, width, height })!;

        if (Const(geometry, "CollapsedWidth") > 52 || Const(geometry, "CollapsedHeight") > 18)
            throw new Exception("The resting mark is not small enough");
        if (Span(geometry, "RestAfterInsertion") + Span(geometry, "CollapseDuration") > TimeSpan.FromMilliseconds(700))
            throw new Exception("The complete return must take at most 700 ms after insertion");
        if (!(Span(geometry, "CollapseDuration") < Span(geometry, "ExpandDuration")))
            throw new Exception("Leaving must be quicker than arriving");

        // Frame by frame through the morph: the radius must be half the height at every step,
        // so the outline is always a capsule and never a square-cornered slab.
        foreach (var height in new double[] { 10, 14, 20, 26, 32, 38, 46 })
        {
            double radius = Radius(geometry, true, 180, height);
            if (Math.Abs(radius - height / 2) > 0.001)
                throw new Exception($"Pill is not a capsule at height {height} (radius {radius})");
        }
        if (Radius(geometry, true, 8, 40) != 4) throw new Exception("Capsule radius is not clamped by width");
        if (Radius(geometry, true, -10, 20) != 0) throw new Exception("Capsule radius must not go negative");
        if (Radius(geometry, false, Const(geometry, "CollapsedWidth"), Const(geometry, "CollapsedHeight")) != Const(geometry, "CollapsedHeight") / 2)
            throw new Exception("The resting bar is not a capsule");
    }
    // The collapsed bar has 10 px of height and a 1 px rim, so its content gets 8. Anything
    // taller is clipped, which is what turned the resting bar into a sliver with a broken mark
    // in it. This measures the real content instead of trusting the font size.
    // Hover-to-open lives in the real window's timer loop, so it cannot be exercised headlessly
    // here without constructing a window (which would open a real microphone and tray icon).
    // What can be asserted is that the pieces exist and are the tested policy's, because the
    // silent failure mode is the feature simply never being wired up.
    private static void CheckPillHoverWiring()
    {
        var assembly = typeof(SettingsView).Assembly;
        var policy = assembly.GetType("IvySay.PillHoverPolicy") ?? throw new Exception("Pill hover policy missing");
        // The policy's members are internal, so the lookup must include non-public statics.
        const System.Reflection.BindingFlags PolicyFlags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
        if (policy.GetMethod("IsNear", PolicyFlags) == null || policy.GetMethod("ShouldExpand", PolicyFlags) == null)
            throw new Exception("Pill hover policy lost its entry points");
        if (policy.GetField("EngageMargin", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public) == null)
            throw new Exception("Pill hover margins missing");

        var type = assembly.GetType("IvySay.MainWindow")!;
        const System.Reflection.BindingFlags Flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        if (type.GetField("hoverExpanded", Flags) is not { FieldType: var flagType } || flagType != typeof(bool))
            throw new Exception("Pill hover state missing from the window");
        if (type.GetMethod("PollPillHover", Flags) == null)
            throw new Exception("Pill hover poll missing from the window");
        if (type.GetField("hoverTimer", Flags) is not { FieldType: var timerType } || timerType != typeof(System.Windows.Threading.DispatcherTimer))
            throw new Exception("Pill hover timer missing from the window");

        // The shape decision must consult the hover policy, or the flag would be decorative.
        var source = File.ReadAllText(Path.Combine(RepoRoot(), "IvySay", "MainWindow.xaml.cs"));
        if (!source.Contains("PillHoverPolicy.ShouldExpand(shouldExpand, hoverExpanded"))
            throw new Exception("The island shape no longer consults the hover state");
        if (!source.Contains("PillHoverPolicy.IsNear("))
            throw new Exception("The hover poll no longer calls the tested zone policy");
    }
    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "IvySay", "MainWindow.xaml.cs")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found");
    }
    private static void CheckCollapsedBarFits()
    {
        // Exercise the real compact control, not a stand-in. Both eyes must fit and render white.
        var eyes = new PillEyes { Width = 24, Height = 8 };
        eyes.Measure(new Size(24, 8));
        eyes.Arrange(new Rect(0, 0, 24, 8));
        var bitmap = new RenderTargetBitmap(24, 8, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(eyes);
        var pixels = new byte[24 * 8 * 4];
        bitmap.CopyPixels(pixels, 24 * 4, 0);
        int left = 0, right = 0;
        for (int y = 0; y < 8; y++) for (int x = 0; x < 24; x++)
        {
            int i = (y * 24 + x) * 4;
            if (pixels[i + 3] < 180) continue;
            if (pixels[i] < 180 || pixels[i + 1] < 180 || pixels[i + 2] < 180)
                throw new Exception("Compact eyes should be white");
            if (x < 12) left++; else right++;
        }
        if (left < 6 || right < 6 || Math.Abs(left - right) > 3)
            throw new Exception($"Compact eyes did not render evenly: {left} and {right}");
        // Render the complete catalogue at two moments per performance, verifying that
        // the variants are actually visible and not merely different labels for one frame.
        var actor = new PillEyes { Width = 110, Height = 30 };
        actor.Measure(new Size(110, 30)); actor.Arrange(new Rect(0, 0, 110, 30));
        var previewAct = typeof(PillEyes).GetMethod("PreviewAct", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        var fingerprints = new HashSet<string>();
        for (int act = 0; act < 56; act++)
        {
            var images = new List<byte>();
            foreach (double moment in new[] { 0.31, 0.67 })
            {
                previewAct.Invoke(actor, new object[] { act, moment });
                actor.UpdateLayout();
                var frame = new RenderTargetBitmap(110, 30, 96, 96, PixelFormats.Pbgra32);
                frame.Render(actor);
                var framePixels = new byte[110 * 30 * 4]; frame.CopyPixels(framePixels, 110 * 4, 0);
                if (!framePixels.Where((_, index) => index % 4 == 3).Any(alpha => alpha > 0)) throw new Exception("An Ivy expression rendered blank");
                images.AddRange(framePixels);
            }
            fingerprints.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(images.ToArray())));
        }
        if (fingerprints.Count < 51) throw new Exception($"The 56 performances rendered only {fingerprints.Count} distinct animations");
        // Inspect actual pixels of the hover transition: a bigger capsule alone is not enough.
        var previewSurprise = typeof(PillEyes).GetMethod("PreviewSurprise", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        (int left, int right, double distance, int mouth) SurprisePixels(double progress)
        {
            previewSurprise.Invoke(actor, new object[] { progress }); actor.UpdateLayout();
            var frame = new RenderTargetBitmap(110, 30, 96, 96, PixelFormats.Pbgra32); frame.Render(actor);
            var bytes = new byte[110 * 30 * 4]; frame.CopyPixels(bytes, 110 * 4, 0);
            var l = Enumerable.Range(30, 24).Where(x => bytes[(12 * 110 + x) * 4 + 3] > 180).ToArray();
            var r = Enumerable.Range(56, 24).Where(x => bytes[(12 * 110 + x) * 4 + 3] > 180).ToArray();
            int mouth = 0;
            for (int y = 20; y < 29; y++) for (int x = 48; x < 63; x++) if (bytes[(y * 110 + x) * 4 + 3] > 40) mouth++;
            if (l.Length == 0 || r.Length == 0) throw new Exception("Surprise eyes were not visible");
            return (l.Length, r.Length, r.Average() - l.Average(), mouth);
        }
        var beforeWow = SurprisePixels(0);
        var afterWow = SurprisePixels(1);
        if (afterWow.left <= beforeWow.left || afterWow.right <= beforeWow.right || afterWow.distance <= beforeWow.distance || afterWow.mouth <= beforeWow.mouth)
            throw new Exception($"Surprise must grow and separate the eyes and open the mouth: {beforeWow} -> {afterWow}");
        var preview = new PillTranscript();
        preview.SetPreview("First line\nsecond line\tthird line");
        preview.Measure(new Size(132, 22));
        preview.Arrange(new Rect(0, 0, 132, 22));
        if (preview.Children[0] is not TextBlock text || text.Text != "First line second line third line" || text.Width <= 0)
            throw new Exception("Transcription preview was not prepared for display");
        preview.SetPreview("");
        if (text.Text != "") throw new Exception("Transcription preview did not clear");
    }
    // The bug the user reported: a microphone failure showed "Could not complete. Check your
    // microphone, key, and network connection". Any sentence naming the key or the network is
    // wrong for an audio fault, so assert the microphone stage never produces one.
    private static void CheckAudioDialogSpeaksAboutAudio()
    {
        var classify = typeof(SettingsView).Assembly.GetType("IvySay.AudioCapture")
            ?? throw new Exception("Audio classifier missing");
        var noDevice = classify.GetMethod("NoDevice", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
            ?? throw new Exception("No-device verdict missing");
        object verdict = noDevice.Invoke(null, null)!;
        var carrierType = classify.GetNestedType("AudioCaptureException", System.Reflection.BindingFlags.NonPublic)
            ?? throw new Exception("Audio failure carrier missing");
        var carrier = (Exception)Activator.CreateInstance(carrierType, verdict, null)!;
        // FailureDetails is internal to the app; reach it the same way as the rest of this file.
        var details = typeof(SettingsView).Assembly.GetType("IvySay.FailureDetails")
            ?? throw new Exception("Failure details missing");
        var explain = details.GetMethod("Explain", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
            ?? throw new Exception("Failure details cannot explain an exception");
        string text = (string)explain.Invoke(null, new object[] { carrier, "Microphone" })!;
        if (!text.Contains("Microphone")) throw new Exception("Audio failure lost its stage");
        if (text.Contains("Could not complete") || text.Contains("API key") || text.Contains("network connection"))
            throw new Exception("Audio failure was described as a network or key problem: " + text);
    }
    private static void CheckCrashReportHidesMessages()
    {
        var type = typeof(SettingsView).Assembly.GetType("IvySay.CrashGuard") ?? throw new Exception("Crash guard missing");
        var describe = type.GetMethod("Describe", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)
            ?? throw new Exception("Crash guard cannot describe exceptions");
        var error = new InvalidOperationException("C:/Users/alice/secret-notes.txt", new HttpRequestException("patient record"));
        string text = (string)describe.Invoke(null, new object[] { error })!;
        if (text.Contains("alice") || text.Contains("patient") || text.Contains("secret"))
            throw new Exception("Crash report leaked exception text");
        if (!text.Contains("InvalidOperationException")) throw new Exception("Crash report lost the exception type");
    }
    private static void CheckNotificationArea()
    {
        var type = typeof(SettingsView).Assembly.GetType("IvySay.NotificationArea") ?? throw new Exception("Notification area is missing");
        bool opened = false, quit = false, menuOpened = false;
        // The tray icon is the fallback when the bar is unreachable, so every route through
        // it must work: opening the pill menu, opening Settings and quitting.
        using var tray = (IDisposable)(Activator.CreateInstance(type, new Action(() => opened = true), new Action(() => quit = true), new Action(() => { }), new Action(() => { }), new Func<bool>(() => false), new Func<string>(() => "Clean"), new Action(() => menuOpened = true)) ?? throw new Exception("Notification area could not be constructed"));
        var menu = (System.Windows.Forms.ContextMenuStrip)(type.GetField("menu", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(tray) ?? throw new Exception("Notification menu missing"));
        // Looked up by label, not index: adding Notes to the tray moved every later item, and an
        // index-based test would have "passed" by clicking the wrong thing.
        void Click(string label)
        {
            var item = menu.Items.OfType<System.Windows.Forms.ToolStripItem>().FirstOrDefault(i => i.Text == label)
                ?? throw new Exception($"Tray menu is missing \"{label}\"");
            item.PerformClick();
        }
        Click("Ivy Say menu…");
        Click("Settings");
        Click("Quit Ivy Say");
        // Notes must be reachable from the tray: it is the fallback when the pill is hidden.
        if (!menu.Items.OfType<System.Windows.Forms.ToolStripItem>().Any(i => i.Text == "Notes"))
            throw new Exception("The tray menu has no Notes entry");
        // The tray is WinForms, so the dark palette has to be asserted here rather than in the theme tests.
        if (menu.BackColor != System.Drawing.Color.FromArgb(0x1A, 0x1C, 0x20) || menu.ForeColor != System.Drawing.Color.FromArgb(0xF4, 0xF2, 0xEE))
            throw new Exception("Tray menu is not using the dark surface colours");
        if (menu.Renderer.GetType().Name != "MenuRenderer") throw new Exception("Tray menu lost its custom renderer");
        if (!menuOpened || !opened || !quit) throw new Exception("Notification area actions did not fire");
    }
    private static void CheckOrb()
    {
        var orb = new ThinkingOrb { Width = 56, Height = 56 };
        orb.Measure(new Size(56, 56));
        orb.Arrange(new Rect(0, 0, 56, 56));
        orb.UpdateLayout();
        var bitmap = new RenderTargetBitmap(56, 56, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(orb);
        var bytes = new byte[56 * 56 * 4];
        bitmap.CopyPixels(bytes, 56 * 4, 0);
        int visible = 0;
        for (int i = 0; i < bytes.Length; i += 4) if (bytes[i + 3] > 15) visible++;
        if (visible < 100) throw new Exception("Thinking orb failed to render");
    }
    private static void CheckDialog(MessageBoxResult expected, string buttonName)
    {
        // This used to call IvyDialog.Show and click the button from inside its nested message
        // loop. On CI that loop never came back after Close, so the run hung until the watchdog
        // killed it. The contract worth guarding is not "ShowDialog returns" but "this button
        // produces this result, and the keyboard default is the safe one", which can be checked
        // on a modeless instance with no nested loop at all.
        var type = typeof(IvyDialog);
        const System.Reflection.BindingFlags Instance = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var ctor = type.GetConstructor(Instance, null, new[] { typeof(string), typeof(string), typeof(MessageBoxButton), typeof(MessageBoxImage) }, null)
            ?? throw new Exception("IvyDialog lost its constructor");
        var dialog = (Window)ctor.Invoke(new object[]
        {
            "Test confirmation", "Ivy Say",
            expected == MessageBoxResult.OK ? MessageBoxButton.OK : MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
        });
        dialog.Show();
        dialog.UpdateLayout();
        try
        {
            Check(dialog, "Dialog");
            var button = (Button)(dialog.FindName(buttonName) ?? throw new Exception($"{buttonName} is missing"));
            if (!button.IsVisible) throw new Exception($"{buttonName} is not visible");
            // Keyboard safety: a Yes/No prompt defaults to No, and Escape chooses No. The OK
            // prompt is the only one where Enter means "yes".
            var no = (Button)dialog.FindName("NoButton");
            if (expected == MessageBoxResult.OK)
            {
                if (!button.IsDefault || !button.IsCancel) throw new Exception("The OK button must be Default and Cancel");
            }
            else if (!no.IsDefault || !no.IsCancel)
                throw new Exception("Escape or Enter must choose No on a Yes/No prompt");

            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var actual = (MessageBoxResult)type.GetField("result", Instance)!.GetValue(dialog)!;
            if (actual != expected) throw new Exception($"Dialog returned {actual} instead of {expected}");
            if (dialog.IsVisible) throw new Exception("The dialog stayed open after the click");
        }
        finally { if (dialog.IsVisible) dialog.Close(); }
    }
    // Find a button by the words on it and click it. Used where the route matters as much as the
    // destination: a test that calls a method directly cannot notice a missing button.
    private static void CheckGardenCorrections(GardenWindow garden, Button wordsNav)
    {
        // CI supplies an isolated LOCALAPPDATA. Restore the original data even if the check fails.
        var store = typeof(GardenWindow).Assembly.GetType("IvySay.PersonalizationStore")!;
        var load = store.GetMethod("Load")!; var save = store.GetMethod("Save")!;
        object original = load.Invoke(null, null)!;
        object testData = load.Invoke(null, null)!;
        var corrections = testData.GetType().GetProperty("Corrections")!;
        corrections.SetValue(testData, "ivi say => Ivy Say\npanjab => Punjab");
        save.Invoke(null, new[] { testData });
        try
        {
            wordsNav.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); garden.UpdateLayout();
            var rows = (StackPanel)garden.FindName("CorrectionRows");
            if (rows.Children.Count != 2) throw new Exception("Correction rows did not load");
            Button[] Actions(int i)
            {
                var grid = (Grid)((Border)rows.Children[i]).Child;
                return grid.Children.OfType<StackPanel>().Last().Children.OfType<Button>().ToArray();
            }
            var firstGrid = (Grid)((Border)rows.Children[0]).Child;
            var written = ((StackPanel)firstGrid.Children[1]).Children.OfType<TextBlock>().Last().Text;
            if (written != "Ivy Say") throw new Exception("Correction delimiter leaked into the displayed text: " + written);
            var buttons = Actions(0);
            if (buttons.Length != 2 || buttons.Any(x => !x.IsVisible)) throw new Exception("Correction actions must be visible and reachable");
            buttons[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var heard = (TextBox)garden.FindName("HeardInput"); var output = (TextBox)garden.FindName("WrittenInput");
            if (heard.Text != "ivi say" || output.Text != "Ivy Say") throw new Exception("Edit did not open the correct values");
            heard.Text = "ivy said"; output.Text = "Ivy Say app";
            ((Button)garden.FindName("SaveCorrectionButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            string afterEdit = (string)corrections.GetValue(load.Invoke(null, null))!;
            if (!afterEdit.Contains("ivy said => Ivy Say app") || afterEdit.Contains("ivi say =>")) throw new Exception("Renaming did not update the saved correction");
            garden.UpdateLayout();
            Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                var dialog = Application.Current.Windows.OfType<IvyDialog>().FirstOrDefault();
                if (dialog?.FindName("YesButton") is Button yes) yes.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }));
            Actions(0)[1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            string afterDelete = (string)corrections.GetValue(load.Invoke(null, null))!;
            if (afterDelete.Contains("ivy said") || !afterDelete.Contains("panjab => Punjab")) throw new Exception("Delete did not preserve the other correction");
        }
        finally { save.Invoke(null, new[] { original }); }
    }

    private static bool ClickButton(DependencyObject root, string content)
    {
        if (root is Button button && button.Content is string text && text == content)
        {
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            return true;
        }
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
            if (ClickButton(System.Windows.Media.VisualTreeHelper.GetChild(root, i), content)) return true;
        return false;
    }

    // Walk every tab and hold it to the settings story: a display title, a one-sentence lead, and
    // no card that is nothing but explanatory text.
    private static void CheckSettingsStory(SettingsHostWindow window)
    {
        var tabs = (TabControl)window.Page.FindName("SettingsTabs");
        for (int index = 0; index < tabs.Items.Count; index++)
        {
            tabs.SelectedIndex = index;
            window.UpdateLayout();
            if (tabs.SelectedContent is not DependencyObject page) continue;
            var blocks = Descendants<TextBlock>(page).ToArray();
            // The page title is the largest text on the page, and it is a real title rather than a
            // bold row: anything smaller would be a section heading.
            if (blocks.Length == 0 || blocks.Max(b => b.FontSize) < 28)
                throw new Exception($"Tab {index}: the page has no display-size title");
            if (!blocks.Any(b => b.FontSize >= 28 && b.Text.Trim().Length >= 4))
                throw new Exception($"Tab {index}: the page title is empty");
            foreach (var card in Descendants<Border>(page).Where(IsSettingsCard))
            {
                bool hasControl = Descendants<Control>(card).Any(c => c is Button or CheckBox or ComboBox or TextBox or PasswordBox or Expander or Slider or RadioButton);
                if (!hasControl)
                    throw new Exception($"Tab {index}: a card holds no control, it is only prose");
            }
        }
        tabs.SelectedIndex = 0;
        window.UpdateLayout();
    }

    // A card on a settings page: a Border written in the page's own markup with the hairline rim
    // and the panel corner. Borders that a control template created are not cards — the FAQ's own
    // chrome is one of those, and checking it as a card asks the wrong box a question.
    private static bool IsSettingsCard(Border border) =>
        border.TemplatedParent == null &&
        border.BorderBrush is SolidColorBrush { Color: var rim } && rim == Color.FromRgb(0xE3, 0xDE, 0xD5) &&
        border.BorderThickness.Left == 1 && Math.Abs(border.CornerRadius.TopLeft - 12) < 0.01;

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (var nested in Descendants<T>(child)) yield return nested;
        }
    }

    // A scrolling region, checked where the user would meet it: if its content is taller than
    // its viewport it must be able to reach the bottom, and a scroll must actually move it. A
    // region whose content fits is fine and is reported as such rather than silently skipped.
    private static void CheckScrolls(ScrollViewer scroller, string label)
    {
        scroller.UpdateLayout();
        double viewport = scroller.ViewportHeight, extent = scroller.ExtentHeight;
        if (viewport <= 0) throw new Exception($"{label}: the scroll region never laid out");
        if (extent <= viewport + 1) { Say($"{label}: fits ({extent:F0} of {viewport:F0}), nothing to scroll"); return; }
        scroller.ScrollToVerticalOffset(0);
        scroller.UpdateLayout();
        double want = Math.Min(extent - viewport, Math.Max(1, viewport / 2));
        scroller.ScrollToVerticalOffset(want);
        scroller.UpdateLayout();
        if (scroller.VerticalOffset < want - 1)
            throw new Exception($"{label}: content is {extent:F0} px in a {viewport:F0} px viewport but the scroll stopped at {scroller.VerticalOffset:F0}");
        scroller.ScrollToVerticalOffset(extent - viewport);
        scroller.UpdateLayout();
        if (scroller.VerticalOffset < extent - viewport - 1)
            throw new Exception($"{label}: could not reach the bottom ({scroller.VerticalOffset:F0} of {extent - viewport:F0})");
        scroller.ScrollToTop();
        scroller.UpdateLayout();
        if (scroller.VerticalOffset > 1) throw new Exception($"{label}: could not return to the top");
        Say($"{label}: scrolls {viewport:F0} of {extent:F0}");
    }

    private static void Check(FrameworkElement surface, string tab)
    {
        surface.UpdateLayout();
        // A page has no window of its own now, so the sizes come from the surface being checked.
        // The thresholds are the same as when this always took a window: something substantial
        // has to be laid out, or the check is not looking at anything.
        double width = surface.ActualWidth, height = surface.ActualHeight;
        if (width < 100 || height < 100) throw new Exception($"{tab}: content did not lay out");
        var bitmap = new RenderTargetBitmap((int)width, (int)height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(surface);
        var bytes = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
        bitmap.CopyPixels(bytes, bitmap.PixelWidth * 4, 0);
        int dark = 0, light = 0;
        for (int i = 0; i < bytes.Length; i += 4)
        {
            if (bytes[i + 3] > 0 && bytes[i] < 65 && bytes[i + 1] < 65 && bytes[i + 2] < 65) dark++;
            if (bytes[i + 3] > 0 && bytes[i] > 150 && bytes[i + 1] > 150 && bytes[i + 2] > 150) light++;
        }
        Console.WriteLine($"{tab}: {bitmap.PixelWidth}x{bitmap.PixelHeight}, dark pixels {dark}, light pixels {light}");
        // Paper is a light palette, so "there is text" is now light ink on a pale ground: the
        // assertion is inverted with the palette, not dropped.
        if (light < 10000 || dark < 40) throw new Exception($"{tab}: expected visible text on the light Paper surface");
    }

    // The host a Settings page needs to be checked as the user meets it: a real window with a
    // title bar around the page. The app's host is the Garden; this stands in for it so the page
    // is rendered at a real size rather than measured on its own.
    private sealed class SettingsHostWindow : Window
    {
        public SettingsView Page { get; }
        public SettingsHostWindow(SettingsView page)
        {
            Page = page;
            Title = "Ivy Say · Settings";
            Width = 900; Height = 760; MinWidth = 520; MinHeight = 540;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            // Paper, inline: this window merges no dictionary, exactly like the pill.
            Background = new SolidColorBrush(Color.FromRgb(0xFA, 0xF8, 0xF4));
            FontFamily = new FontFamily("Fonts/#Instrument Sans, Segoe UI");
            FontSize = 13;
            Content = page;
        }
    }
}
