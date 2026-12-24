using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NAudio.Wave;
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
    private const int HistoryIndex = 4;
    private const int SettingsIndex = 5;
    private int currentPage;
    private string? editingCorrection;
    private bool wordsDirty;
    private bool fillingWords;
    private bool editingHomeKey;
    private string? homeKeyMessage;
    private bool? lastHomeKeyExists;
    private bool onboarding;
    private bool onboardingPracticeComplete;
    private bool editingOnboardingKey;
    private WaveOutEvent? historyPlayer;
    private WaveFileReader? historyReader;
    private byte[]? historyAudio;
    private Guid? historyPlayingId;
    private int historyPlaybackVersion;
    private int historyLoadVersion;
    private bool historyFocusPending;
    private Button? historyFirstAction;
    private readonly Dictionary<Guid, Button> historyPlayButtons = new();
    internal event EventHandler? OnboardingCompleted;

    // The one shortcut test is a real dictation. If somebody presses the shortcut while this is
    // true, MainWindow routes the recording into OnboardingPractice instead of advancing a step.
    internal bool AwaitingPractice => onboarding && currentPage == 0 && IsVisible && SetupReady(SafeLoadPreferences()) && !onboardingPracticeComplete;

    internal void BeginOnboarding()
    {
        onboarding = true;
        onboardingPracticeComplete = false;
        editingOnboardingKey = !SetupReady(SafeLoadPreferences());
        Diagnostics.Record(DiagnosticKind.WelcomeShown, DiagnosticStage.Setup);
        if (currentPage != 0) ShowPage(0); else RefreshStatus();
    }

    internal void RequestPracticeDictation()
    {
        if (!AwaitingPractice) return;
        Activate();
        FocusPractice();
        DictationRequested?.Invoke(this, CurrentState == PillState.Listening ? "stop" : "start");
    }

    private void FinishOnboarding(object sender, RoutedEventArgs e)
    {
        if (!onboarding || !onboardingPracticeComplete) return;
        try { FirstRunSession.Complete(); }
        catch { OnboardingDetail.Text = "Couldn't save setup. Please try again."; return; }
        onboarding = false;
        editingOnboardingKey = false;
        RefreshStatus();
        OnboardingCompleted?.Invoke(this, EventArgs.Empty);
    }

    public GardenWindow()
    {
        InitializeComponent();
        PageScroll.SizeChanged += (_, _) => ResizeGarden();
        ShowPage(0);
        Loaded += (_, _) =>
        {
            RefreshGarden();
            // Reaching the window is a deliberate act, so this is one of the two places allowed to
            // take focus. The pages themselves never do.
            Activate();
            if (onboarding) { if (SetupReady(SafeLoadPreferences())) FocusPractice(); else FocusKey(); }
            else if (!SetupReady(SafeLoadPreferences())) FocusKey();
        };
        PreviewKeyDown += OnPreviewKey;
        Closing += (_, e) => { if (!ConfirmLeaveWords()) e.Cancel = true; };
        Closed += (_, _) => { StopHistoryPlayback(); settingsPage = null; };
    }

    private Button[] NavButtons => new[] { NavHome, NavWords, NavStyle, NavGarden, NavHistory, NavSettings };
    private TextBlock[] NavIcons => new[] { NavHomeIcon, NavWordsIcon, NavStyleIcon, NavGardenIcon, NavHistoryIcon, NavSettingsIcon };
    private TextBlock[] NavLabels => new[] { NavHomeLabel, NavWordsLabel, NavStyleLabel, NavGardenLabel, NavHistoryLabel, NavSettingsLabel };

    // Which page the window opens on, for the tray's "Garden" and a failure's jump.
    public int StartPage { get => currentPage; set => ShowPage(value); }
    public string StartPageName => PageNames[Math.Clamp(currentPage, 0, PageNames.Length - 1)];

    // One home for saved dictations: Settings and anything else that used to open a second
    // History window lands on this page instead, with the entries loaded and focus inside them.
    internal void ShowHistoryPage()
    {
        if (!IsVisible) Show();
        if (currentPage == HistoryIndex)
        {
            historyFocusPending = true;
            _ = LoadHistoryAsync();
            return;
        }
        ShowPage(HistoryIndex);
    }

    private bool ConfirmLeaveWords()
    {
        if (!wordsDirty) return true;
        if (IvyDialog.Show("Leave your words without saving?", "Ivy Say", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return false;
        wordsDirty = false;
        WordsSaveButton.Visibility = Visibility.Collapsed;
        WordsSaveState.Text = "All changes saved";
        return true;
    }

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
        // Your words is the only page that can hold unsaved edits. Leaving it asks first, and a
        // "no" keeps the user where the edits are rather than silently discarding them.
        if (currentPage == 1 && index != 1 && !ConfirmLeaveWords()) return;
        bool leavingSettings = currentPage == SettingsIndex && index != SettingsIndex;
        if (leavingSettings && settingsPage is { } open)
        {
            if (!open.ConfirmDiscard()) return;
            open.Detach();
        }
        if (index == SettingsIndex) EnsureSettingsPage();
        else if (leavingSettings) ReleaseSettingsPage();

        int previousPage = currentPage;
        bool pageChanged = currentPage != index;
        if (previousPage == HistoryIndex && index != HistoryIndex) StopHistoryPlayback();
        currentPage = index;
        // The Garden owns the available page; other pages keep their reading column.
        Column.MaxWidth = index == 3 ? double.PositiveInfinity : 680;
        Column.Margin = index == 3 ? new Thickness(0) : new Thickness(32, 28, 32, 32);
        ResizeGarden();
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
        Lively.MoveIndicator(NavIndicatorShift, index * 38, pageChanged && IsLoaded);
        // Only one scroll region is live at a time: the shared page scroller for the five pages,
        // or the tabs' own scroller inside Settings. Leaving both visible lets the page scroller
        // steal the wheel over Settings once a tab is at its end.
        PageScroll.Visibility = index == SettingsIndex ? Visibility.Collapsed : Visibility.Visible;
        PageScroll.ScrollToTop();
        RefreshGarden();
        if (index == HistoryIndex)
        {
            if (pageChanged) historyFocusPending = true;
            _ = LoadHistoryAsync();
        }
        if (pageChanged && IsLoaded)
        {
            Lively.Page(pages[index], index > previousPage ? 1 : -1);
            Lively.State(icons[index]);
            if (index == 3)
            {
                Lively.GardenEntrance(GardenHeading, MotionSpec.GardenEntranceMs);
                Lively.GardenEntrance(GardenIntroduction, MotionSpec.GardenEntranceMs + MotionSpec.GardenEntranceStaggerMs);
                Lively.GardenEntrance(GardenStatsCard, MotionSpec.GardenEntranceMs + MotionSpec.GardenEntranceStaggerMs * 2);
            }
        }
    }

    private void ResizeGarden()
    {
        if (currentPage != 3) return;
        PageGarden.MinHeight = Math.Max(440, PageScroll.ActualHeight);
    }

    public void RefreshGarden()
    {
        var preferences = SafeLoadPreferences();
        var now = DateTime.Now;
        GreetingLine.Text = Greeting(now);
        // A person who turned the vine off should not be shown a vine anywhere.
        var vine = preferences.ShowVine ? Visibility.Visible : Visibility.Collapsed;
        HomeSprigCard.Visibility = vine;
        GardenScene.Visibility = vine;
        GardenDisabled.Visibility = preferences.ShowVine ? Visibility.Collapsed : Visibility.Visible;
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

    private void FillOnboarding(Preferences preferences)
    {
        bool hasKey = KeyStore.Exists;
        bool complete = onboardingPracticeComplete;
        bool localReady = LocalSpeechModels.CanHandle(preferences.Language);
        string mode = TranscriptionModes.Normalize(preferences.TranscriptionMode);
        bool localMissing = mode == TranscriptionModes.Local && !localReady;
        bool ready = TranscriptionSetup.IsReady(preferences, hasKey);
        bool localOnly = ready && mode == TranscriptionModes.Local;
        string shortcut = ShortcutBinding.From(preferences).Valid ? ShortcutKey(preferences) : "your shortcut";
        OnboardingTitle.Text = complete ? "That's it. Ivy Say is ready." : "One sentence and you're in.";
        OnboardingDetail.Text = complete
            ? "Your words went into the box. Finish setup when you're ready."
            : localMissing
                ? "Offline speech is missing for this language. Add it in Windows settings, or choose Auto."
            : ready
                ? "Hold " + shortcut + " and say the sentence below. Or click Try it."
                : "Paste your Groq key, or use offline speech. Then hold " + shortcut + " and say the sentence below.";
        OnboardingKeyPanel.Visibility = editingOnboardingKey || (!hasKey && !localReady) ? Visibility.Visible : Visibility.Collapsed;
        OnboardingUseOffline.Visibility = !hasKey && localReady && !localOnly ? Visibility.Visible : Visibility.Collapsed;
        OnboardingChangeKey.Visibility = (hasKey || localReady) && !editingOnboardingKey ? Visibility.Visible : Visibility.Collapsed;
        OnboardingChangeKey.Content = hasKey ? "Change key" : "Add key";
        SetLiveStatus(OnboardingKeyStatus, hasKey && !editingOnboardingKey
            ? "Key saved on this PC. It has not been checked with Groq."
            : localOnly
                ? "Offline speech is on. No key is needed, and Ivy Say sends no audio to Groq."
                : localReady
                    ? "Offline speech is ready. Add a key only to use the cloud as well."
                    : "Starts with gsk_. Get one at console.groq.com. It stays encrypted on this PC; audio goes to Groq.");
        OnboardingPrompt.Text = SpeechLanguages.SentenceFor(preferences.Language);
        TextDirection.Apply(OnboardingPrompt, OnboardingPrompt.Text);
        OnboardingShortcut.Text = shortcut;
        OnboardingPractice.IsEnabled = ready;
        OnboardingTryButton.Visibility = ready && !complete ? Visibility.Visible : Visibility.Collapsed;
        OnboardingTryButton.IsEnabled = ready;
        OnboardingTryButton.Content = CurrentState == PillState.Listening ? "Stop" : "Try it";
        OnboardingChange.Visibility = ready ? Visibility.Visible : Visibility.Collapsed;
        OnboardingFinish.Visibility = complete ? Visibility.Visible : Visibility.Collapsed;
        SetLiveStatus(OnboardingStatus, complete
            ? "You can close this window or keep exploring."
            : !string.IsNullOrEmpty(ShortcutProblem) ? "Shortcut unavailable: " + ShortcutProblem + ". Choose another."
            : LastProblem is { Length: > 0 } problem ? problem
            : localMissing ? "Offline speech is missing for this language. Add it in Windows settings, or choose Auto."
            : !ready ? "Add a key or an offline speech language to begin."
            : localOnly ? "Offline speech is ready. Press the shortcut anywhere, or click Try it."
            : hasKey ? "Press the shortcut anywhere, or click Try it. Audio goes to Groq."
            : "Offline speech is ready. Press the shortcut anywhere, or click Try it.");
    }

    // WPF does not announce a changed TextBlock by itself. The onboarding and History status
    // lines need this: they are where an invalid key, a taken shortcut, a failed recording, a
    // playback problem or a copy confirmation lands, and the answer should reach a screen reader
    // without moving focus away from the page.
    private void SetLiveStatus(TextBlock target, string text)
    {
        if (target.Text == text) { TextDirection.Apply(target, text); return; }
        target.Text = text;
        TextDirection.Apply(target, text);
        if (!IsLoaded) return;
        var peer = UIElementAutomationPeer.FromElement(target) ?? UIElementAutomationPeer.CreatePeerForElement(target);
        peer?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private void FillHome(Preferences preferences, DateTime now)
    {
        bool hasKey = KeyStore.Exists;
        OnboardingCard.Visibility = onboarding ? Visibility.Visible : Visibility.Collapsed;
        NormalHome.Visibility = onboarding ? Visibility.Collapsed : Visibility.Visible;
        if (onboarding) FillOnboarding(preferences);
        if (lastHomeKeyExists is bool previous && previous != hasKey) homeKeyMessage = null;
        lastHomeKeyExists = hasKey;
        bool localReady = LocalSpeechModels.CanHandle(preferences.Language);
        string mode = TranscriptionModes.Normalize(preferences.TranscriptionMode);
        bool localMissing = mode == TranscriptionModes.Local && !localReady;
        bool ready = TranscriptionSetup.IsReady(preferences, hasKey);
        bool localOnly = ready && mode == TranscriptionModes.Local;
        HomeKeyPanel.Visibility = editingHomeKey || (!hasKey && !localReady) ? Visibility.Visible : Visibility.Collapsed;
        HomeKeyChange.Visibility = hasKey || localReady ? Visibility.Visible : Visibility.Collapsed;
        HomeKeyChange.Content = hasKey ? "Change key" : "Add key";
        HomeKeyTitle.Text = localReady && !hasKey ? "Offline speech" : "Groq key";
        HomeKeyStatus.Text = homeKeyMessage ?? (hasKey
            ? "Key saved on this PC. It has not been checked with Groq."
            : localOnly && localReady ? "Offline speech is on. No key is needed, and Ivy Say sends no audio to Groq."
            : localReady ? "Offline speech is available. Add a key to use the cloud as well."
            : "Paste your Groq key. It is encrypted on this PC; audio is sent to Groq.");
        bool listening = CurrentState == PillState.Listening;
        bool working = CurrentState == PillState.Working;
        StatusLine.Text = LastProblem is { Length: > 0 } problem ? "Needs you. " + problem
            : listening ? "Listening. Speak normally."
            : working ? "Working. Tidying what you said."
            : localMissing ? "Offline speech is missing for this language. Add it in Windows settings, or choose Auto or Cloud."
            : !ready ? "Add your Groq key or an offline speech language to get started."
            : !string.IsNullOrEmpty(ShortcutProblem) ? "Shortcut unavailable. Open Settings to choose another."
            : !ShortcutBinding.From(preferences).Valid ? "Ready. Try dictation below; choose a shortcut in Settings."
            : localOnly ? "Ready. Press " + ShortcutKey(preferences) + " anywhere. Offline."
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
        // The page has a real Save button, so a background refresh must never overwrite words the
        // user is still editing. Loading runs once on entry and again after a successful save.
        if (!wordsDirty)
        {
            fillingWords = true;
            try
            {
                var data = PersonalizationStore.Load();
                string corrections = data.Corrections ?? "";
                Corrections.Text = corrections;
                Vocabulary.Text = data.Vocabulary;
                LearnedWords.Text = data.LearnedWords;
                Snippets.Text = data.Snippets;
                UsePersonalization.IsChecked = preferences.UsePersonalization;
                LearnCorrections.IsChecked = preferences.LearnCorrections;
                LearnAppStyles.IsChecked = preferences.LearnAppStyles;
                UseSnippets.IsChecked = preferences.UseSnippets;
                SmartSnippetsEnabled.IsChecked = preferences.SmartSnippets;
                // These two only affect a cloud formatting request. Keep them visible so the
                // choice is discoverable, but do not pretend they can run without a key or in
                // Local transcription mode.
                bool cloudWords = KeyStore.Exists && TranscriptionModes.AllowsCloud(preferences.TranscriptionMode);
                LearnAppStyles.IsEnabled = cloudWords;
                SmartSnippetsEnabled.IsEnabled = cloudWords;
                string cloudWordsHint = cloudWords ? "" : "Needs cloud dictation and a saved key.";
                LearnAppStyles.ToolTip = cloudWords ? null : cloudWordsHint;
                SmartSnippetsEnabled.ToolTip = cloudWords ? null : cloudWordsHint;
                LearningStatus.Text = LearningFeedback.Message;
                RefreshAppStyles(data);
            }
            catch (Exception) { }
            finally { fillingWords = false; }
        }
        FillCorrectionRows();
        FillStats();
    }

    private void FillCorrectionRows()
    {
        CorrectionRows.Children.Clear();
        List<KeyValuePair<string, string>> all;
        string corrections = Corrections.Text;
        try { all = CorrectionList.Read(corrections); }
        catch (ArgumentException) { CorrectionEmpty.Text = "Could not read these corrections. Fix the text below, then save."; all = new(); }
        string filter = WordsSearch.Text.Trim();
        var pairs = all.Where(p => p.Key.Contains(filter, StringComparison.OrdinalIgnoreCase) || p.Value.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();
        foreach (var pair in pairs) CorrectionRows.Children.Add(CorrectionRow(pair.Key, pair.Value, pair.Key, pair.Value));
        if (all.Count > 0) CorrectionEmpty.Text = "No corrections match your search.";
        else if (corrections.Length == 0) CorrectionEmpty.Text = "No corrections yet. Add the words Ivy gets wrong.";
        CorrectionEmpty.Visibility = pairs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        CorrectionCount.Text = filter.Length == 0 ? $"{all.Count} of 25" : $"{pairs.Count} shown · {all.Count} of 25";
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
        return row;
    }

    private void BeginCorrectionEdit(string heard, string written)
    {
        OpenCorrectionsTab();
        editingCorrection = heard;
        ShowCorrectionDraft(true);
        Lively.Panel(CorrectionDraft);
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
        Lively.Panel(CorrectionDraft); HeardInput.Focus();
    }

    private void SaveCorrection(object sender, RoutedEventArgs e)
    {
        string heard = HeardInput.Text.Trim(), written = WrittenInput.Text.Trim();
        if (heard.Length == 0 || written.Length == 0) { CorrectionMessage.Text = "Fill in both sides, then save."; return; }
        if (heard.Contains('=') || written.Contains('=')) { CorrectionMessage.Text = "Phrases cannot contain the equals sign."; return; }
        try
        {
            // If the user is also editing the raw text, apply this row change to their draft as
            // well. Reloading the store over it would silently discard what they typed.
            string? draft = wordsDirty ? CorrectionList.Save(Corrections.Text, editingCorrection, heard, written) : null;
            var data = PersonalizationStore.Load();
            data.Corrections = CorrectionList.Save(data.Corrections ?? "", editingCorrection, heard, written);
            PersonalizationStore.Save(data);
            CorrectionMessage.Text = "";
            editingCorrection = null;
            HeardInput.Clear(); WrittenInput.Clear();
            ShowCorrectionDraft(false);
            fillingWords = true;
            Corrections.Text = draft ?? data.Corrections ?? "";
            fillingWords = false;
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
            string? draft = wordsDirty ? CorrectionList.Remove(Corrections.Text, heard, written) : null;
            var data = PersonalizationStore.Load();
            data.Corrections = CorrectionList.Remove(data.Corrections ?? "", heard, written);
            PersonalizationStore.Save(data);
            fillingWords = true;
            Corrections.Text = draft ?? data.Corrections ?? "";
            fillingWords = false;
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
        if (IsLoaded) FillCorrectionRows();
    }

    private void WordsTextChanged(object sender, TextChangedEventArgs e)
    {
        if (fillingWords || !IsLoaded) return;
        MarkWordsDirty();
        if (ReferenceEquals(sender, Corrections)) FillCorrectionRows();
    }

    private void WordsToggleChanged(object sender, RoutedEventArgs e)
    {
        if (fillingWords || !IsLoaded) return;
        MarkWordsDirty();
    }

    private void MarkWordsDirty()
    {
        wordsDirty = true;
        WordsSaveState.Text = "Not saved yet. Press Save words.";
        WordsSaveButton.Visibility = Visibility.Visible;
    }

    private void SaveWords(object sender, RoutedEventArgs e)
    {
        try
        {
            string corrections = Corrections.Text.Trim();
            if (corrections.Length > 4500) throw new ArgumentException("Corrections are too long.");
            PersonalizationRules.Parse(corrections);
            var data = PersonalizationStore.Load();
            data.Vocabulary = Vocabulary.Text.Trim();
            data.LearnedWords = LearnedWords.Text.Trim();
            data.Corrections = corrections;
            data.Snippets = Snippets.Text.Trim();
            var names = SnippetRules.Parse(data.Snippets).Entries.Select(x => x.Key).ToArray();
            string approved = string.Join("\n", names);
            if (SmartSnippetsEnabled.IsChecked == true && (approved != data.ApprovedSnippetNames || !Preferences.Load().SmartSnippets))
            {
                if (names.Length == 0) { IvyDialog.Show("Add a snippet before enabling matching by meaning.", "Ivy Say"); return; }
                if (IvyDialog.Show("These snippet names will be sent to Groq as descriptions when matching is enabled:\n\n" + approved + "\n\nCheck that none contain secrets or sensitive details. Snippet contents stay on this device. Approve sharing these names?", "Ivy Say", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            }
            data.ApprovedSnippetNames = SmartSnippetsEnabled.IsChecked == true ? approved : "";
            PersonalizationStore.Save(data);
            var preferences = SafeLoadPreferences();
            preferences.UsePersonalization = UsePersonalization.IsChecked == true;
            preferences.LearnCorrections = LearnCorrections.IsChecked == true;
            preferences.LearnAppStyles = LearnAppStyles.IsChecked == true;
            preferences.UseSnippets = UseSnippets.IsChecked == true;
            preferences.SmartSnippets = SmartSnippetsEnabled.IsChecked == true;
            preferences.Save();
            wordsDirty = false;
            WordsSaveButton.Visibility = Visibility.Collapsed;
            WordsSaveState.Text = "Saved. It applies from your next dictation.";
            FillWords(preferences);
            OptionsChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (ArgumentException ex) { IvyDialog.Show(ex.Message, "Ivy Say"); }
        catch { IvyDialog.Show("Could not securely save your words.", "Ivy Say"); }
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
        if (WordsTabs.SelectedContent is UIElement content && e.Source == WordsTabs) { Lively.Panel(content); }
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

    private long? lastGardenWords;
    private void FillVine(Preferences preferences, DateTime now)
    {
        var (words, streak) = SproutHistory.Default.Read(now);
        var weekly = UsageStatistics.Default.WordsThisWeek(now);
        long thisWeek = weekly.Aggregate(0L, (total, value) => total + value);
        GardenWords.Text = WordCount.Number(words);
        GardenWeek.Text = WordCount.Number(thisWeek);
        GardenStreak.Text = streak.ToString(CultureInfo.CurrentCulture);
        GardenBreezeLayer.SetWords(words);
        GardenMessage.Text = !preferences.ShowVine ? "Garden artwork is turned off in Settings." : words == 0 ? "Your garden starts here." : "Your garden is growing.";
        GardenProgress.Visibility = preferences.ShowVine ? Visibility.Visible : Visibility.Collapsed;
        if (lastGardenWords != words)
        {
            Lively.Progress(GardenProgressScale, GardenGrowth.Progress(words), lastGardenWords.HasValue && currentPage == 3 && IsVisible && preferences.ShowVine);
            lastGardenWords = words;
        }
        var next = GardenGrowth.Next(words);
        GardenNext.Text = !preferences.ShowVine ? "" : next is { } milestone
            ? $"{WordCount.Number(milestone.Words - words)} more words until {milestone.Label}."
            : "Your garden is in full bloom.";
    }

    // ---------- History ----------

    private void FillHistory(Preferences preferences)
    {
        SetRetentionChip(preferences.HistoryDays);
        HistoryAudio.IsChecked = preferences.HistoryAudioEnabled;
        HistoryAudio.IsEnabled = preferences.HistoryEnabled;
        HistoryToggle.Content = preferences.HistoryEnabled ? "Turn history off" : "Turn history on";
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
        int load = ++historyLoadVersion;
        StopHistoryPlayback();
        HistoryRows.Children.Clear();
        historyPlayButtons.Clear();
        historyFirstAction = null;
        bool focus = historyFocusPending;
        historyFocusPending = false;
        try
        {
            var preferences = SafeLoadPreferences();
            FillHistory(preferences);
            SetLiveStatus(HistoryStatus, "");
            if (!preferences.HistoryEnabled)
            {
                HistoryListCard.Visibility = Visibility.Collapsed;
                HistoryEmpty.Text = "History is off. New dictations are not saved here. Existing entries stay until you delete them.";
                if (focus) FocusHistory();
                return;
            }
            var entries = await DictationHistory.ListAsync(preferences.HistoryDays);
            if (load != historyLoadVersion || !IsLoaded) return;
            HistoryEmpty.Text = entries.Count == 0 ? "Nothing saved yet. Your next dictation appears here." : "";
            HistoryListCard.Visibility = entries.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            bool firstGroup = true;
            foreach (var group in entries.Take(100).GroupBy(e => e.CreatedUtc.ToLocalTime().Date).OrderByDescending(g => g.Key))
            {
                HistoryRows.Children.Add(HistoryDayHeader(group.Key, group.Count(), firstGroup));
                firstGroup = false;
                foreach (var entry in group.OrderByDescending(e => e.CreatedUtc)) HistoryRows.Children.Add(HistoryRow(entry));
            }
            if (focus) FocusHistory();
        }
        catch (Exception)
        {
            HistoryListCard.Visibility = Visibility.Collapsed;
            HistoryEmpty.Text = "Couldn't read your history. You can delete it and start again.";
            if (focus) FocusHistory();
        }
    }

    // A small day divider inside the one grouped list. It turns a flat log into a timeline and
    // answers the question the timestamp alone cannot: was this today, or last week?
    private Border HistoryDayHeader(DateTime day, int count, bool first)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var label = new TextBlock { Text = HistoryDayLabel(day), Style = (Style)FindResource("RowLabel") };
        var total = new TextBlock
        {
            Text = count == 1 ? "1 dictation" : $"{count} dictations",
            Style = (Style)FindResource("HintText"),
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        Grid.SetColumn(total, 1);
        grid.Children.Add(label); grid.Children.Add(total);
        return new Border
        {
            Background = (Brush)FindResource("secondary"),
            BorderBrush = (Brush)FindResource("border"),
            BorderThickness = new Thickness(0, 0, 0, 1),
            CornerRadius = first ? new CornerRadius(12, 12, 0, 0) : new CornerRadius(0),
            Padding = new Thickness(16, 8, 16, 8),
            Child = grid,
        };
    }

    private static string HistoryDayLabel(DateTime day)
    {
        DateTime today = DateTime.Today;
        if (day.Date == today) return "Today";
        if (day.Date == today.AddDays(-1)) return "Yesterday";
        return day.Year == today.Year
            ? day.ToString("dddd, d MMMM", CultureInfo.CurrentCulture)
            : day.ToString("d MMMM yyyy", CultureInfo.CurrentCulture);
    }

    // One entry: time, the app it was typed into, the text, and play/copy/delete. When the raw
    // transcript differs from what was typed, the pair is shown once in a quiet well instead of
    // repeating the result in the header.
    internal Border HistoryRow(HistoryEntry entry)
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
        var app = new Border { Style = (Style)FindResource("Chip"), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        app.Child = new TextBlock { Text = AppLabels.For(entry.App) ?? "Ivy Say", Style = (Style)FindResource("ChipText") };
        bool changed = !string.IsNullOrWhiteSpace(entry.Raw) && entry.Raw != entry.Result;
        var text = new TextBlock
        {
            Text = entry.Result,
            Style = (Style)FindResource("Body"),
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.NoWrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Visibility = changed ? Visibility.Collapsed : Visibility.Visible,
        };
        TextDirection.Apply(text, entry.Result);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };

        Button? play = null;
        if (entry.HasAudio)
        {
            var playButton = new Button { Content = "▶", Style = (Style)FindResource("IconButton"), ToolTip = "Play audio" };
            AutomationProperties.SetName(playButton, "Play audio");
            playButton.Click += async (_, _) => await ToggleHistoryPlayback(entry, playButton);
            historyPlayButtons[entry.Id] = playButton;
            play = playButton;
            actions.Children.Add(playButton);
        }

        var copy = new Button { Content = "⧉", Style = (Style)FindResource("IconButton"), ToolTip = "Copy text" };
        AutomationProperties.SetName(copy, "Copy text");
        copy.Click += (_, _) =>
        {
            try { Clipboard.SetText(entry.Result); SetLiveStatus(HistoryStatus, "Copied. Paste it where you need it."); }
            catch (Exception) { SetLiveStatus(HistoryStatus, "The clipboard is busy. Try Copy again, or select the text and press Ctrl+C."); }
        };
        var delete = new Button { Content = "🗑", Style = (Style)FindResource("IconButton"), ToolTip = "Delete this entry" };
        AutomationProperties.SetName(delete, "Delete this dictation");
        delete.Click += async (_, _) => await DeleteHistoryEntry(entry.Id);
        actions.Children.Add(copy); actions.Children.Add(delete);
        Grid.SetColumn(app, 1); Grid.SetColumn(text, 2); Grid.SetColumn(actions, 3);
        top.Children.Add(time); top.Children.Add(app); top.Children.Add(text); top.Children.Add(actions);
        content.Children.Add(top);
        historyFirstAction ??= (Button?)play ?? copy;

        if (changed)
        {
            var pair = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            pair.ColumnDefinitions.Add(new ColumnDefinition());
            pair.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            pair.ColumnDefinitions.Add(new ColumnDefinition());
            var raw = new StackPanel();
            raw.Children.Add(new TextBlock { Text = "Heard", Style = (Style)FindResource("FieldLabel"), Margin = new Thickness(0, 0, 0, 4) });
            var rawText = new TextBlock { Text = entry.Raw, Style = (Style)FindResource("Mono") };
            TextDirection.Apply(rawText, entry.Raw);
            raw.Children.Add(rawText);
            var cleaned = new StackPanel { Margin = new Thickness(16, 0, 0, 0) };
            cleaned.Children.Add(new TextBlock { Text = "Typed", Style = (Style)FindResource("FieldLabel"), Foreground = (Brush)FindResource("leaf"), Margin = new Thickness(0, 0, 0, 4) });
            var cleanedText = new TextBlock { Text = entry.Result, Style = (Style)FindResource("Body") };
            TextDirection.Apply(cleanedText, entry.Result);
            cleaned.Children.Add(cleanedText);
            var divider = new Rectangle { Width = 1, Fill = (Brush)FindResource("border"), Margin = new Thickness(0, 2, 0, 2) };
            Grid.SetColumn(cleaned, 2); Grid.SetColumn(divider, 1);
            pair.Children.Add(raw); pair.Children.Add(divider); pair.Children.Add(cleaned);
            content.Children.Add(new Border { Style = (Style)FindResource("Well"), Margin = new Thickness(0, 8, 0, 0), Padding = new Thickness(14), Child = pair });
        }

        string audioExplanation = HistoryEntry.AudioExplanation(entry);
        if (audioExplanation.Length > 0)
        {
            var note = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            note.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            note.ColumnDefinitions.Add(new ColumnDefinition());
            var icon = new TextBlock { Text = "♪", Foreground = (Brush)FindResource("leaf"), FontSize = 12, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Top };
            var explanation = new TextBlock { Text = audioExplanation, Style = (Style)FindResource("HintText"), Margin = new Thickness(0), VerticalAlignment = VerticalAlignment.Top };
            Grid.SetColumn(explanation, 1);
            note.Children.Add(icon); note.Children.Add(explanation);
            content.Children.Add(note);
        }
        return new Border { Style = (Style)FindResource("Row"), Child = content };
    }

    private void FocusHistory()
    {
        if (!IsVisible || currentPage != HistoryIndex) return;
        if (historyFirstAction is { IsEnabled: true } first) { first.Focus(); return; }
        if (HistoryToggle.IsVisible) HistoryToggle.Focus();
        else HistoryHeading.Focus();
    }

    private async Task ToggleHistoryPlayback(HistoryEntry entry, Button button)
    {
        if (historyPlayingId == entry.Id) { StopHistoryPlayback(); SetLiveStatus(HistoryStatus, "Audio stopped."); return; }
        StopHistoryPlayback();
        int version = historyPlaybackVersion;
        button.IsEnabled = false;
        try
        {
            var item = await DictationHistory.GetAsync(entry.Id);
            if (!IsLoaded || currentPage != HistoryIndex || version != historyPlaybackVersion || item.Audio == null)
            {
                if (item.Audio != null) CryptographicOperations.ZeroMemory(item.Audio);
                return;
            }
            historyAudio = item.Audio;
            historyPlayingId = entry.Id;
            historyReader = new WaveFileReader(new MemoryStream(historyAudio, writable: false));
            historyPlayer = new WaveOutEvent();
            historyPlayer.Init(historyReader);
            historyPlayer.Play();
            SetLiveStatus(HistoryStatus, "Playing audio from this PC. Nothing is uploaded.");
        }
        catch
        {
            StopHistoryPlayback();
            SetLiveStatus(HistoryStatus, "Couldn't play that audio.");
        }
        finally
        {
            button.IsEnabled = true;
            UpdateHistoryPlayButtons();
        }
    }

    private void StopHistoryPlayback()
    {
        historyPlaybackVersion++;
        historyPlayer?.Stop();
        historyPlayer?.Dispose();
        historyPlayer = null;
        historyReader?.Dispose();
        historyReader = null;
        if (historyAudio != null) CryptographicOperations.ZeroMemory(historyAudio);
        historyAudio = null;
        historyPlayingId = null;
        UpdateHistoryPlayButtons();
    }

    private void UpdateHistoryPlayButtons()
    {
        foreach (var (id, button) in historyPlayButtons)
        {
            bool playing = historyPlayingId == id;
            button.Content = playing ? "■" : "▶";
            button.ToolTip = playing ? "Stop audio" : "Play audio";
            AutomationProperties.SetName(button, playing ? "Stop audio" : "Play audio");
        }
    }

    private async Task DeleteHistoryEntry(Guid id)
    {
        if (IvyDialog.Show("Delete this dictation and its audio?", "Ivy Say", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        StopHistoryPlayback();
        historyFocusPending = true;
        try { await DictationHistory.DeleteAsync(id); await LoadHistoryAsync(); }
        catch (Exception) { IvyDialog.Show("Could not delete this entry.", "Ivy Say"); }
    }

    private async void DeleteAllHistory(object sender, RoutedEventArgs e)
    {
        if (IvyDialog.Show("Delete every saved dictation and all audio?", "Ivy Say", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        StopHistoryPlayback();
        historyFocusPending = true;
        try { await DictationHistory.ClearAsync(); await LoadHistoryAsync(); }
        catch (Exception) { IvyDialog.Show("Couldn't delete your history.", "Ivy Say"); }
    }

    private async void DeleteAllAudio(object sender, RoutedEventArgs e)
    {
        if (IvyDialog.Show("Delete all saved audio but keep the text?", "Ivy Say", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        StopHistoryPlayback();
        historyFocusPending = true;
        try { await DictationHistory.ClearAudioAsync(); await LoadHistoryAsync(); }
        catch (Exception) { IvyDialog.Show("Couldn't delete all audio. Some may still be there.", "Ivy Say"); }
    }

    private void EnableHistory(object sender, RoutedEventArgs e)
    {
        StopHistoryPlayback();
        bool turningOn = false;
        try
        {
            var preferences = Preferences.Load();
            turningOn = !preferences.HistoryEnabled;
            if (turningOn && IvyDialog.Show("Save your dictations privately on this PC? You can delete them later.", "Ivy Say · History", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;
            preferences.HistoryEnabled = turningOn;
            if (!turningOn) preferences.HistoryAudioEnabled = false;
            preferences.Save();
        }
        catch (Exception) { }
        if (turningOn) historyFocusPending = true;
        _ = LoadHistoryAsync();
    }

    private void ToggleHistoryAudio(object sender, RoutedEventArgs e)
    {
        bool wantAudio = HistoryAudio.IsChecked == true;
        if (wantAudio && IvyDialog.Show("Also keep the audio, privately on this device?", "Ivy Say · Audio history", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            HistoryAudio.IsChecked = false;
            return;
        }
        try
        {
            var preferences = Preferences.Load();
            preferences.HistoryAudioEnabled = wantAudio && preferences.HistoryEnabled;
            preferences.Save();
        }
        catch (Exception) { }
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

    private void DeletePersonalization(object sender, RoutedEventArgs e)
    {
        if (IvyDialog.Show("Delete all your saved words, rules and snippets from this device?", "Ivy Say", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try
        {
            PersonalizationStore.Delete();
            var preferences = SafeLoadPreferences();
            preferences.UsePersonalization = false;
            preferences.LearnCorrections = false;
            preferences.LearnAppStyles = false;
            preferences.UseSnippets = false;
            preferences.SmartSnippets = false;
            preferences.Save();
            wordsDirty = false;
            WordsSaveButton.Visibility = Visibility.Collapsed;
            WordsSaveState.Text = "Deleted. Nothing learned is left on this device.";
            FillWords(preferences);
            OptionsChanged?.Invoke(this, EventArgs.Empty);
        }
        catch { IvyDialog.Show("Couldn't delete your saved words. Nothing else changed.", "Ivy Say"); }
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
        if (onboarding)
        {
            editingOnboardingKey = true;
            RefreshStatus();
            OnboardingKey.BringIntoView();
            OnboardingKey.Focus();
            return;
        }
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
        // Saving a key does not change a working local-only choice. The one exception is a local
        // mode with no engine for this language: that route cannot start, so a key is the only
        // way forward and the mode has to allow the cloud it was just given.
        RepairDeadLocalMode();
        editingHomeKey = false;
        lastHomeKeyExists = true;
        homeKeyMessage = "Key saved securely. It has not been checked with Groq.";
        RefreshStatus();
        FocusPractice();
    }

    private static void RepairDeadLocalMode()
    {
        try
        {
            var preferences = Preferences.Load();
            if (TranscriptionModes.Normalize(preferences.TranscriptionMode) != TranscriptionModes.Local
                || LocalSpeechModels.CanHandle(preferences.Language)) return;
            preferences.TranscriptionMode = TranscriptionModes.Auto;
            preferences.Save();
        }
        catch { }
    }

    private void ChangeOnboardingKey(object sender, RoutedEventArgs e)
    {
        editingOnboardingKey = true;
        RefreshStatus();
        OnboardingKey.BringIntoView();
        OnboardingKey.Focus();
    }

    private void OnboardingKeyKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { SaveOnboardingKey(sender, e); e.Handled = true; }
    }

    private void SaveOnboardingKey(object sender, RoutedEventArgs e)
    {
        string key = OnboardingKey.Password.Trim();
        if (!key.StartsWith("gsk_", StringComparison.Ordinal) || key.Length < 10 || key.Length > 512 || key.Any(char.IsWhiteSpace) || key.Any(char.IsControl))
        {
            SetLiveStatus(OnboardingKeyStatus, "Enter a Groq key starting with gsk_, without spaces.");
            OnboardingKey.Focus();
            return;
        }
        try { KeyStore.Save(key); }
        catch
        {
            SetLiveStatus(OnboardingKeyStatus, "Couldn't save the key for this Windows account. Try again.");
            OnboardingKey.Focus();
            return;
        }
        OnboardingKey.Clear();
        Diagnostics.Record(DiagnosticKind.KeySaved, DiagnosticStage.Setup);
        RepairDeadLocalMode();
        lastHomeKeyExists = true;
        homeKeyMessage = "Key saved securely. It has not been checked with Groq.";
        editingOnboardingKey = false;
        RefreshStatus();
        FocusPractice();
    }

    private TextBox PracticeTarget => onboarding ? OnboardingPractice : PracticeText;

    internal void FocusPractice()
    {
        PracticeTarget.BringIntoView();
        PracticeTarget.Focus();
    }
    internal bool IsPracticeFocused => currentPage == 0 && IsVisible && PracticeTarget.IsKeyboardFocusWithin;
    internal void InsertPracticeText(string text)
    {
        // Never redirect into some other window if the practice view disappears mid-recording.
        if (!IsLoaded || !IsVisible) throw new InvalidOperationException("The practice window is no longer open.");
        TextBox target = PracticeTarget;
        TextDirection.Apply(target, text);
        target.SelectedText = text;
        target.CaretIndex = target.SelectionStart;
        if (onboarding)
        {
            onboardingPracticeComplete = true;
            RefreshStatus();
            OnboardingFinish.BringIntoView();
        }
    }

    private static bool SetupReady(Preferences preferences) => TranscriptionSetup.IsReady(preferences, KeyStore.Exists);

    private void UseOfflineSpeech(object sender, RoutedEventArgs e)
    {
        try
        {
            var preferences = Preferences.Load();
            if (!LocalSpeechModels.CanHandle(preferences.Language))
            {
                SetLiveStatus(OnboardingKeyStatus, "No offline speech engine is installed for this language. Add one in Windows settings, or use a Groq key.");
                return;
            }
            preferences.TranscriptionMode = TranscriptionModes.Local;
            preferences.Save();
            editingOnboardingKey = false;
            Diagnostics.Record(DiagnosticKind.EngineChanged, DiagnosticStage.Setup, model: DiagnosticModel.WindowsSpeech);
            RefreshStatus();
            FocusPractice();
        }
        catch { SetLiveStatus(OnboardingKeyStatus, "Couldn't save the offline choice. Try again."); }
    }

    private void StartDictation(object sender, RoutedEventArgs e)
    {
        if (onboarding && !SetupReady(Preferences.Load())) { FocusKey(); return; }
        if (onboarding && onboardingPracticeComplete) return;
        DictationRequested?.Invoke(this, CurrentState == PillState.Listening ? "stop" : "start");
    }
    private void RecoverLast(object sender, RoutedEventArgs e) => RecoveryRequested?.Invoke(this, EventArgs.Empty);
    private void CloseGarden(object sender, RoutedEventArgs e) => Close();

    // Settings is where a binding, a language or a microphone is changed, so every one of these
    // opens it on the page that owns the answer instead of duplicating the control here.
    private void OpenStartSettings(object sender, RoutedEventArgs e) => OpenSettings("start");
    private void OpenStartupSettings(object sender, RoutedEventArgs e) => OpenSettings("start");
    private void OpenNotesFromSettings(object sender, RoutedEventArgs e) => OpenSettings("extras");
    private void OpenNotesForSnippets(object sender, RoutedEventArgs e)
    {
        if (OpenNotesForSnippetsRequested == null) { IvyDialog.Show("Open Notes to turn a note into a saved phrase.", "Ivy Say"); return; }
        OpenNotesForSnippetsRequested();
    }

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
            // Escape leaves History or Settings for Home. Only on Home does it close the app.
            // Focus goes back to the nav row that opened the page, so a keyboard user is not
            // dropped at the top of the window.
            if (currentPage == HistoryIndex) { ShowPage(0); NavHistory.Focus(); }
            else if (currentPage == SettingsIndex) { ShowPage(0); NavSettings.Focus(); }
            else Close();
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
    internal Action? OpenNotesForSnippetsRequested { get; set; }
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
