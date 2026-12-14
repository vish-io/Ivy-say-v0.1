using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace IvySay;

// The Garden: the app's home when the Bud is not enough.
//
// The shape of the page is a design decision, not an implementation detail. It is one scrolling
// column capped at 720 px and centred, and every section in it is a 120 px vine gutter (a node and
// its label) beside that section's cards. That is the layout the v3 mock draws, and it is what
// keeps the window from being a narrow strip with a dead half.
//
// Over the column: a 360 px drawer for the few settings worth changing without leaving, and the
// Settings page itself, which replaces the column rather than opening a second window. Both are
// this window's, so the palette, the vine and the Bud state cannot drift between screens.
//
// Two rules it inherits from the rest of the app: nothing here takes focus from another app
// (opening the Garden is an explicit act, and it never steals a dictation target), and nothing
// here claims a feature the app does not have. Where a mock showed something unbuilt — a plan
// with a quota — it is described as what it is rather than faked.
public partial class GardenWindow : Window
{
    private static readonly string[] PageNames = { "Canopy", "Today", "Words", "Voice", "Seasons" };
    private bool drawerOpen;

    public GardenWindow()
    {
        InitializeComponent();
        // The vine nodes are the navigation. Each one owns its row, so the whole row is a target
        // and the label is never trimmed to fit a fixed sidebar.
        foreach (var node in VineNodes) node.Activated += (s, _) => ShowPage(node.PageIndex);
        ShowPage(0);

        Loaded += (_, _) =>
        {
            RefreshGarden();
            // Reaching the Garden is a deliberate act, so this is one of the two places allowed to
            // take focus. The pages themselves never do.
            Activate();
            PracticeBox.Focus();
        };
        PreviewKeyDown += OnPreviewKey;
    }

    private VineNode[] VineNodes => new[] { NodeCanopy, NodeToday, NodeWords, NodeVoice, NodeSeasons };

    // Which page the Garden opens on, for the tray's "Today" and a failure's "Seasons" jump.
    public int StartPage { get => currentPage; set => ShowPage(value); }

    private int currentPage;

    public void RefreshGarden()
    {
        var preferences = SafeLoadPreferences();
        var now = DateTime.Now;
        GreetingLine.Text = Greeting(now);
        ShowBudState();
        FillCanopy(preferences);
        FillToday(now);
        FillWords(preferences);
        FillVoice(preferences);
        FillSeasons(now);
        FillDrawer(preferences);
    }

    // ---------- pages ----------

    // One page at a time, and the vine says which: the node is a filled leaf and a bold green
    // word, so "where am I" is answered by shape and weight before colour.
    private void ShowPage(int index)
    {
        index = Math.Clamp(index, 0, PageNames.Length - 1);
        currentPage = index;
        var pages = new[] { PageCanopy, PageToday, PageWords, PageVoice, PageSeasons };
        for (int i = 0; i < pages.Length; i++) pages[i].Visibility = i == index ? Visibility.Visible : Visibility.Collapsed;
        foreach (var node in VineNodes) node.IsSelected = node.PageIndex == index;
        PageScroll.ScrollToTop();
    }

    private void FillCanopy(Preferences preferences)
    {
        bool listening = CurrentState == PillState.Listening;
        bool working = CurrentState == PillState.Working;
        bool failed = LastProblem != null;
        StatusLine.Text = failed ? "Something went wrong." : listening ? "Listening." : working ? "Writing your words." : "Ready. Press " + ShortcutKey(preferences) + " anywhere.";
        StatusDetail.Text = failed ? LastProblem
            : listening ? "Speak normally. The vine grows with your voice."
            : working ? "Tidying what you said without changing what you meant."
            : "The Bud at the top of your screen is your dictation button, and it never covers what you type.";
        RecoverButton.Visibility = RecoverableText != null ? Visibility.Visible : Visibility.Collapsed;
        StartHereButton.Content = listening ? "Stop" : "Try it";
        DrawerShortcut.Text = ShortcutLabel(preferences);
    }

