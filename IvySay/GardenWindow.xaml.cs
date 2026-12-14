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
// The shape of the page is a design decision, not an implementation detail. Left: a vine of five
// nodes in the order a person needs them (Canopy, Today, Words, Voice, Seasons). Right: the page.
// Over it: a 360 px drawer for the few settings worth changing without leaving, because sending
// somebody to a five-tab options window to change a shortcut is how settings become avoided.
//
// Two rules it inherits from the rest of the app: nothing here takes focus from another app
// (opening the Garden is an explicit act, and it never steals a dictation target), and nothing
// here claims a feature the app does not have. Where a mock showed something unbuilt — Paper
// theme, a Pro plan — it is shown as what it is: disabled, or described as free.
public partial class GardenWindow : Window
{
    private static readonly string[] PageNames = { "Canopy", "Today", "Words", "Voice", "Seasons" };
    private readonly List<Action> pendingAfterDrawer = new();
    private bool drawerOpen;

    public GardenWindow()
    {
        InitializeComponent();
        Vine.SetNodes(PageNames);
        Vine.Selected += (_, index) => ShowPage(index);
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

    // Which page the Garden opens on, for the tray's "Today" and a failure's "Seasons" jump.
    public int StartPage { get => Vine.SelectedIndex; set => ShowPage(value); }

    public void RefreshGarden()
    {
        var preferences = SafeLoadPreferences();
        var now = DateTime.Now;
        GreetingText.Text = Greeting(now);
        ShowBudState();
        FillCanopy(preferences);
        FillToday(now);
        FillWords(preferences);
        FillVoice(preferences);
        FillSeasons(now);
        FillDrawer(preferences);
    }

    // ---------- pages ----------

    private void ShowPage(int index)
    {
        index = Math.Clamp(index, 0, PageNames.Length - 1);
        var pages = new[] { PageCanopy, PageToday, PageWords, PageVoice, PagePlan };
        for (int i = 0; i < pages.Length; i++) pages[i].Visibility = i == index ? Visibility.Visible : Visibility.Collapsed;
        if (Vine.SelectedIndex != index) Vine.Select(index, false);
        PageScroll.ScrollToTop();
    }

    private void FillCanopy(Preferences preferences)
    {
        bool listening = CurrentState == PillState.Listening;
        bool working = CurrentState == PillState.Working;
        bool failed = LastProblem != null;
        StatusLine.Text = failed ? "Something went wrong." : listening ? "Listening." : working ? "Writing your words." : "Ready. Press your key anywhere.";
        StatusDetail.Text = failed ? LastProblem
            : listening ? "Speak normally. The vine grows with your voice."
            : working ? "Tidying what you said without changing what you meant."
            : "The Bud at the top of your screen is your dictation button, and it never covers what you type.";
        RecoverButton.Visibility = RecoverableText != null ? Visibility.Visible : Visibility.Collapsed;
        StartHereButton.Content = listening ? "Stop dictating" : "Start dictating";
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
        VineBudLabel.Text = CurrentState switch
        {
            PillState.Listening => "Listening",
            PillState.Working => "Working",
            PillState.Done => "Done",
            PillState.Problem => "Needs you",
            _ => "Ready.",
        };
        VineBudDetail.Text = CurrentState == PillState.Idle ? "Press your key anywhere." : StatusDetail?.Text ?? "";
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
        // Moss is the theme in force, and System resolves to it. The selected segment says which
        // one is *active*; Paper stays disabled because it is not built.
        ThemeMoss.Style = SelectedSegment(true);
        ThemeSystem.Style = SelectedSegment(false);
    }

    private Style SelectedSegment(bool selected)
    {
        var style = new Style(typeof(Button), TryStyle("SegmentButton"));
        if (selected) style.Setters.Add(new Setter(BackgroundProperty, FindResource("accent")));
        style.Setters.Add(new Setter(ForegroundProperty, FindResource(selected ? "foreground" : "mutedForeground")));
        style.Seal();
        return style;
    }

    // ---------- actions ----------

    // The one label the rest of the app already uses, so the Garden cannot say "Ctrl + Space"
    // where Settings says something else for the same binding.
    private static string ShortcutLabel(Preferences preferences) => SettingsWindow.ShortcutLabel(ShortcutBinding.From(preferences));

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

    private void OpenSettingsAt(string page)
    {
        // The drawer stays open while Settings opens over it: closing the drawer first made the
        // Garden jump back to the page underneath, which read as "your click was ignored".
        var settings = new SettingsWindow { Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        settings.Show();
        settings.MoveToPage(page);
        settings.Activate();
    }

    private void ThemeClicked(object sender, RoutedEventArgs e)
    {
        // Moss is the only built theme, and System resolves to Moss. Saying so is better than a
        // switch that appears to work and changes nothing.
        IvyDialog.Show("Ivy Say is Moss for now. The Paper palette is designed and not yet built, so it is disabled rather than offered.", "Look", MessageBoxButton.OK, MessageBoxImage.None);
    }

    private void ToggleDrawer(object sender, RoutedEventArgs e)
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
            if (drawerOpen) CloseDrawer(); else Close();
            e.Handled = true;
            return;
        }
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            int index = e.Key switch { Key.D1 or Key.NumPad1 => 0, Key.D2 or Key.NumPad2 => 1, Key.D3 or Key.NumPad3 => 2, Key.D4 or Key.NumPad4 => 3, Key.D5 or Key.NumPad5 => 4, _ => -1 };
            if (index >= 0) { ShowPage(index); e.Handled = true; }
        }
    }

    // ---------- host contract ----------

    // The Garden is a view. The window that owns the microphone, the hotkey and the insertion
    // tells it what is true, and asks it for actions; nothing here starts a recording by itself.
    internal PillState CurrentState { get; set; } = PillState.Idle;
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
