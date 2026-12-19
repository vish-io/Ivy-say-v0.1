using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Rectangle = System.Windows.Shapes.Rectangle;

namespace IvySay;

// The app's home: one window, a 200 px sidebar, and six pages.
//
// Home, Your words, Style, Garden, History, Settings — the same six the design draws, in the same
// order, so any page is one click from any other. The window owns layout and nothing else: it is a
// view over the state MainWindow keeps (the pill's state, the hotkey verdict, the recoverable
// text), so the two can never say different things about the same fact.
//
// Two rules it inherits from the rest of the app. Nothing here takes focus from another
// application except when the user opened it on purpose. And nothing claims something the product
// does not do: where a design shows a feature Ivy Say has not built (a paid plan with a quota),
// the page says what is actually true instead of drawing a switch that goes nowhere.
public partial class GardenWindow : Window
{
    // Home · Your words · Style · Garden · History · Settings
    private static readonly string[] PageNames = { "Home", "Your words", "Style", "Garden", "History", "Settings" };
    private const int SettingsIndex = 5;
    private int currentPage;
    private string? editingCorrection;
    private bool editingHomeKey;
    private string? homeKeyMessage;
    private bool? lastHomeKeyExists;
    private bool onboarding;
    private int onboardingStep;
    private bool onboardingPracticeComplete;
    internal event EventHandler? OnboardingCompleted;
    internal bool AwaitingShortcutTest => onboarding && onboardingStep == 2 && currentPage == 0 && IsActive;
    internal void BeginOnboarding()
    {
        onboarding = true;
        Diagnostics.Record(DiagnosticKind.WelcomeShown, DiagnosticStage.Setup);
        onboardingStep = KeyStore.Exists ? 2 : 1;
        RefreshStatus();
    }
    internal void ShortcutTested()
    {
        if (!AwaitingShortcutTest) return;
        onboardingStep = 3;
        RefreshStatus();
        FocusPractice();
    }
    private void FinishOnboarding(object sender, RoutedEventArgs e)
    {
        if (!onboardingPracticeComplete) return;
        try { FirstRunSession.Complete(); }
        catch { OnboardingDetail.Text = "Couldn't save setup. Please try again."; return; }
        onboarding = false;
        RefreshStatus();
        OnboardingCompleted?.Invoke(this, EventArgs.Empty);
    }

    public GardenWindow()
    {
        InitializeComponent();
        ShowPage(0);
        Loaded += (_, _) =>
        {
            RefreshGarden();
            // Reaching the window is a deliberate act, so this is one of the two places allowed to
            // take focus. The pages themselves never do.
            Activate();
            if (!KeyStore.Exists) FocusKey();
        };
        foreach (var button in NavButtons) Lively.MakeTactile(button);
        PreviewKeyDown += OnPreviewKey;
        Closed += (_, _) => settingsPage = null;
    }

    private Button[] NavButtons => new[] { NavHome, NavWords, NavStyle, NavGarden, NavHistory, NavSettings };
    private TextBlock[] NavIcons => new[] { NavHomeIcon, NavWordsIcon, NavStyleIcon, NavGardenIcon, NavHistoryIcon, NavSettingsIcon };
    private TextBlock[] NavLabels => new[] { NavHomeLabel, NavWordsLabel, NavStyleLabel, NavGardenLabel, NavHistoryLabel, NavSettingsLabel };

    // Which page the window opens on, for the tray's "Garden" and a failure's jump.
    public int StartPage { get => currentPage; set => ShowPage(value); }
    public string StartPageName => PageNames[Math.Clamp(currentPage, 0, PageNames.Length - 1)];

    // ---------- pages ----------