    private void ShowBudState()
    {
        TitleBud.State = CurrentState switch
        {
            PillState.Listening => IvyBudView.BudState.Grow,
            PillState.Working => IvyBudView.BudState.Stem,
            PillState.Done => IvyBudView.BudState.Leaf,
            PillState.Problem => IvyBudView.BudState.Knot,
            _ => IvyBudView.BudState.Rest,
        };
        TitleBud.Growth = CurrentState == PillState.Idle ? 0 : 1;
        // Every Bud state is paired with a word. Colour is never the only signal, and the
        // practice box's line is where that word lives when the Bud itself is off screen.
        PracticeBud.Text = CurrentState switch
        {
            PillState.Listening => "Listening. Speak normally.",
            PillState.Working => "Working. Tidying what you said.",
            PillState.Done => "Done. Your text landed.",
            PillState.Problem => "Needs you. " + (LastProblem ?? "Check Settings."),
            _ => "The Bud is at the top of your screen. It never covers what you type.",
        };
    }

    private void FillToday(DateTime now)
    {
        var today = UsageStatistics.Default.Today(now);
        WeekLeaves.Levels = UsageStatistics.Default.WordsThisWeek(now).Select(words => Math.Clamp(words / 400d, 0, 1)).ToArray();
        WeekLeaves.Value = 0;
        if (today is { } t)
        {
            TodayHeadline.Text = $"{WordCount.Number(t.Words)} {(t.Words == 1 ? "word" : "words")} today.";
            TodayDetail.Text = $"{WordCount.Spoken(t.Spoken)} · about {Math.Max(1, t.Words / 40)} minutes of typing you did not do.";
            WeekSummary.Text = $"{t.Words} words · {WordCount.Spoken(t.Spoken)}";
        }
        else
        {
            TodayHeadline.Text = "Nothing yet today.";
            TodayDetail.Text = "Your first dictation will show up here; nothing about its words is kept.";
            WeekSummary.Text = "No words yet this week.";
        }
        double? average = UsageStatistics.Default.SevenDayAverage(now);
        WeekAverage.Text = average.HasValue ? $"{average.Value:F0} WPM" : "— WPM";
    }

    private void FillWords(Preferences preferences)
    {
        CorrectionList.Children.Clear();
        string[] lines;
        try
        {
            var data = PersonalizationStore.Load();
            lines = (data.Corrections ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }
        catch (Exception) { lines = Array.Empty<string>(); }
        // The sample is always the same sentence, and the tidied line is what tidy-up does to it.
        // A made-up "before" from whatever the user once typed would be a claim about their words.
        VoiceSample.Text = "“um so can we move the call to Friday, I mean Monday”";
        VoiceTidied.Text = "So can we move the call to Monday?";
        WordsHeadline.Text = lines.Length == 0 ? "No corrections yet." : $"{lines.Length} {(lines.Length == 1 ? "word" : "words")} you fixed.";

        int shown = 0;
        foreach (string line in lines)
        {
            if (shown++ == 4) break;
            string[] parts = line.Split("=>", StringSplitOptions.None);
            if (parts.Length != 2) continue;
            // Each correction is a small card, not a table row: the same shape as everything else,
            // so adding one later does not look like a different feature.
            var row = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var pair = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
            pair.Inlines.Add(new System.Windows.Documents.Run(parts[0].Trim()) { Foreground = (Brush)FindResource("mutedForeground") });
            pair.Inlines.Add(new System.Windows.Documents.Run("  →  ") { Foreground = (Brush)FindResource("input") });
            pair.Inlines.Add(new System.Windows.Documents.Run(parts[1].Trim()) { Foreground = (Brush)FindResource("foreground") });
            var edit = new Button { Content = "Edit", Style = TryStyle("QuietButton"), ToolTip = "Edit " + parts[0].Trim() };
            edit.Click += (_, _) => OpenSettingsAt("words");
            Grid.SetColumn(edit, 1);
            row.Children.Add(pair); row.Children.Add(edit);
            CorrectionList.Children.Add(new Border
            {
                Background = Palette.Brush(Palette.Background),
                BorderBrush = Palette.Brush(Palette.Border),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 6, 6, 6),
                Child = row,
            });
        }
    }

