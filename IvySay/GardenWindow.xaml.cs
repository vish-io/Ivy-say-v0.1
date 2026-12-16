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
    private bool actionBusy, actionListening;
    private string? editingCorrection;
    private readonly Dictionary<FrameworkElement, object?> wordBaseline = new();
    private bool loadingWordDraft;
    private bool wordsReadable;
    private bool loadingCreatures;

    public GardenWindow()
    {
        InitializeComponent();
        foreach (var field in WordFields)
        {
            if (field is TextBox text) text.TextChanged += (_, _) => WordDraftChanged();
            if (field is CheckBox check) { check.Checked += (_, _) => WordDraftChanged(); check.Unchecked += (_, _) => WordDraftChanged(); }
        }
        LearningFeedback.Changed += UpdateLearningStatus;
        Closing += (_, e) =>
        {
            if (WordDraftDirty && IvyDialog.Show("Discard unsaved changes to your words?", "Ivy Say", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) e.Cancel = true;
        };
        ShowPage(0);
        Loaded += (_, _) =>
        {
            RefreshGarden();
            // Reaching the window is a deliberate act, so this is one of the two places allowed to
            // take focus. The pages themselves never do.
            Activate();
        };
        foreach (var button in NavButtons) Lively.MakeTactile(button);
        PreviewKeyDown += OnPreviewKey;
        Closed += (_, _) => { HideActionApproval(); LearningFeedback.Changed -= UpdateLearningStatus; settingsPage = null; };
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
        loadingCreatures = true;
        ActionsCreature.IsChecked = preferences.IvyActionsEnabled;
        ActionsSetup.Visibility = preferences.IvyActionsEnabled ? Visibility.Collapsed : Visibility.Visible;
        ActionsListen.Visibility = preferences.IvyActionsEnabled ? Visibility.Visible : Visibility.Collapsed;
        ActionsListen.IsEnabled = preferences.IvyActionsEnabled && (!actionBusy || actionListening);
        ActionsOff.Visibility = preferences.IvyActionsEnabled ? Visibility.Visible : Visibility.Collapsed;
        WakeStatus.Visibility = preferences.IvyActionsEnabled ? Visibility.Visible : Visibility.Collapsed;
        if (!preferences.IvyActionsEnabled) { ActionsStatus.Text = "Turn on Actions to get started."; ActionsStop.Visibility = Visibility.Collapsed; }
        else if (ActionsStatus.Text == "Turn on Actions to get started.") ActionsStatus.Text = "Ready. Say Hey Ivy, or speak an action.";
        VoiceCreature.IsChecked = preferences.IvyVoiceEnabled;
        InteractionCreature.IsChecked = preferences.IvyVoiceInteractions;
        HoverCreature.IsChecked = preferences.IvyVoiceHover;
        QuietCreature.IsChecked = preferences.IvyVoiceQuiet;
        IdleCreature.IsChecked = preferences.IvyVoiceIdle;
        VineCreature.IsChecked = preferences.ShowVine;
        VoiceVolume.Value = preferences.IvyVoiceVolume;
        loadingCreatures = false;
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

    private void CreatureChanged(object sender, RoutedEventArgs e)
    {
        if (loadingCreatures || sender is not System.Windows.Controls.Primitives.ToggleButton creature || creature.Tag is not string tag) return;
        if (!Preferences.TryLoad(out var p)) { RefreshGarden(); return; }
        bool on = creature.IsChecked == true;
        if (tag == "actions")
        {
            if (on)
            {
                var setup = new ActionSetupDialog(this);
                if (setup.ShowDialog() != true) { RefreshGarden(); return; }
                p.IvyActionsEnabled = true; p.IvyWakeEnabled = true; p.IvyActionsLocalSpeech = setup.LocalSpeech;
                p.IvyDesktopCaptureConsent = setup.CaptureConsent;
                p.IvyDesktopGoogleConsent = setup.ShareConsent;
                p.IvyDecisionRoutingConsent = setup.RoutingConsent;
                p.IvyDecisionsOnly = setup.DecisionsOnly;
                p.IvyGenerativePlanningConsent = setup.GenerativeConsent;
                p.IvyVisualCrossAppConsent = setup.CrossAppConsent;
                p.IvyTaskbarCandidateConsent = setup.CandidateConsent;
                p.IvyControlCandidateConsent = setup.ControlCandidateConsent;
                p.IvyControlConsent = setup.ControlConsent; p.IvyVisualControlConsent = setup.VisualConsent; p.IvyVisualSequenceConsent = setup.VisualConsent; p.IvyVisualInputConsent = setup.VisualConsent; p.IvyTypingConsent = true;
            }
            else
            {
                p.IvyActionsEnabled = false; p.IvyWakeEnabled = false; p.IvyActionsLocalSpeech = false;
                p.IvyDesktopCaptureConsent = false; p.IvyDesktopGoogleConsent = false; p.IvyDecisionRoutingConsent = false; p.IvyDecisionsOnly = false; p.IvyGenerativePlanningConsent = false; p.IvyTaskbarCandidateConsent = false; p.IvyControlCandidateConsent = false; p.IvyControlConsent = false; p.IvyVisualControlConsent = false; p.IvyVisualSequenceConsent = false; p.IvyVisualCrossAppConsent = false; p.IvyVisualInputConsent = false; p.IvyTypingConsent = false;
            }
        }
        else switch (tag) { case "voice": p.IvyVoiceEnabled = on; break; case "interaction": p.IvyVoiceInteractions = on; break; case "hover": p.IvyVoiceHover = on; break; case "idle": p.IvyVoiceIdle = on; break; case "quiet": p.IvyVoiceQuiet = on; break; case "vine": p.ShowVine = on; break; }
        try { p.Save(); if (tag != "vine") IvyVoice.Stop(); if ((tag == "actions" || tag == "screen" || tag == "google") && !on) ActionStopRequested?.Invoke(this, EventArgs.Empty); if (tag == "wake" || tag == "actions") WakeSettingsChanged?.Invoke(this, EventArgs.Empty); RefreshGarden(); }
        catch { RefreshGarden(); IvyDialog.Show("Could not save your Garden choice.", "Ivy Say"); }
    }
    private void SetupActions(object sender, RoutedEventArgs e)
    {
        ActionsCreature.IsChecked = true;
        CreatureChanged(ActionsCreature, e);
    }
    private void DisableActions(object sender, RoutedEventArgs e)
    {
        ActionsCreature.IsChecked = false;
        CreatureChanged(ActionsCreature, e);
    }
    internal void SetActionBusy(bool busy)
    {
        actionBusy = busy;
        if (!busy) actionListening = false;
        bool enabled = SafeLoadPreferences().IvyActionsEnabled;
        ActionsStop.Visibility = busy && enabled ? Visibility.Visible : Visibility.Collapsed;
        ActionsListen.IsEnabled = enabled && (!busy || actionListening);
    }
    private void VoiceVolumeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (loadingCreatures || !IsLoaded || !Preferences.TryLoad(out var p)) return;
        p.IvyVoiceVolume = (int)Math.Round(e.NewValue);
        try { p.Save(); } catch { /* The previous setting remains in place. */ }
    }
    internal void ShowActionRoadmap(IReadOnlyList<string>? steps)
    {
        ActionsRoadmap.Text = steps is { Count: > 0 } ? "Tentative roadmap (steps may change):\n" + string.Join("\n", steps.Select((step, index) => $"{index + 1}. {step}")) : "";
        ActionsRoadmap.Visibility = steps is { Count: > 0 } ? Visibility.Visible : Visibility.Collapsed;
    }
    internal void ShowVisualPreview(byte[]? png)
    {
        if (png == null) { VisualPreview.Source = null; VisualPreview.Visibility = Visibility.Collapsed; return; }
        var image = new BitmapImage(); image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = new MemoryStream(png); image.EndInit(); image.Freeze();
        VisualPreview.Source = image; VisualPreview.Visibility = Visibility.Visible;
    }
    private TaskCompletionSource<bool>? actionApproval;
    internal Task<bool> ShowActionApproval()
    {
        actionApproval?.TrySetResult(false);
        actionApproval = new(TaskCreationOptions.RunContinuationsAsynchronously);
        ActionApproval.Visibility = Visibility.Visible;
        return actionApproval.Task;
    }
    internal void HideActionApproval()
    {
        ActionApproval.Visibility = Visibility.Collapsed;
        actionApproval?.TrySetResult(false);
        actionApproval = null;
    }
    private void ApproveAction(object sender, RoutedEventArgs e) => actionApproval?.TrySetResult(true);
    private void DenyAction(object sender, RoutedEventArgs e) => actionApproval?.TrySetResult(false);
    internal void SetWakeStatus(string status) => WakeStatus.Text = status;
    internal event EventHandler? WakeSettingsChanged;
    private void ShowActionLatency(object sender, RoutedEventArgs e) => ActionLatencyRequested?.Invoke(this, EventArgs.Empty);
    internal event EventHandler? ActionLatencyRequested;
    private void StartAction(object sender, RoutedEventArgs e) => ActionRequested?.Invoke(this, EventArgs.Empty);
    private void StopAction(object sender, RoutedEventArgs e) => ActionStopRequested?.Invoke(this, EventArgs.Empty);
    internal void SetActionStatus(string status, bool listening = false)
    {
        ActionsStatus.Text = status;
        actionListening = listening;
        ActionsListen.IsEnabled = SafeLoadPreferences().IvyActionsEnabled && (!actionBusy || listening);
        ActionsListen.Content = listening ? "Finish speaking" : "Speak an action";
    }
    internal event EventHandler? ActionRequested;
    internal event EventHandler? ActionStopRequested;
    private void PreviewVoice(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string name } && Enum.TryParse<IvyMood>(name, out var mood)) IvyVoice.Play(mood, preview: true);
    }

    // Status updates must not rebuild editable correction rows or overwrite an unfinished draft.
    internal void RefreshStatus() => FillHome(SafeLoadPreferences(), DateTime.Now);

    // ---------- Home ----------

    private void FillHome(Preferences preferences, DateTime now)
    {
        bool listening = CurrentState == PillState.Listening;
        bool working = CurrentState == PillState.Working;
        StatusLine.Text = LastProblem is { Length: > 0 } problem ? "Needs you. " + problem
            : listening ? "Listening. Speak normally."
            : working ? "Working. Tidying what you said."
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
            if (!Preferences.TryLoad(out preferences)) throw new InvalidOperationException("Preferences unavailable.");
            var data = PersonalizationStore.Load();
            corrections = data.Corrections ?? "";
            loadingWordDraft = true;
            SyncWordField(Vocabulary, data.Vocabulary);
            SyncWordField(LearnedWords, data.LearnedWords);
            SyncWordField(Snippets, data.Snippets);
            SyncWordField(UsePersonalization, preferences.UsePersonalization);
            SyncWordField(LearnCorrections, preferences.LearnCorrections);
            SyncWordField(LearnAppStyles, preferences.LearnAppStyles);
            SyncWordField(UseSnippets, preferences.UseSnippets);
            SyncWordField(SmartSnippetsEnabled, preferences.SmartSnippets);
            wordsReadable = true;
            RefreshAppStyles(data);
        }
        catch (Exception) { wordsReadable = false; SetWordsSaveStatus("Could not read your saved words. Nothing was changed."); }
        finally { loadingWordDraft = false; }
        UpdateLearningStatus();
        UpdateWordButtons();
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

    private FrameworkElement[] WordFields => new FrameworkElement[] { Vocabulary, LearnedWords, Snippets, UsePersonalization, LearnCorrections, LearnAppStyles, UseSnippets, SmartSnippetsEnabled };
    private static object? WordValue(FrameworkElement field) => field switch
    {
        TextBox text => text.Text,
        CheckBox check => check.IsChecked == true,
        _ => null
    };
    private bool Changed(FrameworkElement field) => wordBaseline.TryGetValue(field, out var original) && !Equals(original, WordValue(field));
    private bool WordDraftDirty => WordFields.Any(Changed);
    private void SyncWordField(FrameworkElement field, object value)
    {
        if (Changed(field)) return; // Never replace an unfinished draft with a refresh.
        if (field is TextBox text) text.Text = (string)value;
        else if (field is CheckBox check) check.IsChecked = (bool)value;
        wordBaseline[field] = value;
    }
    private void WordDraftChanged()
    {
        if (loadingWordDraft || wordBaseline.Count == 0) return;
        SetWordsSaveStatus(WordDraftDirty ? "Unsaved changes." : "");
        UpdateWordButtons();
    }
    private void SetWordsSaveStatus(string message) { WordsSaveStatus.Text = message; PhrasesSaveStatus.Text = message; }
    private void UpdateWordButtons() { SaveWordsButton.IsEnabled = wordsReadable && WordDraftDirty; SavePhrasesButton.IsEnabled = wordsReadable && WordDraftDirty; }
    private void UpdateLearningStatus()
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(UpdateLearningStatus)); return; }
        LearningStatus.Text = LearningFeedback.Message;
        if (!wordsReadable) return;
        try
        {
            var data = PersonalizationStore.Load();
            loadingWordDraft = true;
            SyncWordField(LearnedWords, data.LearnedWords);
        }
        catch { /* Keep the draft intact; the next refresh will report read failures. */ }
        finally { loadingWordDraft = false; }
        UpdateWordButtons();
    }
    private void DiscardWords(object sender, RoutedEventArgs e)
    {
        wordBaseline.Clear();
        SetWordsSaveStatus("");
        FillWords(SafeLoadPreferences());
    }
    private void SaveWords(object sender, RoutedEventArgs e)
    {
        if (!wordsReadable) { SetWordsSaveStatus("Could not read your saved words. Nothing was changed."); return; }
        try
        {
            var data = PersonalizationStore.Load();
            if (!Preferences.TryLoad(out var prefs)) throw new InvalidOperationException("Preferences unavailable.");
            // Reject only edited fields that changed elsewhere. Unedited fields always keep the
            // latest saved value, including a candidate learned while the draft was open.
            var latest = new Dictionary<FrameworkElement, object> {
                [Vocabulary] = data.Vocabulary, [LearnedWords] = data.LearnedWords, [Snippets] = data.Snippets,
                [UsePersonalization] = prefs.UsePersonalization, [LearnCorrections] = prefs.LearnCorrections,
                [LearnAppStyles] = prefs.LearnAppStyles, [UseSnippets] = prefs.UseSnippets, [SmartSnippetsEnabled] = prefs.SmartSnippets };
            foreach (var field in WordFields)
                if (Changed(field) && !Equals(wordBaseline[field], latest[field]) && !Equals(WordValue(field), latest[field]))
                { SetWordsSaveStatus("These words changed elsewhere. Discard and reload before editing again."); return; }
            if (Changed(Vocabulary)) data.Vocabulary = Vocabulary.Text.Trim();
            if (Changed(LearnedWords)) data.LearnedWords = LearnedWords.Text.Trim();
            if (Changed(Snippets)) data.Snippets = Snippets.Text.Trim();
            bool smart = Changed(SmartSnippetsEnabled) ? SmartSnippetsEnabled.IsChecked == true : prefs.SmartSnippets;
            var names = SnippetRules.Parse(data.Snippets).Entries.Select(x => x.Key).ToArray();
            string approved = string.Join("\n", names);
            if (smart && (approved != data.ApprovedSnippetNames || !prefs.SmartSnippets))
            {
                if (names.Length == 0) { SetWordsSaveStatus("Add a phrase before enabling matching by meaning."); return; }
                if (IvyDialog.Show("These phrase names will be sent to Groq for matching:\n\n" + approved + "\n\nCheck that none are sensitive. Approve sharing these names?", "Ivy Say", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            }
            data.ApprovedSnippetNames = smart ? approved : "";
            if (Changed(UsePersonalization)) prefs.UsePersonalization = UsePersonalization.IsChecked == true;
            if (Changed(LearnCorrections)) prefs.LearnCorrections = LearnCorrections.IsChecked == true;
            if (Changed(LearnAppStyles)) prefs.LearnAppStyles = LearnAppStyles.IsChecked == true;
            if (Changed(UseSnippets)) prefs.UseSnippets = UseSnippets.IsChecked == true;
            if (Changed(SmartSnippetsEnabled)) prefs.SmartSnippets = smart;
            PersonalizationStore.Save(data);
            prefs.Save();
            wordBaseline.Clear();
            FillWords(prefs);
            SetWordsSaveStatus("Saved. Changes apply to your next dictation.");
            OptionsChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (ArgumentException ex) { SetWordsSaveStatus(ex.Message); }
        catch { SetWordsSaveStatus("Could not save all changes. Check your settings and try again."); }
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

    internal bool IsPracticeTarget(object? element) => PageHome.Visibility == Visibility.Visible && ReferenceEquals(element, PracticeBox);

    private void StartDictation(object sender, RoutedEventArgs e)
    {
        PracticeBox.Focus();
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
