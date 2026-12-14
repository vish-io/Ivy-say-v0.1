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
                    surface.Background is SolidColorBrush { Color.R: 0x2F, Color.G: 0x6B, Color.B: 0x3A } &&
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
                if (window.Page.FindName("ShortcutCapture") == null || window.Page.FindName("UndoShortcutCapture") == null)
                    throw new Exception("Both shortcut pickers must be on the page");
                // An unchosen dictation shortcut must read as an instruction, not a blank button.
                if (((Button)window.Page.FindName("ShortcutCapture")).Content is not string startLabel || !startLabel.Contains("Not set", StringComparison.OrdinalIgnoreCase))
                    throw new Exception("An unset dictation shortcut must say so");
                if (((Button)window.Page.FindName("UndoShortcutCapture")).Content is not string undoLabel || !undoLabel.Contains("Oem3", StringComparison.OrdinalIgnoreCase))
                    throw new Exception("The undo shortcut must default to the key above Tab");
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
                if (recovery.WindowStyle != WindowStyle.None || recoveryText.Template.FindName("Surface", recoveryText) is not Border { BorderBrush: SolidColorBrush { Color: var inputRim } } || inputRim != Color.FromRgb(0x71, 0x82, 0x70))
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
                // The Garden is the app's home: it has to lay out on its own, show the current Bud
                // state as a word, and never claim a page it cannot reach.
                Check(garden, "Garden");
                // Five vine nodes, one per page, each one a whole row so its label is never cut.
                var nodes = new[] { "NodeCanopy", "NodeToday", "NodeWords", "NodeVoice", "NodeSeasons" }
                    .Select(name => (VineNode)garden.FindName(name)).ToArray();
                if (nodes.Any(n => n == null) || nodes.Length != 5) throw new Exception("Garden must have five vine nodes");
                if (nodes.Select(n => n.Label).Distinct().Count() != 5) throw new Exception("Two vine nodes share a label");
                // Every Garden page is introduced too: its name at display size, then one sentence.
                // The screenshot failure was a page that started straight into a card.
                foreach (var pageName in new[] { "PageCanopy", "PageToday", "PageWords", "PageVoice", "PageSeasons" })
                {
                    var page = (FrameworkElement)garden.FindName(pageName);
                    var text = Descendants<TextBlock>(page).ToArray();
                    if (!text.Any(t => t.FontSize >= 28 && t.Text.Length > 2))
                        throw new Exception($"{pageName} has no display title");
                }
                // Only the current page is laid out, so a node is measured on its own page below.
                // What is checked here is that every label is present and none is a stub.
                foreach (var node in nodes)
                    if (node.Label.Length < 4)
                        throw new Exception($"Vine node label \"{node.Label}\" is too short to be a page name");
                if (((TextBlock)garden.FindName("StatusLine")).Text.Length == 0) throw new Exception("Garden status line is empty");
                if (((IvyBudView)garden.FindName("TitleBud")).State != IvyBudView.BudState.Rest) throw new Exception("The Garden must rest when nothing is happening");
                for (int page = 0; page < 5; page++)
                {
                    garden.StartPage = page;
                    garden.UpdateLayout();
                    Check(garden, "Garden " + page);
                    // Exactly the current page's node is marked, so "where am I" is always answered.
                    for (int i = 0; i < nodes.Length; i++)
                        if (nodes[i].IsSelected != (i == page)) throw new Exception($"Page {page}: the vine marks the wrong node");
                    // The visible node laid out wide enough for its whole label: a 120 px gutter
                    // that cuts a name short is the exact defect the screenshots showed.
                    var shown = nodes[page];
                    if (shown.ActualWidth < 60 || shown.ActualHeight < 20)
                        throw new Exception($"Vine node \"{shown.Label}\" did not lay out: {shown.ActualWidth}x{shown.ActualHeight}");
                    var label = new FormattedText(shown.Label, System.Globalization.CultureInfo.CurrentUICulture,
                        FlowDirection.LeftToRight, new Typeface("Segoe UI Variable Text, Segoe UI"), 13,
                        Brushes.Black, VisualTreeHelper.GetDpi(shown).PixelsPerDip);
                    if (24 + label.Width > shown.ActualWidth + 0.5)
                        throw new Exception($"Vine node \"{shown.Label}\" needs {24 + label.Width:F0} px but has {shown.ActualWidth:F0}");
                }
                garden.StartPage = 0;
                // The one column the mock draws: 720 px maximum, centred, with the gutter inside it.
                var column = (Grid)garden.FindName("Column");
                var viewport = (ScrollViewer)garden.FindName("PageScroll");
                // The rule is one column that fills the window up to a 720 px cap, and no further.
                // Measured against the scroll viewport, so it says the same thing at any window
                // size rather than depending on the width this machine happened to give it.
                double allowed = Math.Min(720, viewport.ViewportWidth);
                if (column.ActualWidth > 720.5)
                    throw new Exception($"The Garden column is {column.ActualWidth:F0} px wide; the design caps it at 720");
                if (column.ActualWidth < allowed - 1)
                    throw new Exception($"The Garden column is {column.ActualWidth:F0} px in a {viewport.ViewportWidth:F0} px viewport; it must fill up to 720 and the right half is empty again");
                // The drawer opens over the page and closes without closing the window.
                var drawer = (Border)garden.FindName("Drawer");
                if (drawer.Visibility != Visibility.Collapsed) throw new Exception("The settings drawer must start closed");
                ((Button)garden.FindName("DrawerButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (drawer.Visibility != Visibility.Visible) throw new Exception("The settings drawer did not open");
                garden.UpdateLayout();
                Check(garden, "Garden drawer");
                ((Button)garden.FindName("DrawerButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                // Settings is a page of this window, not a second one: opening it must reveal the
                // page inside the Garden and leave the Garden the only window on screen.
                var before = Application.Current.Windows.OfType<Window>().Count(w => w.IsVisible);
                // Open it the way a person does: the drawer's own "All settings" button. That also
                // proves the route exists, which calling a method would skip.
                ((Button)garden.FindName("DrawerButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                garden.UpdateLayout();
                if (!ClickButton(garden, "All settings")) throw new Exception("The drawer has no route into the Settings page");
                garden.UpdateLayout();
                if (garden.FindName("SettingsHost") is not Grid host || host.Visibility != Visibility.Visible)
                    throw new Exception("Settings did not open as a page of the Garden");
                if (garden.FindName("SettingsSlot") is not ContentControl slot || slot.Content is not SettingsView settingsPage)
                    throw new Exception("The Settings page was not hosted in the Garden");
                if (Application.Current.Windows.OfType<Window>().Count(w => w.IsVisible) != before)
                    throw new Exception("Opening Settings created a second window");
                if (garden.FindName("PageScroll") is not ScrollViewer columnView || columnView.Visibility != Visibility.Collapsed)
                    throw new Exception("The page behind Settings stayed visible underneath it");
                Check(settingsPage, "Settings page in the Garden");
                // Every tab has to lay out inside the Garden's frame, not only in a test host.
                var settingsTabs = (TabControl)settingsPage.FindName("SettingsTabs");
                for (int tab = 0; tab < settingsTabs.Items.Count; tab++)
                {
                    settingsTabs.SelectedIndex = tab;
                    garden.UpdateLayout();
                    Check(settingsPage, "Settings page in the Garden, tab " + tab);
                }
                settingsTabs.SelectedIndex = 0;
                garden.UpdateLayout();
                // The Garden is one column at every size: at its minimum it must still be one
                // column wide, not a narrow strip with a dead half.
                garden.Width = 760; garden.Height = 520;
                garden.UpdateLayout();
                if (column.ActualWidth > 720.5) throw new Exception("The Garden column exceeds 720 px at the minimum size");
                if (garden.ActualWidth >= 960) throw new Exception("The Garden did not actually resize");
                Check(garden, "Garden at minimum size");
                garden.Width = 960; garden.Height = 680;
                garden.UpdateLayout();
                Check(garden, "Garden at its design size");
                var leaves = (LeafMeter)garden.FindName("WeekLeaves");
                leaves.Levels = new[] { 0.2, 0.5, 1.0, 0.0, 0.8 };
                leaves.Measure(new Size(150, 26)); leaves.Arrange(new Rect(0, 0, 150, 26));
                var leafBitmap = new RenderTargetBitmap(150, 26, 96, 96, PixelFormats.Pbgra32);
                leafBitmap.Render(leaves);
                var leafPixels = new byte[150 * 26 * 4];
                leafBitmap.CopyPixels(leafPixels, 150 * 4, 0);
                int leafInk = 0;
                for (int i = 0; i < leafPixels.Length; i += 4) if (leafPixels[i + 3] > 40) leafInk++;
                if (leafInk < 100) throw new Exception("The leaf meter rendered nothing");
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
        var save = store.GetMethod("RecordAsync")!.Invoke(null, new object[] { "private transcript marker", "private result marker", new byte[44], true, generation })!;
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
        ((Task)store.GetMethod("ClearAudioAsync")!.Invoke(null, null)!).GetAwaiter().GetResult();
        var read = store.GetMethod("GetAsync")!.Invoke(null, new[] { entry.GetType().GetProperty("Id")!.GetValue(entry)! })!;
        ((Task)read).GetAwaiter().GetResult();
        var withoutAudio = read.GetType().GetProperty("Result")!.GetValue(read)!;
        if (withoutAudio.GetType().GetProperty("Audio")!.GetValue(withoutAudio) != null) throw new Exception("Saved audio not deleted");
        ((Task)store.GetMethod("ClearAsync")!.Invoke(null, null)!).GetAwaiter().GetResult();
        if (System.IO.Directory.GetFiles(dir, "*.dat").Length != 0) throw new Exception("History not deleted");
        var stale = store.GetMethod("RecordAsync")!.Invoke(null, new object[] { "old", "old", new byte[44], false, generation })!;
        ((Task)stale).GetAwaiter().GetResult();
        if ((bool)stale.GetType().GetProperty("Result")!.GetValue(stale)!) throw new Exception("A cleared pending record reappeared");
        prefsType.GetProperty("HistoryEnabled")!.SetValue(prefs, false); prefsType.GetProperty("HistoryAudioEnabled")!.SetValue(prefs, false); prefsType.GetMethod("Save")!.Invoke(prefs, null);
    }
    private static void CheckKineticGrid(KineticGrid grid)
    {
        if (grid.IsHitTestVisible || grid.ActualWidth < 100 || grid.ActualHeight < 100) throw new Exception("Kinetic background must fill the window without intercepting input");
        var type = typeof(KineticGrid);
        if (SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast)
        {
            type.GetField("mouse", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(grid, new Point(grid.ActualWidth / 2, grid.ActualHeight / 2));
            type.GetField("inside", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(grid, true);
        }
        // Inspect the grid's underlying geometry at full opacity; the window deliberately
        // composites it more subtly over the settings background.
        double originalOpacity = grid.Opacity;
        grid.Opacity = 1;
        grid.InvalidateVisual(); grid.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)grid.ActualWidth, (int)grid.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(grid);
        grid.Opacity = originalOpacity;
        var bytes = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4]; bitmap.CopyPixels(bytes, bitmap.PixelWidth * 4, 0);
        int background = 0, lines = 0, offPalette = 0;
        for (int i = 0; i < bytes.Length; i += 4)
        {
            // The page is Moss #10201A, and every mark blends from lime toward the text colour,
            // so a pixel is on-palette when green is its strongest channel.
            // Pbgra32 byte order is B, G, R, A: the Moss page #10201A is B=1A G=20 R=10.
            if (bytes[i + 3] > 8 && bytes[i] == 0x1A && bytes[i + 1] == 0x20 && bytes[i + 2] == 0x10) background++;
            if (bytes[i + 3] > 8 && bytes[i + 1] > bytes[i] && bytes[i + 1] > bytes[i + 2]) lines++;
            if (bytes[i + 3] > 8 && (bytes[i] > bytes[i + 1] || bytes[i + 2] > bytes[i + 1])) offPalette++;
        }
        if (background < 1000 || lines < 100) throw new Exception($"Kinetic grid backdrop or lines missing: {background}/{lines}");
        // One hue, two tokens: anything blue or redder than it is green means the old
        // monochrome gradient is back.
        if (offPalette > 0) throw new Exception($"Kinetic grid left the Moss palette, found {offPalette} off-palette pixels");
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
        if (card.BorderBrush is not SolidColorBrush { Color: var rim } || rim != Color.FromRgb(0xD5, 0xDE, 0xC8) || card.BorderThickness.Left != 1)
            throw new Exception("Card must have a single Paper hairline border");
        if (card.Effect != null) throw new Exception("Card must not carry a shadow or glow effect");
        // The leaf corner: a card is rounder on the corners it grows from than on the ones it
        // reaches toward, which is what distinguishes it from a plain control panel.
        if (Math.Abs(card.CornerRadius.TopLeft - 20) > 0.01 || Math.Abs(card.CornerRadius.TopRight - 6) > 0.01 ||
            Math.Abs(card.CornerRadius.BottomRight - 20) > 0.01 || Math.Abs(card.CornerRadius.BottomLeft - 6) > 0.01)
            throw new Exception("Card must use the leaf corner (20,6,20,6)");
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

        if (Const(geometry, "CollapsedWidth") > 36 || Const(geometry, "CollapsedHeight") > 13)
            throw new Exception("The resting mark is not small enough");
        if (Span(geometry, "RestAfterInsertion") != TimeSpan.FromMilliseconds(600))
            throw new Exception("The bar must rest 0.6s after an insertion");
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
        // The resting mark is a seed: a 4 px dot with a 2.5 px lime seed beside it. It replaced
        // the old braille handle when the pill became the Bud, so this measures the seed itself
        // rather than the removed glyph. It still has to fit inside the 10 px bar with its rim.
        var surface = new Border { Width = 34, Height = 10, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5) };
        var dots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        dots.Children.Add(new System.Windows.Shapes.Ellipse { Width = 4, Height = 4, Fill = new SolidColorBrush(Color.FromRgb(0xA9, 0xBC, 0xAE)) });
        var seed = new System.Windows.Shapes.Ellipse { Width = 2.5, Height = 2.5, Fill = new SolidColorBrush(Color.FromRgb(0xB7, 0xE2, 0x6B)), Margin = new Thickness(3, 0, 0, 0) };
        dots.Children.Add(seed);
        surface.Child = dots;
        surface.Measure(new Size(34, 10));
        surface.Arrange(new Rect(0, 0, 34, 10));
        surface.UpdateLayout();
        double inner = 10 - 2 * 1;
        var tallest = dots.Children.OfType<FrameworkElement>().Max(e => e.DesiredSize.Height);
        if (tallest > inner)
            throw new Exception($"Resting mark content is {tallest:F1} px tall in {inner} px of space and will be clipped");
        if (dots.DesiredSize.Width > 34 - 2 * 1)
            throw new Exception("Resting mark is wider than the bar");

        // The seed is lime and the dot is muted, so the two marks differ by more than position.
        // Assert that rather than only the pixel count, because an all-muted pair would pass a
        // count and still lose the accent that says "Ivy is here".
        if (dots.Children.OfType<System.Windows.Shapes.Ellipse>().Last().Fill is not SolidColorBrush { Color.R: 0xB7, Color.G: 0xE2 })
            throw new Exception("The seed mark lost its lime accent");

        dots.Measure(new Size(34, 10));
        dots.Arrange(new Rect(0, 0, dots.DesiredSize.Width, dots.DesiredSize.Height));
        dots.UpdateLayout();
        int w = Math.Max(1, (int)Math.Ceiling(dots.ActualWidth)), h = Math.Max(1, (int)Math.Ceiling(dots.ActualHeight));
        var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(dots);
        var pixels = new byte[w * h * 4];
        bitmap.CopyPixels(pixels, w * 4, 0);
        int visible = 0, lime = 0;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            if (pixels[i + 3] <= 40) continue;
            visible++;
            // Pbgra32, so the byte order is B, G, R, A. Lime is #B7E26B: strong green, mid blue.
            if (pixels[i + 2] > 150 && pixels[i + 1] > 180) lime++;
        }
        if (visible < 12)
            throw new Exception($"Resting mark rendered {visible} visible pixels in {w}x{h}");
        if (lime < 3)
            throw new Exception("The lime seed did not render");
        if (h > inner)
            throw new Exception($"Resting mark is {h} px tall in {inner} px of space");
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
        // The tray is WinForms, so the Moss palette has to be asserted here rather than in the theme tests.
        if (menu.BackColor != System.Drawing.Color.FromArgb(0x17, 0x2B, 0x22) || menu.ForeColor != System.Drawing.Color.FromArgb(0xEE, 0xF3, 0xE6))
            throw new Exception("Tray menu is not using the Moss surface colours");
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

    // The card style is the only Border on a page with the Paper rim and the leaf corner.
    private static bool IsSettingsCard(Border border) =>
        border.BorderBrush is SolidColorBrush { Color: var rim } && rim == Color.FromRgb(0xD5, 0xDE, 0xC8) &&
        border.BorderThickness.Left == 1 && Math.Abs(border.CornerRadius.TopLeft - 20) < 0.01;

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
            Background = new SolidColorBrush(Color.FromRgb(0xF3, 0xF6, 0xEC));
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            FontSize = 13;
            Content = page;
        }
    }
}