    private void FillVoice(Preferences preferences)
    {
        try
        {
            var selection = MicrophoneSelection.Resolve(AudioRecorder.EnumerateDevices(), preferences.Microphone);
            VoiceDevice.Text = "Microphone: " + (selection.DeviceName ?? "Windows default")
                + (selection.FellBack ? " — the chosen input is not connected, so the default is being used" : "");
        }
        catch (Exception) { VoiceDevice.Text = "Microphone: following whatever Windows is using."; }
        LanguageLine.Text = "Language: " + LanguageLabel(preferences.Language);
        ShortcutLine.Text = "Shortcut: " + ShortcutLabel(preferences) + " · " + (preferences.ShortcutMode == "Hold" ? "hold to speak" : "press to start, press again to finish");
        // The host's verdict, in the same words as the Bud. A page that shows a key as fine while
        // the app says it is taken is the bug a screenshot caught, so the line is here too.
        ShortcutLine.Text += ShortcutProblem is { Length: > 0 } problem ? "\n" + problem : "";
    }

    private void FillSeasons(DateTime now)
    {
        var (words, streak) = SproutHistory.Default.Read(now);
        Lifetime.Text = words == 0 ? "No words yet" : $"{WordCount.Number(words)} lifetime {(words == 1 ? "word" : "words")}";
        LifeLeaves.Levels = Enumerable.Range(0, 12).Select(i => words > i * 500 ? 1d : words > i * 500 + 250 ? 0.5 : 0).ToArray();
        LifeLeaves.Count = 12;
        LifetimeDetail.Text = streak > 0
            ? $"{streak}-day streak. Leaves fill in as you keep going."
            : "Leaves fill in as you keep going. Every word here was typed by Ivy Say.";
    }

    private void FillDrawer(Preferences preferences)
    {
        DrawerShortcut.Text = ShortcutLabel(preferences);
        DrawerLanguage.Text = LanguageLabel(preferences.Language);
        DrawerTrigger.Text = preferences.ShortcutMode == "Hold" ? "Hold to speak" : "Press once to start, again to finish";
        DrawerReview.Text = "Guarded: a sentence that flips a negation waits for you before it is typed. Unrestricted types straight away.";
        // Paper is what every window is drawn on, so it is the selected segment. Moss is still
        // built and still in use, but only for the Bud that floats over other applications;
        // saying that is better than a switch that appears to repaint the app and does not.
        ThemePaper.Style = SelectedSegment(true);
        ThemeMoss.Style = SelectedSegment(false);
    }

    private Style SelectedSegment(bool selected)
    {
        var style = new Style(typeof(Button), TryStyle("SegmentButton"));
        if (selected) style.Setters.Add(new Setter(BackgroundProperty, FindResource("accent")));
        style.Setters.Add(new Setter(ForegroundProperty, FindResource(selected ? "foreground" : "mutedForeground")));
        style.Seal();
        return style;
    }

    // ---------- the Settings page ----------

    // Settings is a page here, not a window: the Garden keeps one frame, one palette and one
    // title bar, and the page swaps into the body. The Garden owns nothing about Settings
    // itself — the host wires its callbacks, exactly as it did when this was a window — but it
    // does own the two things a page needs from its shell: where Escape goes and how you get back.
    private SettingsView? settingsPage;
    private int pageBeforeSettings;
    internal SettingsView? SettingsPage => settingsPage;
    internal bool IsShowingSettings => SettingsVisible;
    internal event EventHandler<SettingsView>? SettingsOpened;
    // Raised when the page is put away, so the host can drop its reference in the same breath.
    internal event EventHandler? SettingsClosed;

