using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using NAudio.Wave;

namespace IvySay;
public partial class SettingsWindow : Window
{
    private bool personalizationReadable = true;
    private bool initialized;
    private bool settingsDirty, personalDirty;
    private string? editingHeard;
    private bool capturingShortcut;
    private ShortcutBinding selectedShortcut;
    internal Func<ShortcutBinding, string?>? ApplyShortcut { get; set; }
    internal Action<bool>? ShortcutCaptureChanged { get; set; }
    internal Func<bool>? CanCaptureShortcut { get; set; }
    private void CaptureShortcut(object sender, RoutedEventArgs e)
    {
        if (capturingShortcut) { EndCapture(); return; }
        if (CanCaptureShortcut?.Invoke() == false) { IvyDialog.Show("Finish this dictation before changing the shortcut.", "Ivy Say"); return; }
        capturingShortcut = true;
        ShortcutCaptureChanged?.Invoke(true);
        ShortcutCapture.Content = "Press shortcut… (click to cancel)";
        ShortcutCapture.Focus();
    }
    private void EndCapture()
    {
        if (!capturingShortcut) return;
        capturingShortcut = false;
        ShortcutCaptureChanged?.Invoke(false);
        ShortcutCapture.Content = ShortcutLabel(selectedShortcut);
    }
    private void ShortcutCaptureLostFocus(object sender, KeyboardFocusChangedEventArgs e) => EndCapture();
    private void ShortcutKeyDown(object sender, KeyEventArgs e)
    {
        if (!capturingShortcut) return;
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        int vk = KeyInterop.VirtualKeyFromKey(key);
        var mods = Keyboard.Modifiers;
        uint mask = ((mods & ModifierKeys.Alt) != 0 ? 1u : 0) | ((mods & ModifierKeys.Control) != 0 ? 2u : 0) | ((mods & ModifierKeys.Shift) != 0 ? 4u : 0) | ((mods & ModifierKeys.Windows) != 0 ? 8u : 0);
        var chosen = new ShortcutBinding(vk, mask, ShortcutMode.SelectedIndex == 1);
        if (!chosen.Valid) return;
        selectedShortcut = chosen;
        EndCapture();
        MarkDirty(this, new RoutedEventArgs(Selector.SelectionChangedEvent, ShortcutMode));
    }
    internal static string ShortcutLabel(ShortcutBinding binding)
    {
        var parts = new List<string>();
        if ((binding.Modifiers & 2) != 0) parts.Add("Ctrl");
        if ((binding.Modifiers & 8) != 0) parts.Add("Win");
        if ((binding.Modifiers & 1) != 0) parts.Add("Alt");
        if ((binding.Modifiers & 4) != 0) parts.Add("Shift");
        parts.Add(KeyInterop.KeyFromVirtualKey(binding.Key).ToString());
        return string.Join(" + ", parts);
    }
    public event EventHandler? PreferencesSaved;
    private int saveVersion;
    internal bool IsSecretEditor(TextBoxBase editor) => ReferenceEquals(editor, VisibleApiKey);
    // "Save" is easy to forget when the app has been quietly saving other things for years. A
    // change on a number or a switch applies itself a moment after the last edit; the bar says so,
    // and the button is still there for anybody who would rather press it. Words and corrections
    // stay manual: they are a deliberately separate store with their own delete.
    private readonly DispatcherTimer autoSave = new() { Interval = TimeSpan.FromMilliseconds(900) };
    // Switches whose save path raises a question. Autosaving them would pop a dialog under
    // somebody who is still deciding, so these wait for the Save button like any other
    // consequential change. Typed numbers wait too: they can be half-finished.
    private bool NeedsConfirmation(object source) => source is TextBox
        || ReferenceEquals(source, HistoryEnabled) || ReferenceEquals(source, HistoryAudioEnabled)
        || ReferenceEquals(source, ShareNearbyText) || ReferenceEquals(source, UseNearbyText)
        || ReferenceEquals(source, VoiceCommandsEnabled) || ReferenceEquals(source, VoiceCommandsAutoOpen)
        || ReferenceEquals(source, QuickNotesEnabled);
    private void ScheduleAutoSave()
    {
        if (!initialized) return;
        autoSave.Stop();
        autoSave.Tick -= AutoSaveElapsed;
        autoSave.Tick += AutoSaveElapsed;
        autoSave.Start();
    }
    private void AutoSaveElapsed(object? sender, EventArgs e)
    {
        autoSave.Stop();
        if (!settingsDirty || HasCorrectionDraft()) return;
        // Reuses the exact path a click on Save takes, so confirmations, validation and the
        // restart-a-shortcut behaviour cannot diverge between the two.
        SavePreferences(this, new RoutedEventArgs());
        if (!settingsDirty) SaveState.Text = "Saved";
    }
    private void MarkDirty(object sender, RoutedEventArgs e)
    {
        if (!initialized || e.OriginalSource is not (ComboBox or CheckBox or TextBox) || e.OriginalSource == VisibleApiKey || e.OriginalSource == HeardInput || e.OriginalSource == WrittenInput) return;
        bool personal = e.OriginalSource == Vocabulary || e.OriginalSource == Corrections || e.OriginalSource == Snippets || e.OriginalSource == UseSnippets || e.OriginalSource == SmartSnippetsEnabled || e.OriginalSource == UsePersonalization || e.OriginalSource == LearnCorrections || e.OriginalSource == LearnedWords || e.OriginalSource == LearnAppStyles;
        if (e.OriginalSource == AppStyleList) return;
        if (personal) personalDirty = true; else settingsDirty = true;
        RefreshSaveState();
        if (personal) { ScheduleAutoSave(); return; }
        // Some switches ask a question before they can be saved. Those wait for the Save button:
        // a confirmation dialog appearing while somebody is still reading a paragraph is worse
        // than the click it saves.
        if (NeedsConfirmation(e.OriginalSource)) { RefreshSaveState(); return; }
        saveVersion++;
        // Changed state is shown by the label only; shadcn has no glow affordance.
        GeneralSettingsSave.Content = "Save";
    }
    private async void SavedFeedback()
    {
        settingsDirty = false; RefreshSaveState();
        int version = ++saveVersion;
        GeneralSettingsSave.Effect = null;
        GeneralSettingsSave.Content = "Saved";
        await Task.Delay(1200);
        if (saveVersion == version) GeneralSettingsSave.Content = "Save";
    }
    private void ToggleKeyVisibility(object sender, RoutedEventArgs e)
    {
        if (VisibleApiKey.Visibility == Visibility.Visible)
        {
            ApiKey.Password = VisibleApiKey.Text;
            VisibleApiKey.Clear();
            VisibleApiKey.Visibility = Visibility.Collapsed;
            ApiKey.Visibility = Visibility.Visible;
            KeyVisibility.Content = "Show";
            ApiKey.Focus();
        }
        else
        {
            VisibleApiKey.Text = ApiKey.Password;
            ApiKey.Clear();
            ApiKey.Visibility = Visibility.Collapsed;
            VisibleApiKey.Visibility = Visibility.Visible;
            KeyVisibility.Content = "Hide";
            VisibleApiKey.Focus();
        }
    }
    private void ClearKeyEditors()
    {
        ApiKey.Clear(); VisibleApiKey.Clear(); VisibleApiKey.Visibility = Visibility.Collapsed;
        ApiKey.Visibility = Visibility.Visible; KeyVisibility.Content = "Show";
    }
    // Managed strings cannot be zeroed, so the best available defence is to stop holding a
    // reference to them: clear both editors and drop the "Show" copy from the visual tree
    // state. This runs when the window closes so a key typed and not saved does not linger
    // in a long-lived string for the rest of the session.
    private void WipeKeyBuffers()
    {
        try
        {
            ApiKey.Clear(); VisibleApiKey.Clear();
            VisibleApiKey.Text = string.Empty;
            // Overwrite the box that was showing plaintext before collapsing it.
            VisibleApiKey.Visibility = Visibility.Collapsed;
            ApiKey.Visibility = Visibility.Visible;
        }
        catch { /* Closing already; nothing to protect. */ }
    }