    private void Navigate(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && int.TryParse(tag, out int index)) ShowPage(index);
    }

    // One page at a time, and the sidebar says which: the selected row is raised, its glyph is
    // amber and its label is semibold, so "where am I" is answered before colour is involved.
    private void ShowPage(int index)
    {
        index = Math.Clamp(index, 0, PageNames.Length - 1);
        bool leavingSettings = currentPage == SettingsIndex && index != SettingsIndex;
        if (leavingSettings && settingsPage is { } open)
        {
            if (!open.ConfirmDiscard()) return;
            open.Detach();
        }
        if (index == SettingsIndex) EnsureSettingsPage();
        else if (leavingSettings) ReleaseSettingsPage();

        bool pageChanged = currentPage != index;
        currentPage = index;
        var pages = new FrameworkElement[] { PageHome, PageWords, PageStyle, PageGarden, PageHistory, PageSettings };
        for (int i = 0; i < pages.Length; i++) pages[i].Visibility = i == index ? Visibility.Visible : Visibility.Collapsed;
        // Words · Corrections · Saved phrases. Corrections is the page's landing tab, as the
        // mock draws it, so arriving here never shows an empty text box.
        if (index == 1) WordsTabs.SelectedIndex = 1;

        var buttons = NavButtons; var icons = NavIcons; var labels = NavLabels;
        for (int i = 0; i < buttons.Length; i++)
        {
            bool selected = i == index;
            buttons[i].Background = selected ? (Brush)FindResource("secondary") : Brushes.Transparent;
            icons[i].Foreground = (Brush)FindResource(selected ? "primary" : "mutedForeground");
            labels[i].Foreground = (Brush)FindResource(selected ? "foreground" : "mutedForeground");
            labels[i].FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
        }
        // Only one scroll region is live at a time: the shared page scroller for the five pages,
        // or the tabs' own scroller inside Settings. Leaving both visible lets the page scroller
        // steal the wheel over Settings once a tab is at its end.
        PageScroll.Visibility = index == SettingsIndex ? Visibility.Collapsed : Visibility.Visible;
        PageScroll.ScrollToTop();
        RefreshGarden();
        if (pageChanged && IsLoaded) { Lively.FadeIn(pages[index], 200); Lively.RiseIn(pages[index]); }
    }

    public void RefreshGarden()
    {
        var preferences = SafeLoadPreferences();
        var now = DateTime.Now;
        GreetingLine.Text = Greeting(now);
        // A person who turned the vine off should not be shown a vine anywhere.
        var vine = preferences.ShowVine ? Visibility.Visible : Visibility.Collapsed;
        HomeSprigCard.Visibility = vine;
        VineCard.Visibility = vine;
        FillHome(preferences, now);
        FillWords(preferences);
        FillStyle(preferences);
        FillVine(preferences, now);
        FillHistory(preferences);
        FillSidebar(now);
    }

    // Status updates must not rebuild editable correction rows or overwrite an unfinished draft.
    internal void RefreshStatus() => FillHome(SafeLoadPreferences(), DateTime.Now);

    // ---------- Home ----------

    private void FillHome(Preferences preferences, DateTime now)
    {
        bool hasKey = KeyStore.Exists;
        OnboardingCard.Visibility = onboarding ? Visibility.Visible : Visibility.Collapsed;
        if (onboarding)
        {
            string shortcut = ShortcutKey(preferences);
            OnboardingTitle.Text = onboardingStep switch { 1 => "Step 1 of 3 · Add your key", 2 => "Step 2 of 3 · Test your shortcut", _ => "Step 3 of 3 · Try dictation" };
            OnboardingDetail.Text = onboardingStep switch {
                1 => "Paste and save your Groq key below.",
                2 when !string.IsNullOrEmpty(ShortcutProblem) => "Shortcut unavailable: " + ShortcutProblem,
                2 => "Press " + shortcut + " now to test it. No recording will start.",
                _ when onboardingPracticeComplete => "Your practice text is ready. Finish setup when you are ready.",
                _ => "Press Try it, speak, then press Stop. Your audio is sent to Groq."
            };
            OnboardingChange.Visibility = onboardingStep == 2 ? Visibility.Visible : Visibility.Collapsed;
            OnboardingFinish.Visibility = onboardingStep == 3 && onboardingPracticeComplete ? Visibility.Visible : Visibility.Collapsed;
        }
        if (lastHomeKeyExists is bool previous && previous != hasKey) homeKeyMessage = null;
        lastHomeKeyExists = hasKey;
        HomeKeyPanel.Visibility = !hasKey || editingHomeKey ? Visibility.Visible : Visibility.Collapsed;
        HomeKeyChange.Visibility = hasKey && !editingHomeKey ? Visibility.Visible : Visibility.Collapsed;
        HomeKeyStatus.Text = homeKeyMessage ?? (hasKey ? "Key saved on this PC. It has not been checked with Groq." : "Paste your Groq key. It is encrypted on this PC; audio is sent to Groq.");
        bool listening = CurrentState == PillState.Listening;
        bool working = CurrentState == PillState.Working;
        StatusLine.Text = LastProblem is { Length: > 0 } problem ? "Needs you. " + problem
            : listening ? "Listening. Speak normally."
            : working ? "Working. Tidying what you said."
            : !hasKey ? "Add your Groq key to get started."
            : !string.IsNullOrEmpty(ShortcutProblem) ? "Shortcut unavailable. Open Settings to choose another."
            : !ShortcutBinding.From(preferences).Valid ? "Ready. Try dictation below; choose a shortcut in Settings."
            : "Ready. Press " + ShortcutKey(preferences) + " anywhere.";
        string microphone = "your microphone";
        try
        {
            var selection = MicrophoneSelection.Resolve(AudioRecorder.EnumerateDevices(), preferences.Microphone);
            microphone = selection.DeviceName is { Length: > 0 } name ? (selection.FellBack ? name + " (default)" : name) : "Windows default";
        }
        catch (Exception) { }
        StatusDetail.Text = "Mic: " + microphone;
        ReadyDot.Fill = (Brush)FindResource(LastProblem is { Length: > 0 } ? "StatusDanger" : "leaf");
        RecoverButton.Visibility = RecoverableText != null ? Visibility.Visible : Visibility.Collapsed;
        TryItLabel.Text = listening ? "Stop" : "Try it";

        // The sample is always the same sentence, and the tidied line is what tidy-up does to it. A
        // made-up "before" taken from whatever the user once said would be a claim about their words.
        VoiceSample.Text = "“um so can we move the call to Friday, I mean Monday”";
        VoiceTidied.Text = "“So can we move the call to Monday?”";
        ToneLabel.Text = FormattingModes.Label(preferences.FormattingMode) + " tone";

        var today = UsageStatistics.Default.Today(now);
        StatWords.Text = today is { } t ? WordCount.Number(t.Words) : "0";
        StatSpoken.Text = today is { } s ? WordCount.Spoken(s.Spoken) : "0 min";
        StatSaved.Text = today is { } e ? "~" + Math.Max(1, e.Words / 40) + " min" : "~0 min";
    }

    private void FillSidebar(DateTime now)
    {
        var (words, _) = SproutHistory.Default.Read(now);
        PlanTitle.Text = "Free";
        PlanWords.Text = words == 0 ? "No words yet" : $"{WordCount.Number(words)} words written";
        int leafCount = Leaves(words);
        SprigLeaves.Text = $"{leafCount} {(leafCount == 1 ? "leaf" : "leaves")}";
        HomeSprig.LeafCount = leafCount;
        SprigNext.Text = words % 100 == 0 && words > 0 ? "New leaf now" : $"{100 - words % 100} words to next";
    }

    // One leaf per hundred words, counted on the lifetime total so it never wilts.
    private static int Leaves(long words) => (int)Math.Max(0, words / 100);

    // ---------- Your words ----------

    private void FillWords(Preferences preferences)
    {
        string corrections = "";
        try
        {
            var data = PersonalizationStore.Load();
            corrections = data.Corrections ?? "";
            Vocabulary.Text = data.Vocabulary;
            LearnedWords.Text = data.LearnedWords;
            Snippets.Text = data.Snippets;
            UsePersonalization.IsChecked = preferences.UsePersonalization;
            LearnCorrections.IsChecked = preferences.LearnCorrections;
            LearnAppStyles.IsChecked = preferences.LearnAppStyles;
            UseSnippets.IsChecked = preferences.UseSnippets;
            SmartSnippetsEnabled.IsChecked = preferences.SmartSnippets;
            RefreshAppStyles(data);
        }
        catch (Exception) { }
        CorrectionRows.Children.Clear();
        List<KeyValuePair<string, string>> all;
        try { all = CorrectionList.Read(corrections); }
        catch (ArgumentException) { CorrectionEmpty.Text = "Could not read saved corrections. Open My words in Settings to review them."; all = new(); }
        string filter = WordsSearch.Text.Trim();
        var pairs = all.Where(p => p.Key.Contains(filter, StringComparison.OrdinalIgnoreCase) || p.Value.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();
        foreach (var pair in pairs) CorrectionRows.Children.Add(CorrectionRow(pair.Key, pair.Value, pair.Key, pair.Value));
        if (all.Count > 0) CorrectionEmpty.Text = "No corrections match your search.";
        else if (corrections.Length == 0) CorrectionEmpty.Text = "No corrections yet. Add the words Ivy gets wrong.";
        CorrectionEmpty.Visibility = pairs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        CorrectionCount.Text = filter.Length == 0 ? $"{all.Count} of 25" : $"{pairs.Count} shown · {all.Count} of 25";
        FillStats();
    }

    // The two actions remain visible and focusable for mouse, touch and keyboard users.
    private Border CorrectionRow(string heard, string written, string removeHeard, string replaceWritten)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(84) });
        var left = new TextBlock { Text = heard, Style = (Style)FindResource("Mono"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        right.Children.Add(new TextBlock { Text = "→", Foreground = (Brush)FindResource("mutedForeground"), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
        right.Children.Add(new TextBlock { Text = written, Style = (Style)FindResource("Body"), TextTrimming = TextTrimming.CharacterEllipsis });
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var edit = new Button { Content = "✎", Style = (Style)FindResource("IconButton"), ToolTip = "Edit " + written };
        var remove = new Button { Content = "✕", Style = (Style)FindResource("IconButton"), ToolTip = "Remove " + written };
        AutomationProperties.SetName(edit, "Edit " + written);
        AutomationProperties.SetName(remove, "Remove " + written);
        edit.Click += (_, _) => BeginCorrectionEdit(heard, written);
        remove.Click += async (_, _) => await RemoveCorrection(removeHeard, replaceWritten);
        actions.Children.Add(edit); actions.Children.Add(remove);
        Grid.SetColumn(right, 1); Grid.SetColumn(actions, 2);
        grid.Children.Add(left); grid.Children.Add(right); grid.Children.Add(actions);

        var row = new Border
        {
            Style = (Style)FindResource("Row"),
            Child = grid,
            Background = Brushes.Transparent,
        };
        Lively.MakeTactile(edit);
        Lively.MakeTactile(remove);
        return row;
    }

    private void BeginCorrectionEdit(string heard, string written)
    {
        OpenCorrectionsTab();
        editingCorrection = heard;
        ShowCorrectionDraft(true);
        Lively.FadeIn(CorrectionDraft); Lively.RiseIn(CorrectionDraft);
        HeardInput.Text = heard; WrittenInput.Text = written;
        HeardInput.Focus();
    }

    // The draft is the inline editor. Add and edit share it, so there is one pair of fields and one
    // Save, and no second dialog to keep in step with the first.
    private void ShowCorrectionDraft(bool open) => CorrectionDraft.Visibility = open ? Visibility.Visible : Visibility.Collapsed;

    private void AddCorrection(object sender, RoutedEventArgs e)
    {
        editingCorrection = null;
        HeardInput.Clear(); WrittenInput.Clear(); CorrectionMessage.Text = "";
        OpenCorrectionsTab(); ShowCorrectionDraft(true);
        Lively.FadeIn(CorrectionDraft); Lively.RiseIn(CorrectionDraft); HeardInput.Focus();
    }

    private void SaveCorrection(object sender, RoutedEventArgs e)
    {
        string heard = HeardInput.Text.Trim(), written = WrittenInput.Text.Trim();
        if (heard.Length == 0 || written.Length == 0) { CorrectionMessage.Text = "Fill in both sides, then save."; return; }
        if (heard.Contains('=') || written.Contains('=')) { CorrectionMessage.Text = "Phrases cannot contain the equals sign."; return; }
        try
        {
            var data = PersonalizationStore.Load();
            data.Corrections = CorrectionList.Save(data.Corrections ?? "", editingCorrection, heard, written);
            PersonalizationStore.Save(data);
            CorrectionMessage.Text = "";
            editingCorrection = null;
            HeardInput.Clear(); WrittenInput.Clear();
            ShowCorrectionDraft(false);
            FillWords(SafeLoadPreferences());
        }
        catch (ArgumentException ex) { CorrectionMessage.Text = ex.Message; }
        catch (Exception) { CorrectionMessage.Text = "Could not save that correction."; }
    }

    private async Task RemoveCorrection(string heard, string written)
    {
        if (IvyDialog.Show($"Remove “{heard} → {written}”?", "Ivy Say", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try
        {
            var data = PersonalizationStore.Load();
            data.Corrections = CorrectionList.Remove(data.Corrections ?? "", heard, written);
            PersonalizationStore.Save(data);
            FillWords(SafeLoadPreferences());
        }
        catch (Exception) { IvyDialog.Show("Could not remove that correction.", "Ivy Say"); }
        await Task.CompletedTask;
    }

    private void CorrectionDraftChanged(object sender, TextChangedEventArgs e) => CorrectionMessage.Text = "";

    private void CancelCorrectionDraft(object sender, RoutedEventArgs e)
    {
        editingCorrection = null; HeardInput.Clear(); WrittenInput.Clear(); CorrectionMessage.Text = ""; ShowCorrectionDraft(false);
    }

    private void WordsSearchChanged(object sender, TextChangedEventArgs e)
    {
        if (IsLoaded) FillWords(SafeLoadPreferences());
    }

    // Words · Corrections · Saved phrases, in the mock's order. Corrections opens first because
    // it is the list people come to this page to read.
    private void OpenCorrectionsTab()
    {
        if (PageWords.Visibility != Visibility.Visible) ShowPage(1);
        WordsTabs.SelectedIndex = 1;
    }

    private void WordsTabChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        if (WordsTabs.SelectedIndex != 1) { editingCorrection = null; ShowCorrectionDraft(false); }
        if (WordsTabs.SelectedContent is UIElement content && e.Source == WordsTabs) { Lively.FadeIn(content, 160); Lively.RiseIn(content); }
    }

    private void FillStats()
    {
        double? average = UsageStatistics.Default.SevenDayAverage(DateTime.Now);
        StatsValue.Text = average.HasValue ? $"{average.Value:F0} WPM" : "— WPM";
        StatsDetail.Text = average.HasValue ? "Average over the last seven days." : "Dictate a few sentences and your pace shows up here.";
    }

    private void RefreshAppStyles(PersonalizationData data)
    {
        AppStyleList.Items.Clear();
        foreach (var profile in data.AppStyles) AppStyleList.Items.Add(new ComboBoxItem { Content = AppStyleProfiles.Summary(profile), Tag = profile.App });
        if (AppStyleList.Items.Count > 0) AppStyleList.SelectedIndex = 0;
    }

    // ---------- Style ----------

    private void FillStyle(Preferences preferences)
    {
        string mode = FormattingModes.Normalize(preferences.FormattingMode);
        var tones = new (Button Card, FrameworkElement Tick, TextBlock Preview, string Text)[]
        {
            (ToneClean, ToneCleanTick, StylePreview, "“So can we move the call to Monday?”"),
            (ToneConcise, ToneConciseTick, StylePreview, "“Can we move the call to Monday?”"),
            (ToneStructured, ToneStructuredTick, StylePreview, "“Request: move the call to Monday.”"),
        };
        string[] names = { "clean", "concise", "structured" };
        for (int i = 0; i < tones.Length; i++)
        {
            bool selected = names[i] == mode;
            tones[i].Tick.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
            tones[i].Card.BorderBrush = (Brush)FindResource(selected ? "primary" : "border");
            tones[i].Card.BorderThickness = new Thickness(selected ? 2 : 1);
        }
        StylePreviewTone.Text = FormattingModes.Label(mode);
        StylePreview.Text = tones[Math.Max(0, Array.IndexOf(names, mode))].Text;
        // Tidy-up is pinned on by the product: the switch states that, and says so if pressed.
        PolishSwitch.IsChecked = true;
    }

    private void ChooseTone(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string mode }) return;
        try
        {
            var preferences = Preferences.Load();
            preferences.FormattingMode = FormattingModes.Normalize(mode);
            preferences.Save();
        }
        catch (Exception) { IvyDialog.Show("Could not save the style.", "Ivy Say"); }
        FillStyle(SafeLoadPreferences());
        OptionsChanged?.Invoke(this, EventArgs.Empty);
    }

    // ---------- Garden ----------

    private void FillVine(Preferences preferences, DateTime now)
    {
        var (words, streak) = SproutHistory.Default.Read(now);
        int leafCount = Leaves(words);
        int flowers = (int)(words / 1000);
        VineLeaves.Text = $"{leafCount} {(leafCount == 1 ? "leaf" : "leaves")} · {flowers} {(flowers == 1 ? "flower" : "flowers")}";
        VineLifetime.Text = $"{WordCount.Number(words)} lifetime {(words == 1 ? "word" : "words")}";
        VineNext.Text = VineCanvas.NextLeafLabel((int)Math.Min(words, int.MaxValue));
        VineHint.Text = streak > 0 ? $"{streak}-day streak · hover a branch" : "Hover a branch to inspect that week";
        var week = UsageStatistics.Default.WordsThisWeek(now);
        var labels = new List<(string Caption, int Words)>();
        for (int i = 0; i < 3; i++)
        {
            int index = Math.Max(0, week.Count - 1 - i);
            string caption = i == 0 ? "This week" : i == 1 ? "Last week" : "Two weeks ago";
            labels.Add((caption, index < week.Count ? week[index] : 0));
        }
        Vine.SetData((int)Math.Min(words, int.MaxValue), labels.ToArray());
    }

    // Save as image: the drawing is already vector, so this renders the same canvas to a PNG the
    // user can keep. It goes to the desktop, with the count in the name.
    private void SaveVineImage(object sender, RoutedEventArgs e)
    {
        try
        {
            Vine.UpdateLayout();
            if (Vine.ActualWidth < 10 || Vine.ActualHeight < 10) { IvyDialog.Show("The vine is not on screen yet.", "Ivy Say"); return; }
            var bitmap = new RenderTargetBitmap((int)Vine.ActualWidth, (int)Vine.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(Vine);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            var (words, _) = SproutHistory.Default.Read(DateTime.Now);
            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), $"Ivy Say vine · {Leaves(words)} leaves.png");
            using (var stream = File.Create(path)) encoder.Save(stream);
            IvyDialog.Show("Saved to your desktop as “" + Path.GetFileName(path) + "”.", "Ivy Say");
        }
        catch (Exception) { IvyDialog.Show("Couldn't save the image. Try a different folder.", "Ivy Say"); }
    }

    // ---------- History ----------

    private void FillHistory(Preferences preferences)
    {
        SetRetentionChip(preferences.HistoryDays);
        HistoryAudio.IsChecked = preferences.HistoryAudioEnabled;
    }

    private void SetRetentionChip(int days)
    {
        foreach (var (button, value) in new[] { (Keep7, 7), (Keep30, 30), (Keep90, 90) })
            button.Style = (Style)FindResource(value == days ? "PillButtonOn" : "PillButton");
    }

    private void ChooseRetention(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag } || !int.TryParse(tag, out int days)) return;
        try
        {
            var preferences = Preferences.Load();
            preferences.HistoryDays = HistoryPolicy.Days(days);
            preferences.Save();
        }
        catch (Exception) { }
        SetRetentionChip(HistoryPolicy.Days(days));
    }

    // Loaded when the page is shown, not on every refresh: reading a hundred encrypted rows on each
    // keystroke elsewhere would be work nobody asked for.
    internal async Task LoadHistoryAsync()
    {
        try
        {
            var preferences = SafeLoadPreferences();
            HistoryRows.Children.Clear();
            if (!preferences.HistoryEnabled)
            {
                HistoryEmpty.Text = "History is off. Turn it on below and your next dictations are saved here.";
                return;
            }
            var entries = await DictationHistory.ListAsync(preferences.HistoryDays);
            HistoryEmpty.Text = entries.Count == 0 ? "Nothing saved yet. Your next dictation appears here." : "";
            foreach (var entry in entries.Take(100)) HistoryRows.Children.Add(HistoryRow(entry));
        }
        catch (Exception) { HistoryEmpty.Text = "Couldn't read your history. You can delete it and start again."; }
    }

    // One entry: time, the app it was typed into, the text, and copy/delete. The first entry also
    // shows what was heard beside what was typed, because that is the question history answers.
    private Border HistoryRow(HistoryEntry entry)
    {
        var content = new StackPanel();
        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition());
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var time = new TextBlock { Text = entry.CreatedUtc.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture), Style = (Style)FindResource("HintText"), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        // The app the words were typed into, as the mock's chips show it. Entries saved before
        // Ivy Say recorded the app, or ones where the target was a protected field, have none.
        var app = new Border { Style = (Style)FindResource("Chip"), Margin = new Thickness(0, 0, 12, 0) };
        app.Child = new TextBlock { Text = AppLabels.For(entry.App) ?? "Ivy Say", Style = (Style)FindResource("ChipText") };
        var text = new TextBlock { Text = entry.Result, Style = (Style)FindResource("Body"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        var copy = new Button { Content = "⧉", Style = (Style)FindResource("IconButton"), ToolTip = "Copy text" };
        copy.Click += (_, _) => { try { Clipboard.SetText(entry.Result); } catch (Exception) { } };
        var delete = new Button { Content = "🗑", Style = (Style)FindResource("IconButton"), ToolTip = "Delete this entry" };
        delete.Click += async (_, _) => await DeleteHistoryEntry(entry.Id);
        actions.Children.Add(copy); actions.Children.Add(delete);
        Grid.SetColumn(app, 1); Grid.SetColumn(text, 2); Grid.SetColumn(actions, 3);
        top.Children.Add(time); top.Children.Add(app); top.Children.Add(text); top.Children.Add(actions);
        content.Children.Add(top);

        if (!string.IsNullOrWhiteSpace(entry.Raw) && entry.Raw != entry.Result)
        {
            var pair = new Grid { Margin = new Thickness(0, 12, 0, 0) };
            pair.ColumnDefinitions.Add(new ColumnDefinition());
            pair.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            pair.ColumnDefinitions.Add(new ColumnDefinition());
            var raw = new StackPanel();
            raw.Children.Add(new TextBlock { Text = "Raw", Style = (Style)FindResource("HintText"), Margin = new Thickness(0) });
            raw.Children.Add(new TextBlock { Text = entry.Raw, Style = (Style)FindResource("Mono"), Margin = new Thickness(0, 2, 0, 0) });
            var cleaned = new StackPanel { Margin = new Thickness(16, 0, 0, 0) };
            cleaned.Children.Add(new TextBlock { Text = "Cleaned", Style = (Style)FindResource("HintText"), Foreground = (Brush)FindResource("leaf"), Margin = new Thickness(0) });
            cleaned.Children.Add(new TextBlock { Text = entry.Result, Style = (Style)FindResource("Body"), Margin = new Thickness(0, 2, 0, 0) });
            var divider = new Rectangle { Width = 1, Fill = (Brush)FindResource("border"), Margin = new Thickness(0) };
            Grid.SetColumn(cleaned, 2); Grid.SetColumn(divider, 1);
            pair.Children.Add(raw); pair.Children.Add(divider); pair.Children.Add(cleaned);
            content.Children.Add(new Border { Style = (Style)FindResource("Well"), Margin = new Thickness(0, 10, 0, 0), Child = pair });
        }
        return new Border { Style = (Style)FindResource("Row"), Child = content };
    }

    private async Task DeleteHistoryEntry(Guid id)
    {
        if (IvyDialog.Show("Delete this dictation and its audio?", "Ivy Say", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try { await DictationHistory.DeleteAsync(id); await LoadHistoryAsync(); }
        catch (Exception) { IvyDialog.Show("Could not delete this entry.", "Ivy Say"); }
    }

    private async void DeleteAllHistory(object sender, RoutedEventArgs e)
    {
        if (IvyDialog.Show("Delete every saved dictation and all audio?", "Ivy Say", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        try { await DictationHistory.ClearAsync(); await LoadHistoryAsync(); }
        catch (Exception) { IvyDialog.Show("Couldn't delete your history.", "Ivy Say"); }
    }

    private async void DeleteAllAudio(object sender, RoutedEventArgs e)
    {
        if (IvyDialog.Show("Delete all saved audio but keep the text?", "Ivy Say", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try { await DictationHistory.ClearAudioAsync(); await LoadHistoryAsync(); }
        catch (Exception) { IvyDialog.Show("Couldn't delete all audio. Some may still be there.", "Ivy Say"); }
    }

    private void EnableHistory(object sender, RoutedEventArgs e)
    {
        try
        {
            var preferences = Preferences.Load();
            preferences.HistoryEnabled = !preferences.HistoryEnabled;
            preferences.Save();
        }
        catch (Exception) { }
        _ = LoadHistoryAsync();
    }

    // ---------- Your words: the small destructive actions ----------

    private void ClearStats(object sender, RoutedEventArgs e)
    {
        if (IvyDialog.Show("Clear your word count, speaking time and pace? Your saved words and corrections stay.", "Ivy Say", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try { UsageStatistics.Default.Clear(); FillStats(); FillHome(SafeLoadPreferences(), DateTime.Now); FillSidebar(DateTime.Now); FillVine(SafeLoadPreferences(), DateTime.Now); }
        catch (Exception) { IvyDialog.Show("Couldn't clear your statistics.", "Ivy Say"); }
    }

    private void RemoveAppStyle(object sender, RoutedEventArgs e)
    {
        if (AppStyleList.SelectedItem is not ComboBoxItem { Tag: string name }) return;
        try
        {
            var data = PersonalizationStore.Load();
            data.AppStyles.RemoveAll(profile => profile.App == name);
            PersonalizationStore.Save(data);
            RefreshAppStyles(data);
        }
        catch (Exception) { IvyDialog.Show("Couldn't remove that app style.", "Ivy Say"); }
    }

    private void ClearAppStyles(object sender, RoutedEventArgs e)
    {
        if (IvyDialog.Show("Forget every app style Ivy Say has learned? Your words and corrections stay.", "Ivy Say", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try
        {
            var data = PersonalizationStore.Load();
            data.AppStyles.Clear();
            PersonalizationStore.Save(data);
            RefreshAppStyles(data);
        }
        catch (Exception) { IvyDialog.Show("Couldn't clear the app styles.", "Ivy Say"); }
    }

    // ---------- the Settings page ----------

    // Settings is SettingsView, hosted in this window rather than opened as a second one: it owns
    // the save bar, the validation and the twenty-odd controls the tests address by name, and the
    // shell only decides where it sits.
    private SettingsView? settingsPage;
    internal SettingsView? SettingsPage => settingsPage;
    internal bool IsShowingSettings => currentPage == SettingsIndex;
    internal event EventHandler<SettingsView>? SettingsOpened;
    internal event EventHandler? SettingsClosed;

    internal void OpenSettings(string page = "start")
    {
        EnsureSettingsPage();
        if (settingsPage is { } view) view.MoveToPage(page);
        ShowPage(SettingsIndex);
    }

    private void EnsureSettingsPage()
    {
        if (settingsPage != null) return;
        settingsPage = new SettingsView();
        settingsPage.CloseRequested += (_, _) => ShowPage(0);
        SettingsSlot.Content = settingsPage;
        SettingsOpened?.Invoke(this, settingsPage);
        settingsPage.Loaded += (_, _) => settingsPage?.FocusFirstControl();
    }

    private void ReleaseSettingsPage()
    {
        if (settingsPage == null) return;
        settingsPage.Detach();
        SettingsSlot.Content = null;
        settingsPage = null;
        SettingsClosed?.Invoke(this, EventArgs.Empty);
    }

    // ---------- actions ----------

    private static string ShortcutLabel(Preferences preferences) => SettingsView.ShortcutLabel(ShortcutBinding.From(preferences));

    // The key on its own, for the sentence "Ready. Press ` anywhere." A sentence reads badly with
    // "Ctrl + Shift + Oem3" in the middle.
    private static string ShortcutKey(Preferences preferences)
    {
        var binding = ShortcutBinding.From(preferences);
        return binding.Valid ? SettingsView.ShortcutLabel(binding) : "your key";
    }

    internal void FocusKey()
    {
        if (currentPage != 0) ShowPage(0);
        editingHomeKey = true;
        RefreshStatus();
        HomeKey.BringIntoView();
        HomeKey.Focus();
    }

    private void ChangeHomeKey(object sender, RoutedEventArgs e) => FocusKey();
    private void HomeKeyKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { SaveHomeKey(sender, e); e.Handled = true; }
    }
    private void SaveHomeKey(object sender, RoutedEventArgs e)
    {
        string key = HomeKey.Password.Trim();
        if (!key.StartsWith("gsk_", StringComparison.Ordinal) || key.Length < 10 || key.Length > 512 || key.Any(char.IsWhiteSpace) || key.Any(char.IsControl))
        {
            homeKeyMessage = "Enter a Groq key starting with gsk_, without spaces.";
            RefreshStatus();
            HomeKey.Focus();
            return;
        }
        try { KeyStore.Save(key); }
        catch
        {
            homeKeyMessage = "Couldn't save the key for this Windows account. Try again.";
            RefreshStatus();
            return;
        }
        HomeKey.Clear();
        Diagnostics.Record(DiagnosticKind.KeySaved, DiagnosticStage.Setup);
        editingHomeKey = false;
        lastHomeKeyExists = true;
        homeKeyMessage = "Key saved securely. It has not been checked with Groq.";
        if (onboarding) onboardingStep = 2;
        RefreshStatus();
        if (onboarding) OnboardingCard.BringIntoView(); else FocusPractice();
    }
    internal void FocusPractice()
    {
        PracticeText.BringIntoView();
        PracticeText.Focus();
    }
    internal bool IsPracticeFocused => currentPage == 0 && IsVisible && PracticeText.IsKeyboardFocusWithin;
    internal void InsertPracticeText(string text)
    {
        // Never redirect into some other window if the practice view disappears mid-recording.
        if (!IsLoaded || !IsVisible) throw new InvalidOperationException("The practice window is no longer open.");
        PracticeText.SelectedText = text;
        PracticeText.CaretIndex = PracticeText.SelectionStart;
        if (onboarding && onboardingStep == 3) { onboardingPracticeComplete = true; RefreshStatus(); OnboardingCard.BringIntoView(); }
    }

    private void StartDictation(object sender, RoutedEventArgs e)
    {
        if (onboarding && onboardingStep < 3) { OnboardingCard.BringIntoView(); return; }
        DictationRequested?.Invoke(this, CurrentState == PillState.Listening ? "stop" : "start");
    }
    private void RecoverLast(object sender, RoutedEventArgs e) => RecoveryRequested?.Invoke(this, EventArgs.Empty);
    private void CloseGarden(object sender, RoutedEventArgs e) => Close();

    // Settings is where a binding, a language or a microphone is changed, so every one of these
    // opens it on the page that owns the answer instead of duplicating the control here.
    private void OpenStartSettings(object sender, RoutedEventArgs e) => OpenSettings("start");
    private void OpenStartupSettings(object sender, RoutedEventArgs e) => OpenSettings("start");
    private void OpenNotesFromSettings(object sender, RoutedEventArgs e) => OpenSettings("extras");
    private void OpenNotesForSnippets(object sender, RoutedEventArgs e) => OpenSettings("words");

    private void ExplainSafety(object sender, RoutedEventArgs e) =>
        IvyDialog.Show("Guarded holds text if a sentence flips a negation or retracts itself, so you decide before it is typed. Unrestricted types straight away. Review all asks every time.", "Safety review", MessageBoxButton.OK, MessageBoxImage.None);

    private void ChooseTheme(object sender, RoutedEventArgs e) =>
        IvyDialog.Show("Windows are always warm paper. The floating pill is always the dark palette, so it stays readable over a white document and a black one alike.", "Look", MessageBoxButton.OK, MessageBoxImage.None);

    private void DragWindow(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed) return;
        try { DragMove(); } catch (InvalidOperationException) { }
    }

    private void OnPreviewKey(object sender, KeyEventArgs e)
    {
        // Escape leaves the page you are on rather than the app: that is what a window with pages
        // does, and quitting from Escape would lose an unsaved correction.
        if (e.Key == Key.Escape)
        {
            if (currentPage == SettingsIndex) ShowPage(0); else Close();
            e.Handled = true;
            return;
        }
        // Ctrl+1–6 jump between pages, the same way Ctrl+, reaches Settings.
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (e.Key == Key.OemComma) { OpenSettings("start"); e.Handled = true; return; }
            int index = e.Key switch { Key.D1 or Key.NumPad1 => 0, Key.D2 or Key.NumPad2 => 1, Key.D3 or Key.NumPad3 => 2, Key.D4 or Key.NumPad4 => 3, Key.D5 or Key.NumPad5 => 4, Key.D6 or Key.NumPad6 => 5, _ => -1 };
            if (index >= 0) { ShowPage(index); e.Handled = true; }
        }
    }

    // ---------- host contract ----------

    // The window is a view. MainWindow owns the microphone, the hotkey and the insertion, tells this
    // what is true and asks it for actions; nothing here starts a recording by itself.
    internal PillState CurrentState { get; set; } = PillState.Idle;
    internal string? ShortcutProblem { get; set; }
    internal string? LastProblem { get; set; }
    internal string? RecoverableText { get; set; }
    internal event EventHandler<string>? DictationRequested;
    internal event EventHandler? RecoveryRequested;
    // Raised after a preference is written from this window, so the host can re-register the hotkey
    // and repaint the pill without the window knowing how either is done.
    internal event EventHandler? OptionsChanged;

    private static Preferences SafeLoadPreferences()
    {
        try { return Preferences.Load(); }
        catch (Exception) { return new Preferences(); }
    }

    private static string Greeting(DateTime now) => now.Hour switch
    {
        < 5 => "Still up?",
        < 12 => "Good morning.",
        < 17 => "Good afternoon.",
        _ => "Good evening.",
    };
}