    internal void OpenSettings(string page = "start")
    {
        if (settingsPage == null)
        {
            settingsPage = new SettingsView();
            settingsPage.CloseRequested += (_, _) => LeaveSettings(this, new RoutedEventArgs());
            // The page owns what its save state means; the shell draws it in the header Bud so
            // "saved / not saved / something is wrong" reads the same as everywhere else.
            settingsPage.SaveStateChanged += (_, state) => { SettingsBud.State = state; SettingsBud.Growth = 1; };
            SettingsSlot.Content = settingsPage;
            SettingsHost.Visibility = Visibility.Visible;
            PageScroll.Visibility = Visibility.Collapsed;
            pageBeforeSettings = currentPage;
            settingsPage.MoveToPage(page);
            SettingsOpened?.Invoke(this, settingsPage);
            settingsPage.Loaded += (_, _) => settingsPage?.FocusFirstControl();
            return;
        }
        SettingsHost.Visibility = Visibility.Visible;
        PageScroll.Visibility = Visibility.Collapsed;
        settingsPage.MoveToPage(page);
    }

    private bool SettingsVisible => SettingsHost.Visibility == Visibility.Visible;

    private void LeaveSettings(object sender, RoutedEventArgs e)
    {
        if (settingsPage == null) return;
        if (!settingsPage.ConfirmDiscard()) return;
        settingsPage.Detach();
        SettingsSlot.Content = null;
        settingsPage = null;
        SettingsClosed?.Invoke(this, EventArgs.Empty);
        SettingsHost.Visibility = Visibility.Collapsed;
        PageScroll.Visibility = Visibility.Visible;
        ShowPage(pageBeforeSettings);
    }

    // ---------- actions ----------

    // The one label the rest of the app already uses, so the Garden cannot say "Ctrl + Space"
    // where Settings says something else for the same binding.
    private static string ShortcutLabel(Preferences preferences) => SettingsView.ShortcutLabel(ShortcutBinding.From(preferences));

    // The key on its own, for the sentence "Ready. Press ` anywhere." The full combination is
    // still what Settings shows; a sentence reads badly with "Ctrl + Shift + Oem3" in the middle.
    private static string ShortcutKey(Preferences preferences)
    {
        var binding = ShortcutBinding.From(preferences);
        return binding.Valid ? SettingsView.ShortcutLabel(binding) : "your key";
    }

    private static string LanguageLabel(string language) => language switch
    {
        "en" => "English",
        "hi" => "Hindi",
        "pa" => "Punjabi",
        _ => "Detect automatically",
    };

    private void StartDictation(object sender, RoutedEventArgs e) => Raise(DictationRequested, CurrentState == PillState.Listening ? "stop" : "start");
    private void RecoverLast(object sender, RoutedEventArgs e) => Raise(RecoveryRequested, null);
    private void OpenHistory(object sender, RoutedEventArgs e) => Raise(HistoryRequested, null);
    private void OpenSettings(object sender, RoutedEventArgs e) => OpenSettingsAt("start");
    private void OpenStartSettings(object sender, RoutedEventArgs e) => OpenSettingsAt("start");
    private void OpenWordsSettings(object sender, RoutedEventArgs e) => OpenSettingsAt("words");
    private void OpenPhrasesSettings(object sender, RoutedEventArgs e) => OpenSettingsAt("words");
    private void OpenSoundSettings(object sender, RoutedEventArgs e) => OpenSettingsAt("start");
    private void OpenAdvancedSettings(object sender, RoutedEventArgs e) => OpenSettingsAt("advanced");

    // The page replaces the body, so the drawer closes as it opens: leaving a panel floating over
    // a page that is no longer there was the complaint about the old window.
    private void OpenSettingsAt(string page)
    {
        CloseDrawer();
        OpenSettings(page);
    }

    private void ThemeClicked(object sender, RoutedEventArgs e)
    {
        // Both palettes are real, so neither segment pretends to be a switch. The choice is
        // stated rather than offered: repainting the app from a drawer would be a second theming
        // system, and the design has exactly one.
        IvyDialog.Show("Windows are always Paper. Moss is the Bud and the tray, which float over other apps so they stay findable on any page.", "Look", MessageBoxButton.OK, MessageBoxImage.None);
    }

    private void ToggleDrawer(object? sender, RoutedEventArgs e)
    {
        if (drawerOpen) CloseDrawer(); else OpenDrawer();
    }