    private sealed record MicrophoneOption(string Label, string? DeviceName) { public override string ToString() => Label; }
    // Plugging a headset in or out is common while Settings is open; keep the list honest
    // rather than showing a device that has already gone. Rebuilt only when the set of
    // devices actually changed, so re-activating the window never disturbs a choice the
    // user has made but not yet saved.
    private string microphoneSignature = "";
    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        try
        {
            var devices = AudioRecorder.EnumerateDevices();
            string signature = string.Join("|", devices.Select(d => d.Name));
            if (signature == microphoneSignature) return;
            // First build is done by the constructor, which seeds the saved preference.
            if (string.IsNullOrEmpty(microphoneSignature)) { microphoneSignature = signature; return; }
            microphoneSignature = signature;
            RefreshMicrophoneList(null);
        }
        catch { /* The list keeps its previous contents. */ }
    }
    // Rebuilds the picker from the devices that are present right now, keeping the current
    // choice if it still exists. Called on open and when the window is re-activated, so
    // plugging in or unplugging a headset is reflected without restarting Ivy Say.
    private void RefreshMicrophoneList(string? preferred)
    {
        string? wanted = preferred ?? (Microphone.SelectedItem as MicrophoneOption)?.DeviceName;
        Microphone.Items.Clear();
        foreach (var option in MicrophoneSelection.Options(AudioRecorder.EnumerateDevices(), wanted))
            Microphone.Items.Add(new MicrophoneOption(option.Label, option.DeviceName));
        var match = Microphone.Items.Cast<MicrophoneOption>().FirstOrDefault(item => item.DeviceName == wanted);
        Microphone.SelectedItem = match ?? Microphone.Items[0];
    }
    public SettingsWindow()
    {
        InitializeComponent(); RefreshStatus(); RefreshStats(); KeySection.IsExpanded = !KeyStore.Exists; RefreshUpdateStatus();
        var preferences = Preferences.Load();
        SpokenLanguage.SelectedIndex = preferences.Language switch { "en" => 1, "hi" => 2, "pa" => 3, _ => 0 };
        SpellingHints.Text = preferences.SpellingHints;
        Compression.SelectedIndex = preferences.CompressionKbps switch { 24 => 1, 32 => 2, 48 => 3, _ => 0 };
        EnableChunking.IsChecked = preferences.EnableChunking;
        ChunkThreshold.Text = preferences.ChunkThresholdSeconds.ToString();
        Model.SelectedIndex = preferences.TranscriptionModel == "whisper-large-v3-turbo" ? 1 : 0;
        RefreshMicrophoneList(preferences.Microphone);
        microphoneSignature = string.Join("|", AudioRecorder.EnumerateDevices().Select(d => d.Name));
        HidePillWhenIdle.IsChecked = preferences.HidePillWhenIdle;
        KeepMicrophoneReady.IsChecked = preferences.KeepMicrophoneReady;
        StartOnLogin.IsChecked = preferences.StartOnLogin;
        RefreshStartupStatus(preferences.StartOnLogin);
        Polish.IsChecked = preferences.Polish;
        SmartFormatterRouting.IsChecked = preferences.SmartFormatterRouting;
        FormatterWordThreshold.Text = preferences.FormatterWordThreshold.ToString();
        SecurityLevel.SelectedIndex = preferences.SecurityLevel switch { "Unrestricted" => 0, "ReviewAll" => 2, _ => 1 };
        SecurityLevelChanged(SecurityLevel, null!);
        ShowComparison.IsChecked = preferences.ShowComparison;
        ShowTestingTools.IsChecked = preferences.ShowTestingTools;
        TestingTools.Visibility = preferences.ShowTestingTools ? Visibility.Visible : Visibility.Collapsed;
        StreamingMode.SelectedIndex = preferences.StreamDirect ? 1 : 0;
        StatusSounds.IsChecked = preferences.StatusSounds;
        VoiceCommandsEnabled.IsChecked = preferences.VoiceCommandsEnabled;
        VoiceCommandsAutoOpen.IsChecked = preferences.VoiceCommandsAutoOpen;
        QuickNotesEnabled.IsChecked = preferences.QuickNotesEnabled;
        chosenNotesFolder = preferences.QuickNotesFolder ?? "";
        ShowNotesFolder(chosenNotesFolder);
        UseAppContext.IsChecked = preferences.UseAppContext;
        UseNearbyText.IsChecked = preferences.UseNearbyText;
        ShareNearbyText.IsChecked = preferences.ShareNearbyText;
        HistoryEnabled.IsChecked = preferences.HistoryEnabled;
        HistoryAudioEnabled.IsChecked = preferences.HistoryAudioEnabled;
        HistoryDays.SelectedIndex = preferences.HistoryDays switch { 7 => 0, 90 => 2, _ => 1 };
        UsePersonalization.IsChecked = preferences.UsePersonalization;
        LearnCorrections.IsChecked = preferences.LearnCorrections;
        LearningStatus.Text = LearningFeedback.Message;
        LearnAppStyles.IsChecked = preferences.LearnAppStyles;
        using (var updates = new AutomaticUpdates())
            UpdateStatus.Text = UpdateDescription(updates);
        UseSnippets.IsChecked = preferences.UseSnippets;
        SmartSnippetsEnabled.IsChecked = preferences.SmartSnippets;
        EditBasedFormatting.IsChecked = preferences.EditBasedFormatting;
        CleanHesitations.IsChecked = preferences.CleanHesitations;
        try { var data = PersonalizationStore.Load(); Vocabulary.Text = data.Vocabulary; LearnedWords.Text = data.LearnedWords; Corrections.Text = data.Corrections; Snippets.Text = data.Snippets; RefreshAppStyles(data); }
        catch { personalizationReadable = false; IvyDialog.Show("Your saved words can't be opened. Delete them before saving new ones.", "Ivy Say"); }
        selectedShortcut = ShortcutBinding.From(preferences);
        ShortcutMode.SelectedIndex = selectedShortcut.Hold ? 1 : 0;
        ShortcutCapture.Content = ShortcutLabel(selectedShortcut);
        AddHandler(Selector.SelectionChangedEvent, new SelectionChangedEventHandler(MarkDirty));
        AddHandler(TextBox.TextChangedEvent, new TextChangedEventHandler(MarkDirty));
        AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler(MarkDirty));
        AddHandler(ToggleButton.UncheckedEvent, new RoutedEventHandler(MarkDirty));
        KeySection.Collapsed += (_, _) =>
        {
            if (VisibleApiKey.Visibility == Visibility.Visible)
            {
                ApiKey.Password = VisibleApiKey.Text; VisibleApiKey.Clear();
                VisibleApiKey.Visibility = Visibility.Collapsed; ApiKey.Visibility = Visibility.Visible; KeyVisibility.Content = "Show";
            }
        };
        Closing += (_, e) =>
        {
            if (initialized && (settingsDirty || personalDirty || HasCorrectionDraft()) && IvyDialog.Show("You have unsaved changes. Close without saving?", "Ivy Say", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) e.Cancel = true;
        };
        Closed += (_, _) => { EndCapture(); ClearKeyEditors(); WipeKeyBuffers(); };
        HookOptionDependencies();
        initialized = true;
    }
    private void SavePreferences(object sender, RoutedEventArgs e)
    {
        try
        {
            var existing = Preferences.Load();
            if (HistoryAudioEnabled.IsChecked == true && HistoryEnabled.IsChecked != true) { IvyDialog.Show("Enable dictation history before saving audio.", "Ivy Say"); return; }
            if (HistoryEnabled.IsChecked == true && !existing.HistoryEnabled && IvyDialog.Show("Save your dictations privately on this device? You can delete them later.", "Ivy Say · History", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            if (HistoryAudioEnabled.IsChecked == true && !(existing.HistoryEnabled && existing.HistoryAudioEnabled) && IvyDialog.Show("Also save the audio, privately on this device?", "Ivy Say · Audio history", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            if (ShareNearbyText.IsChecked == true && UseNearbyText.IsChecked != true) { IvyDialog.Show("Enable nearby text on this device before sharing it.", "Ivy Say"); return; }
            if (ShareNearbyText.IsChecked == true && !(existing.ShareNearbyText && existing.UseNearbyText) && IvyDialog.Show("Ivy Say will send the words around your cursor. That may be private. Allow it?", "Ivy Say · Nearby text", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            if (VoiceCommandsAutoOpen.IsChecked == true && VoiceCommandsEnabled.IsChecked != true) { IvyDialog.Show("Turn on voice commands first.", "Ivy Say"); return; }
            if (VoiceCommandsEnabled.IsChecked == true && !existing.VoiceCommandsEnabled && IvyDialog.Show("Voice commands can open apps. Speech can be misheard, so check each one. Enable?", "Ivy Say · Voice commands", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            if (VoiceCommandsAutoOpen.IsChecked == true && !existing.VoiceCommandsAutoOpen && IvyDialog.Show("Allow the four built-in open actions to run without confirmation? Speech can be misrecognized, and opening a website sends a request to that site.", "Ivy Say · Voice commands", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            // A missing folder is not an error: it is created. Only an unusable path stops a save.
            if (QuickNotesEnabled.IsChecked == true)
            {
                try { NotesStore.EnsureFolder(chosenNotesFolder); }
                catch (Exception folderError) when (folderError is System.IO.IOException or UnauthorizedAccessException)
                { IvyDialog.Show("The notes folder can't be created. Choose another one.", "Ivy Say · Notes"); return; }
            }
            if (QuickNotesEnabled.IsChecked == true && !existing.QuickNotesEnabled && IvyDialog.Show("Quick Notes saves your words as plain text anyone on this PC can read. Enable?", "Ivy Say · Quick Notes", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            if (!int.TryParse(ChunkThreshold.Text, out int threshold) || threshold < 14 || threshold > 120) { IvyDialog.Show("Chunk threshold must be between 14 and 120 seconds.", "Ivy Say"); return; }
            if (!int.TryParse(FormatterWordThreshold.Text, out int formatterThreshold) || formatterThreshold is < 20 or > 500) { IvyDialog.Show("Formatter word threshold must be between 20 and 500.", "Ivy Say"); return; }
            string security = SecurityLevel.SelectedIndex switch { 0 => "Unrestricted", 2 => "ReviewAll", _ => "Guarded" };
            if (security == "Unrestricted" && existing.SecurityLevel != "Unrestricted" &&
                IvyDialog.Show("Without checks, anything can be typed anywhere, including commands. Continue?", "Ivy Say · Security", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            if (StreamingMode.SelectedIndex == 1 && security == "Unrestricted" && (!existing.StreamDirect || existing.SecurityLevel != "Unrestricted") &&
                IvyDialog.Show("Text appears as you speak and can't be undone. Half-written lines may stay. Enable?", "Ivy Say · Streaming", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            EndCapture();
            var proposed = selectedShortcut with { Hold = ShortcutMode.SelectedIndex == 1 };
            var oldShortcut = ShortcutBinding.From(existing);
            string? shortcutError = proposed != oldShortcut ? ApplyShortcut?.Invoke(proposed) : null;
            if (shortcutError != null) { IvyDialog.Show(shortcutError, "Ivy Say · Shortcut"); return; }
            bool startOnLogin = StartOnLogin.IsChecked == true;
            bool startupChanged = startOnLogin != existing.StartOnLogin;
            StartupRegistration.Previous? previousStartup = null;
            if (startupChanged)
            {
                try { previousStartup = StartupRegistration.Read(); StartupRegistration.Set(startOnLogin); }
                catch
                {
                    if (proposed != oldShortcut) ApplyShortcut?.Invoke(oldShortcut);
                    bool restored = true;
                    if (previousStartup != null) try { StartupRegistration.Restore(previousStartup); } catch { restored = false; }
                    IvyDialog.Show(restored ? "Can't change Windows startup. Move Ivy Say to a permanent folder and try again." : "Can't change Windows startup. Check Windows startup settings.", "Ivy Say · Startup");
                    RefreshStartupStatus(existing.StartOnLogin);
                    return;
                }
            }
            DictationHistory.Invalidate();
            try { new Preferences { ShortcutKey = proposed.Key, ShortcutModifiers = proposed.Modifiers, ShortcutMode = proposed.Hold ? "Hold" : "Toggle", HidePillWhenIdle = HidePillWhenIdle.IsChecked == true, KeepMicrophoneReady = KeepMicrophoneReady.IsChecked == true, StartOnLogin = startOnLogin, SmartFormatterRouting = SmartFormatterRouting.IsChecked == true, FormatterWordThreshold = formatterThreshold, CompressionKbps = Compression.SelectedIndex switch { 1 => 24, 2 => 32, 3 => 48, _ => 0 }, EnableChunking = EnableChunking.IsChecked == true, ChunkThresholdSeconds = threshold, StreamDirect = StreamingMode.SelectedIndex == 1, SecurityLevel = security, UsePersonalization = existing.UsePersonalization, LearnCorrections = existing.LearnCorrections, LearnAppStyles = existing.LearnAppStyles, UseSnippets = existing.UseSnippets, SmartSnippets = existing.SmartSnippets, EditBasedFormatting = EditBasedFormatting.IsChecked == true, CleanHesitations = CleanHesitations.IsChecked == true, FormattingMode = existing.FormattingMode, StatusSounds = StatusSounds.IsChecked == true, VoiceCommandsEnabled = VoiceCommandsEnabled.IsChecked == true, VoiceCommandsAutoOpen = VoiceCommandsAutoOpen.IsChecked == true && VoiceCommandsEnabled.IsChecked == true, QuickNotesEnabled = QuickNotesEnabled.IsChecked == true, QuickNotesFolder = chosenNotesFolder, Language = SpokenLanguage.SelectedIndex switch { 1 => "en", 2 => "hi", 3 => "pa", _ => "auto" }, SpellingHints = SpellingHints.Text.Trim(), TranscriptionModel = Model.SelectedIndex == 1 ? "whisper-large-v3-turbo" : "whisper-large-v3", Microphone = (Microphone.SelectedItem as MicrophoneOption)?.DeviceName, Polish = Polish.IsChecked == true, ShowComparison = ShowComparison.IsChecked == true, ComparisonSettingMigrated = true, ShowTestingTools = ShowTestingTools.IsChecked == true, UseAppContext = UseAppContext.IsChecked == true, UseNearbyText = UseNearbyText.IsChecked == true, ShareNearbyText = ShareNearbyText.IsChecked == true && UseNearbyText.IsChecked == true, HistoryEnabled = HistoryEnabled.IsChecked == true, HistoryAudioEnabled = HistoryAudioEnabled.IsChecked == true && HistoryEnabled.IsChecked == true, HistoryDays = HistoryDays.SelectedIndex switch { 0 => 7, 2 => 90, _ => 30 }, Shortcut = existing.Shortcut }.Save(); }
            catch
            {
                if (proposed != oldShortcut) ApplyShortcut?.Invoke(oldShortcut);
                bool restored = true;
                if (previousStartup != null) try { StartupRegistration.Restore(previousStartup); } catch { restored = false; }
                IvyDialog.Show(restored ? "Could not save preferences." : "Settings didn't save. Check Windows startup settings.", "Ivy Say");
                RefreshStartupStatus(existing.StartOnLogin);
                return;
            }
            DictationHistory.Invalidate();
            _ = CleanupHistoryAsync();
            selectedShortcut = proposed;
            RefreshStartupStatus(startOnLogin);
            SavedFeedback();
            PreferencesSaved?.Invoke(this, EventArgs.Empty);

        }
        catch { IvyDialog.Show("Could not save preferences.", "Ivy Say"); }
    }
    private void RefreshStartupStatus(bool enabled)
    {
        if (!enabled) { StartupStatus.Text = "Off. Open Ivy Say manually to use the shortcut."; return; }
        try
        {
            var saved = StartupRegistration.Read();
            string? expected = StartupCommand.ForExecutable(Environment.ProcessPath);
            StartupStatus.Text = expected != null && saved.Existed && saved.Value is string value && string.Equals(value, expected, StringComparison.OrdinalIgnoreCase)
                ? "Set for this account. Windows may also turn it off in its settings."
                : "Not set yet. Start Ivy Say from its normal install location once.";
        }
        catch { StartupStatus.Text = "Could not check Windows startup settings."; }
    }
    private async Task CleanupHistoryAsync()
    {
        try { await DictationHistory.CleanupAsync(Preferences.Load().HistoryDays); }
        catch { /* Existing history is retained if cleanup fails. */ }
    }
    private void OpenHistory(object sender, RoutedEventArgs e) => new HistoryWindow { Owner = this }.Show();
    // The folder is not a prerequisite any more: it is created before it is needed, and this
    // label only says where it is. Changing it remains possible, but it is an option, not a step.
    private void ShowNotesFolder(string configured)
    {
        string folder;
        try { folder = NotesStore.EnsureFolder(configured); }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            folder = NotesStore.Folder(configured);
            QuickNotesFolderLabel.Text = "The notes folder can't be created. Check Documents.";
            return;
        }
        NotesFolderHint.Text = "Notes are saved in " + folder;
        QuickNotesFolderLabel.Text = "Notes folder: " + folder + (string.IsNullOrWhiteSpace(configured) ? " (created for you)" : "");
    }
    private void OpenNotesFromSettings(object sender, RoutedEventArgs e)
    {
        if (OpenNotes == null) { IvyDialog.Show("The notes window is not available right now.", "Ivy Say"); return; }
        OpenNotes();
        Close();
    }
    // The same window, opened on the snippet action, so "make snippets from a note" is one path
    // from the settings page where snippets live.
    private void OpenNotesForSnippets(object sender, RoutedEventArgs e)
    {
        if (OpenNotesForSnippetsRequested == null) { OpenNotesFromSettings(sender, e); return; }
        OpenNotesForSnippetsRequested();
        Close();
    }
    private void ChooseNotesFolder(object sender, RoutedEventArgs e)
    {
        using var dialog = new System.Windows.Forms.FolderBrowserDialog { Description = "Where should notes be saved? The default is inside Documents.", UseDescriptionForTitle = true };
        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            chosenNotesFolder = dialog.SelectedPath;
            ShowNotesFolder(chosenNotesFolder);
        }
    }
    // Sub-options that only make sense with their parent switch are disabled rather than
    // hidden, so the layout does not jump and the relationship stays visible.
    private void HookOptionDependencies()
    {
        foreach (var parent in new[] { EnableChunking, UseNearbyText, HistoryEnabled, VoiceCommandsEnabled, QuickNotesEnabled, SmartFormatterRouting })
        {
            parent.Checked += (_, _) => ApplyDependencies();
            parent.Unchecked += (_, _) => ApplyDependencies();
        }
        ApplyDependencies();
    }

    private void ApplyDependencies()
    {
        if (ChunkOptions == null) return;
        SetEnabled(ChunkOptions, EnableChunking.IsChecked == true);
        SetEnabled(NearbyOptions, UseNearbyText.IsChecked == true);
        SetEnabled(HistoryOptions, HistoryEnabled.IsChecked == true);
        SetEnabled(VoiceCommandOptions, VoiceCommandsEnabled.IsChecked == true);
        SetEnabled(QuickNoteOptions, QuickNotesEnabled.IsChecked == true);
        SetEnabled(ThresholdOptions, SmartFormatterRouting.IsChecked == true);
        // The history length and delete controls still need history to be on.
        HistoryDays.IsEnabled = HistoryEnabled.IsChecked == true;
        if (HistoryEnabled.IsChecked != true) HistoryAudioEnabled.IsEnabled = false;
    }

    private static void SetEnabled(DependencyObject root, bool enabled)
    {
        root.SetValue(UIElement.IsEnabledProperty, enabled);
    }

    private void TestingToolsToggled(object sender, RoutedEventArgs e)
    {
        if (TestingTools == null) return;
        TestingTools.Visibility = ShowTestingTools.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SecurityLevelChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SecurityDescription == null) return;
        SecurityDescription.Text = SecurityLevel.SelectedIndex switch
        {
            0 => "Anything is typed as-is. Messages may send themselves.",
            2 => "You review and copy each result.",
            _ => "Risky text and apps are held for review. Checks are not perfect."
        };
        SecurityDescription.Foreground = Palette.Brush(SecurityLevel.SelectedIndex == 0 ? Palette.Warning : Palette.MutedForeground);
    }
    private void SettingsTabChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SettingsTabs == null || GeneralSettingsSave == null || PersonalSettingsSave == null || e.Source != SettingsTabs) return;
        // Tabs are Start here · Extras · My words · Writing · Updates · Advanced. My words has its
        // own save and delete actions, so the shared Save button stands down there.
        bool wordsTab = SettingsTabs.SelectedIndex == 2;
        GeneralSettingsSave.Visibility = wordsTab ? Visibility.Collapsed : Visibility.Visible;
        PersonalSettingsSave.Visibility = wordsTab ? Visibility.Visible : Visibility.Collapsed;
        RefreshSaveState();
        // Arriving content fades and rises a few pixels. Short and small: a tab switch is a
        // correction of the user's own click, not an entrance, so it must never make them wait.
        if (initialized && SettingsTabs.SelectedContent is FrameworkElement view)
        {
            if (Lively.MotionAllowed)
            {
                view.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(170)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
                var shift = new TranslateTransform();
                view.RenderTransform = shift;
                shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            }
            else { view.Opacity = 1; view.RenderTransform = Transform.Identity; }
        }
    }
    private void RefreshSaveState()
    {
        if (SaveState == null) return;
        SaveState.Text = HasCorrectionDraft() ? "Add or clear the entry below"
            : settingsDirty && personalDirty ? "Not saved yet. Press Save."
            : settingsDirty ? "Not saved yet. Press Save."
            : personalDirty ? "Your words aren't saved yet"
            : "All changes saved";
        if (SaveDot != null)
            SaveDot.Fill = Palette.Brush(HasCorrectionDraft() || personalDirty ? Palette.Warning : settingsDirty ? Palette.MutedForeground : Palette.Success);
    }
    private void CloseSettings(object sender, RoutedEventArgs e) => Close();
    private void RefreshStats()
    {
        try
        {
            double? average = UsageStatistics.Default.SevenDayAverage(DateTime.Now);
            StatsValue.Text = average.HasValue ? $"{average.Value:F0} WPM" : "— WPM";
            StatsDetail.Text = average.HasValue ? "Average words per minute" : "Your average will appear after you start dictating.";
        }
        catch { StatsValue.Text = "— WPM"; StatsDetail.Text = "Statistics unavailable on this device."; }
    }
    private void ClearStats(object sender, RoutedEventArgs e)
    {
        if (IvyDialog.Show("Clear your local dictation statistics?", "Ivy Say", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try { UsageStatistics.Default.Clear(); RefreshStats(); }
        catch { IvyDialog.Show("Could not clear local statistics.", "Ivy Say"); }
    }
    private bool HasCorrectionDraft() => editingHeard != null || !string.IsNullOrWhiteSpace(HeardInput?.Text) || !string.IsNullOrWhiteSpace(WrittenInput?.Text);
    private void CorrectionDraftChanged(object sender, TextChangedEventArgs e)
    {
        if (CancelCorrectionEdit != null) CancelCorrectionEdit.Visibility = HasCorrectionDraft() ? Visibility.Visible : Visibility.Collapsed;
        if (initialized) RefreshSaveState();
    }
    private void CancelCorrectionDraft(object sender, RoutedEventArgs e) => ClearCorrectionDraft();
    private void CorrectionsChanged(object sender, TextChangedEventArgs e) => RefreshCorrectionCards();
    private void RefreshCorrectionCards()
    {
        if (CorrectionCards == null || CorrectionCount == null || Corrections == null) return;
        CorrectionCards.Children.Clear();
        var lines = Corrections.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        CorrectionCount.Text = lines.Length == 0 ? "No corrections yet — add the words you use." : $"{lines.Length} {(lines.Length == 1 ? "correction" : "corrections")} · save to apply";
        foreach (string line in lines)
        {
            string[] parts = line.Split("=>", StringSplitOptions.None);
            if (parts.Length != 2) continue; // Preserve invalid bulk entries for the existing save validation.
            string heard = parts[0].Trim(), written = parts[1].Trim();
            var row = new Grid { Margin = new Thickness(0, 4, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition()); row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var label = new TextBlock { Text = heard + "  →  " + written, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 4, 8, 4) };
            var edit = new Button { Content = "Edit", Height = 34, Padding = new Thickness(12, 0, 12, 0), ToolTip = "Edit " + heard };
            var remove = new Button { Content = "Remove", Height = 34, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(6, 0, 0, 0), ToolTip = "Remove " + heard };
            edit.Click += (_, _) => { editingHeard = heard; HeardInput.Text = heard; WrittenInput.Text = written; AddCorrectionButton.Content = "Update"; CorrectionMessage.Text = "Editing this entry. Update it, or clear it to cancel."; HeardInput.Focus(); };
            remove.Click += (_, _) => { var current = Corrections.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(x => !string.Equals(x, line, StringComparison.Ordinal)).ToArray(); Corrections.Text = string.Join("\n", current); if (editingHeard == heard) ClearCorrectionDraft(); };
            Grid.SetColumn(edit, 1); Grid.SetColumn(remove, 2); row.Children.Add(label); row.Children.Add(edit); row.Children.Add(remove);
            CorrectionCards.Children.Add(new Border { Background = Palette.Brush(Palette.Card), BorderBrush = Palette.Brush(Palette.Secondary), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(4), Child = row, Margin = new Thickness(0, 0, 0, 6) });
        }
    }
    private void ClearCorrectionDraft() { editingHeard = null; HeardInput.Clear(); WrittenInput.Clear(); AddCorrectionButton.Content = "Add"; CancelCorrectionEdit.Visibility = Visibility.Collapsed; CorrectionMessage.Text = ""; RefreshSaveState(); }
    private void AddCorrection(object sender, RoutedEventArgs e)
    {
        string heard = HeardInput.Text.Trim(), written = WrittenInput.Text.Trim();
        if (heard.Contains("=>") || written.Contains("=>")) { CorrectionMessage.Text = "Phrases cannot contain the correction separator."; return; }
        var lines = Corrections.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        if (editingHeard != null)
        {
            int index = lines.FindIndex(x => x.Split("=>", StringSplitOptions.None) is var parts && parts.Length == 2 && string.Equals(parts[0].Trim(), editingHeard, StringComparison.OrdinalIgnoreCase));
            if (index < 0) { CorrectionMessage.Text = "That entry changed. Select it again before updating."; return; }
            lines.RemoveAt(index);
        }
        lines.Add(heard + " => " + written);
        string candidate = string.Join("\n", lines);
        try
        {
            if (candidate.Length > 4500) throw new ArgumentException("Corrections are too long.");
            PersonalizationRules.Parse(candidate);
            Corrections.Text = candidate; ClearCorrectionDraft();
        }
        catch (ArgumentException ex) { CorrectionMessage.Text = ex.Message; }
    }
    private void SavePersonalization(object sender, RoutedEventArgs e)
    {
        if (HasCorrectionDraft()) { CorrectionMessage.Text = "Add or clear the current entry before saving."; SettingsTabs.SelectedIndex = 2; return; }
        if (!personalizationReadable) { IvyDialog.Show("Your saved words can't be read. Delete them before saving new ones.", "Ivy Say"); return; }
        try
        {
            var data = PersonalizationStore.Load();
            data.Vocabulary = Vocabulary.Text.Trim(); data.LearnedWords = LearnedWords.Text.Trim(); data.Corrections = Corrections.Text.Trim(); data.Snippets = Snippets.Text.Trim();
            var names = SnippetRules.Parse(data.Snippets).Entries.Select(x => x.Key).ToArray();
            string approved = string.Join("\n", names);
            if (SmartSnippetsEnabled.IsChecked == true && (approved != data.ApprovedSnippetNames || !Preferences.Load().SmartSnippets))
            {
                if (names.Length == 0) { IvyDialog.Show("Add a snippet before enabling matching by meaning.", "Ivy Say"); return; }
                if (IvyDialog.Show("These snippet names will be sent to Groq as descriptions when matching is enabled:\n\n" + approved + "\n\nCheck that none contain secrets or sensitive details. Snippet contents stay on this device. Approve sharing these names?", "Ivy Say", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            }
            data.ApprovedSnippetNames = SmartSnippetsEnabled.IsChecked == true ? approved : "";
            PersonalizationStore.Save(data);
            var preferences = Preferences.Load();
            preferences.UsePersonalization = UsePersonalization.IsChecked == true;
            preferences.LearnCorrections = LearnCorrections.IsChecked == true;
            preferences.LearnAppStyles = LearnAppStyles.IsChecked == true;
            preferences.UseSnippets = UseSnippets.IsChecked == true;
            preferences.SmartSnippets = SmartSnippetsEnabled.IsChecked == true;
            preferences.Save();
            personalDirty = false; RefreshSaveState();
            IvyDialog.Show("Saved. It applies from your next dictation.", "Ivy Say");
        }
        catch (ArgumentException ex) { IvyDialog.Show(ex.Message, "Ivy Say"); }
        catch { IvyDialog.Show("Could not securely save personalization.", "Ivy Say"); }
    }
    private void RefreshAppStyles(PersonalizationData data)
    {
        AppStyleList.Items.Clear();
        foreach (var profile in data.AppStyles.OrderBy(p => p.App, StringComparer.OrdinalIgnoreCase))
            AppStyleList.Items.Add(new ComboBoxItem { Content = AppStyleProfiles.Summary(profile), Tag = profile.App });
        if (AppStyleList.Items.Count > 0) AppStyleList.SelectedIndex = 0;
    }
    private void RemoveAppStyle(object sender, RoutedEventArgs e)
    {
        if (!personalizationReadable || AppStyleList.SelectedItem is not ComboBoxItem item || item.Tag is not string name) return;
        try { var data = PersonalizationStore.Load(); data.AppStyles.RemoveAll(p => p.App == name); PersonalizationStore.Save(data); RefreshAppStyles(data); }
        catch { IvyDialog.Show("Could not remove the app profile.", "Ivy Say"); }
    }
    private void ClearAppStyles(object sender, RoutedEventArgs e)
    {
        if (!personalizationReadable || IvyDialog.Show("Delete all learned app profiles?", "Ivy Say", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try { var data = PersonalizationStore.Load(); data.AppStyles.Clear(); PersonalizationStore.Save(data); RefreshAppStyles(data); }
        catch { IvyDialog.Show("Could not remove app profiles.", "Ivy Say"); }
    }
    private void DeletePersonalization(object sender, RoutedEventArgs e)
    {
        if (IvyDialog.Show("Delete all your saved words, rules and snippets from this device?", "Ivy Say", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try
        {
            PersonalizationStore.Delete();
            var preferences = Preferences.Load(); preferences.UsePersonalization = false; preferences.LearnCorrections = false; preferences.LearnAppStyles = false; preferences.UseSnippets = false; preferences.SmartSnippets = false; preferences.Save();
            Vocabulary.Clear(); LearnedWords.Clear(); Corrections.Clear(); Snippets.Clear(); UseSnippets.IsChecked = false; SmartSnippetsEnabled.IsChecked = false; UsePersonalization.IsChecked = false; LearnCorrections.IsChecked = false; LearnAppStyles.IsChecked = false; AppStyleList.Items.Clear(); ClearCorrectionDraft(); personalizationReadable = true; personalDirty = false; RefreshSaveState();
        }
        catch { IvyDialog.Show("Couldn't delete your saved words. Nothing else changed.", "Ivy Say"); }
    }
    private void RefreshStatus() => KeyStatus.Text = KeyStore.Exists ? "A key is saved. Enter a new one to replace it." : "Paste your Groq key to start. It stays on this device.";
    private void SaveKey(object sender, RoutedEventArgs e)
    {
        string key = (VisibleApiKey.Visibility == Visibility.Visible ? VisibleApiKey.Text : ApiKey.Password).Trim();
        if (key.Length < 10 || key.Length > 512 || key.Any(char.IsWhiteSpace) || key.Any(char.IsControl)) { IvyDialog.Show("Enter a valid Groq API key without spaces.", "Ivy Say"); return; }
        try { KeyStore.Save(key); ClearKeyEditors(); RefreshStatus(); KeySection.IsExpanded = false; IvyDialog.Show("Key saved securely.", "Ivy Say"); }
        catch { IvyDialog.Show("Couldn't save the key for this Windows account.", "Ivy Say"); }
    }
    private void RemoveKey(object sender, RoutedEventArgs e)
    {
        try { KeyStore.Delete(); ClearKeyEditors(); RefreshStatus(); KeySection.IsExpanded = true; }
        catch { IvyDialog.Show("Could not remove the saved key.", "Ivy Say"); }
    }
    // Quitting from the footer looked like closing the window and instead stopped dictation for
    // the rest of the day. The label now says what it does, and it asks once.
    private void Quit(object sender, RoutedEventArgs e)
    {
        if (settingsDirty || personalDirty)
        {
            if (IvyDialog.Show("You have unsaved changes. Quit anyway?", "Ivy Say · Quit", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        }
        else if (IvyDialog.Show("Quit Ivy Say? Dictation stops until you start it again.", "Ivy Say · Quit", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        Application.Current.Shutdown();
    }

    // Escape closes the window and leaves the app running, which is what a Settings window should
    // do and what every other panel in the app already does.
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key != Key.Escape || ShortcutCapture.IsKeyboardFocusWithin) return;
        e.Handled = true;
        Close();
    }

    private DateTime? lastUpdateCheck;
    private string? updateResult;
    private bool updateBusy;

    internal Func<Task<bool>>? CheckForUpdates { get; set; }
    // Opening the notes window is the host's job; Settings only asks.
    internal Action? OpenNotes { get; set; }
    // Ask the host to open notes and go straight to the snippet dialog.
    internal Action? OpenNotesForSnippetsRequested { get; set; }
    // The notes folder, which is only ever changed deliberately. Empty means "use the default".
    private string chosenNotesFolder = "";
    internal Func<Task<bool>>? DownloadLatestUpdate { get; set; }
    internal Func<string?>? LastUpdateProblem { get; set; }
    internal Func<string?>? LastInstallProblem { get; set; }

    private static string VersionText() => AppVersion.Short;

    private string UpdateDescription(AutomaticUpdates updates)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append("Version ").Append(AppVersion.Stamp).Append(". ");
        sb.Append(updates.Enabled
            ? "Updates install themselves after a short pause. Your key and dictations are never sent."
            : "This copy can't update itself. Install the official release to get updates.");
        sb.Append(" Last checked: ").Append(lastUpdateCheck.HasValue ? lastUpdateCheck.Value.ToString("t", System.Globalization.CultureInfo.CurrentCulture) : "on startup").Append('.');
        if (DownloadUpdateButton.Visibility == Visibility.Visible)
            sb.Append(" An update is ready. Close this and leave Ivy Say alone a moment.");
        if (AutomaticUpdates.HasRecentFailure()) sb.Append(" The last update failed. It retries tomorrow, or reinstall from the official release.");
        // Surface why an automatic check produced nothing, instead of implying success.
        if (LastUpdateProblem?.Invoke() is { Length: > 0 } problem) sb.Append(" Last check: ").Append(problem);
        // An install that fails is different from a check that finds nothing, and the old text
        // conflated the two: the failure was swallowed and the app simply kept running.
        if (LastInstallProblem?.Invoke() is { Length: > 0 } install) sb.Append(" Install: ").Append(install).Append(" It retries on its own. If it keeps failing, reinstall from the release page.");
        return sb.ToString();
    }

    private void RefreshUpdateStatus()
    {
        using var updates = new AutomaticUpdates();
        UpdateStatus.Text = UpdateDescription(updates);
    }

    private void StartUpdateCheck()
    {
        if (updateBusy) return;
        updateBusy = true;
        CheckUpdatesButton.IsEnabled = false;
        CheckUpdatesButton.Content = "Checking…";
        UpdateActionStatus.Text = "Checking for a new version…";
    }

    private async void CheckForUpdatesNow(object sender, RoutedEventArgs e)
    {
        if (updateBusy) return;
        if (CheckForUpdates == null) { UpdateActionStatus.Text = "This copy can't check for updates."; return; }
        StartUpdateCheck();
        try
        {
            bool found = await CheckForUpdates();
            lastUpdateCheck = DateTime.Now;
            // Never say "up to date" for a check that did not actually complete.
            updateResult = found ? "A newer version is available."
                : LastUpdateProblem?.Invoke() is { Length: > 0 } problem ? problem
                : "You have the latest version.";
            DownloadUpdateButton.Visibility = found ? Visibility.Visible : Visibility.Collapsed;
            UpdateActionStatus.Text = updateResult;
        }
        catch { lastUpdateCheck = DateTime.Now; UpdateActionStatus.Text = "Couldn't check for updates. Check your connection and try again."; }
        finally
        {
            updateBusy = false;
            CheckUpdatesButton.IsEnabled = true;
            CheckUpdatesButton.Content = "Check for updates";
            RefreshUpdateStatus();
        }
    }

    private async void DownloadUpdateNow(object sender, RoutedEventArgs e)
    {
        if (updateBusy) return;
        if (DownloadLatestUpdate == null) { UpdateActionStatus.Text = "This copy can't install updates."; return; }
        StartUpdateCheck();
        DownloadUpdateButton.IsEnabled = false;
        UpdateActionStatus.Text = "Downloading the signed update…";
        try
        {
            bool ready = await DownloadLatestUpdate();
            lastUpdateCheck = DateTime.Now;
            UpdateActionStatus.Text = ready
                ? "Update ready. Close this window and leave Ivy Say alone a moment."
                : "Couldn't get the update. Nothing changed. Try again later.";
            DownloadUpdateButton.Visibility = ready ? Visibility.Visible : DownloadUpdateButton.Visibility;
        }
        catch { UpdateActionStatus.Text = "Couldn't get the update. Nothing changed. Try again later."; }
        finally
        {
            updateBusy = false;
            DownloadUpdateButton.IsEnabled = true;
            CheckUpdatesButton.IsEnabled = true;
            CheckUpdatesButton.Content = "Check for updates";
            RefreshUpdateStatus();
        }
    }
}