    private void OpenDrawer()
    {
        if (drawerOpen) return;
        drawerOpen = true;
        Drawer.Visibility = Visibility.Visible;
        if (!SystemParameters.ClientAreaAnimation || SystemParameters.HighContrast) { DrawerSlide.X = 0; return; }
        var slide = new DoubleAnimation(360, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        DrawerSlide.BeginAnimation(TranslateTransform.XProperty, slide);
    }

    private void CloseDrawer()
    {
        if (!drawerOpen) return;
        drawerOpen = false;
        if (!SystemParameters.ClientAreaAnimation || SystemParameters.HighContrast) { Drawer.Visibility = Visibility.Collapsed; DrawerSlide.X = 360; return; }
        var slide = new DoubleAnimation(DrawerSlide.X, 360, TimeSpan.FromMilliseconds(160)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
        slide.Completed += (_, _) => { Drawer.Visibility = Visibility.Collapsed; DrawerSlide.X = 360; };
        DrawerSlide.BeginAnimation(TranslateTransform.XProperty, slide);
    }

    private void CloseDrawerClicked(object sender, RoutedEventArgs e) => CloseDrawer();

    private void CloseGarden(object sender, RoutedEventArgs e) => Close();

    private void DragWindow(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed) return;
        try { DragMove(); } catch (InvalidOperationException) { }
    }

    private void OnPreviewKey(object sender, KeyEventArgs e)
    {
        // Escape closes the thing on top: the drawer first, the window second. Anything else would
        // make Escape look broken exactly when somebody wants out of a panel.
        if (e.Key == Key.Escape)
        {
            // The thing on top closes first: the drawer, then the Settings page, then the window.
            // A shortcut capture owns Escape while it is listening, or a key would be swallowed
            // mid-choice.
            if (drawerOpen) CloseDrawer();
            else if (SettingsVisible && settingsPage?.IsCapturingShortcut != true) LeaveSettings(this, new RoutedEventArgs());
            else if (!SettingsVisible) Close();
            e.Handled = true;
            return;
        }
        // Ctrl+, is the conventional way into Settings and it works from the page too.
        if (e.Key == Key.OemComma && Keyboard.Modifiers == ModifierKeys.Control) { ToggleDrawer(null, new RoutedEventArgs()); e.Handled = true; return; }
        if (Keyboard.Modifiers == ModifierKeys.Control && !SettingsVisible)
        {
            int index = e.Key switch { Key.D1 or Key.NumPad1 => 0, Key.D2 or Key.NumPad2 => 1, Key.D3 or Key.NumPad3 => 2, Key.D4 or Key.NumPad4 => 3, Key.D5 or Key.NumPad5 => 4, _ => -1 };
            if (index >= 0) { ShowPage(index); e.Handled = true; }
        }
    }

    // ---------- host contract ----------

    // The Garden is a view. The window that owns the microphone, the hotkey and the insertion
    // tells it what is true, and asks it for actions; nothing here starts a recording by itself.
    internal PillState CurrentState { get; set; } = PillState.Idle;
    // Set by the host when Windows refuses the registered key, so this page and the Bud agree.
    // FillVoice reads it every refresh, so there is no separate "report" path to forget.
    internal string? ShortcutProblem { get; set; }
    internal string? LastProblem { get; set; }
    internal string? RecoverableText { get; set; }
    internal event EventHandler<string>? DictationRequested;
    internal event EventHandler? RecoveryRequested;
    internal event EventHandler? HistoryRequested;

    private void Raise(EventHandler<string>? handler, string? value) => handler?.Invoke(this, value ?? "");
    private void Raise(EventHandler? handler, string? value)
    {
        _ = value;
        handler?.Invoke(this, EventArgs.Empty);
    }

    private static Preferences SafeLoadPreferences()
    {
        try { return Preferences.Load(); }
        catch (Exception) { return new Preferences(); }
    }

    private Style? TryStyle(string key) => TryFindResource(key) as Style;

    private static string Greeting(DateTime now) => now.Hour switch
    {
        < 5 => "Still up?",
        < 12 => "Good morning.",
        < 17 => "Good afternoon.",
        _ => "Good evening.",
    };
}
