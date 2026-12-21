using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using NAudio.Wave;

namespace IvySay;

// Settings is a page of the Garden, not a window of its own.
//
// It used to be a separate 900x760 window with a native frame: a second OS window with a blue
// title bar, its own wordmark and its own Esc contract, which is exactly what the v3 design does
// not do. Everything here — the tabs, the five pages, the save bar, all of the behaviour — is
// unchanged; what changed is that the Garden hosts it inside its own frame, beside its own vine,
// so there is one window and one palette. The only seams are Detached when the host puts the page
// away (the same cleanup a close did) and Exit.
public partial class SettingsView : UserControl
{
    private bool personalizationReadable = true;
    private bool initialized;
    private int previousSettingsTab = -1;
    private bool settingsDirty, personalDirty;
    private bool preRollEdited, updatingPreRoll;
    private string? editingHeard;
    private bool capturingShortcut, capturingUndo, capturingCommand;
    private ShortcutBinding selectedShortcut, selectedUndoShortcut, selectedCommandShortcut;
    internal Func<ShortcutBinding, string?>? ApplyShortcut { get; set; }
    internal Func<ShortcutBinding, string?>? ApplyUndoShortcut { get; set; }
    internal Func<ShortcutBinding, string?>? ApplyCommandShortcut { get; set; }
    internal Action<bool>? ShortcutCaptureChanged { get; set; }
    internal Func<bool>? CanCaptureShortcut { get; set; }
    // Injectable registry location/executable keep Windows UI tests away from the real Run key.
    internal string StartupKeyPath { get; set; } = StartupRegistration.RunKey;
    internal string? StartupExecutable { get; set; }

    // One capture routine for both shortcuts. The button pressed decides which one is being
    // changed, so the two cannot get out of step or both listen at once.
    private void CaptureShortcut(object sender, RoutedEventArgs e) => BeginCapture(undo: false);
    private void CaptureCommandShortcut(object sender, RoutedEventArgs e)
    {
        if (capturingShortcut || capturingUndo || capturingCommand) { EndCapture(); return; }
        if (CanCaptureShortcut?.Invoke() == false) { IvyDialog.Show("Finish this dictation before changing the shortcut.", "Ivy Say"); return; }
        capturingCommand = true; ShortcutCaptureChanged?.Invoke(true);
        CommandShortcutCapture.Content = "Press shortcut… (click to cancel)"; CommandShortcutCapture.Focus();
    }
    private void CaptureUndoShortcut(object sender, RoutedEventArgs e) => BeginCapture(undo: true);

    private void BeginCapture(bool undo)
    {
        if (capturingShortcut || capturingUndo || capturingCommand) { EndCapture(); return; }
        if (CanCaptureShortcut?.Invoke() == false) { IvyDialog.Show("Finish this dictation before changing the shortcut.", "Ivy Say"); return; }
        capturingShortcut = !undo;
        capturingUndo = undo;
        ShortcutCaptureChanged?.Invoke(true);
        var button = undo ? UndoShortcutCapture : ShortcutCapture;
        button.Content = "Press shortcut… (click to cancel)";
        button.Focus();
    }

    private void EndCapture()
    {
        if (!capturingShortcut && !capturingUndo && !capturingCommand) return;
        capturingShortcut = capturingUndo = capturingCommand = false;
        ShortcutCaptureChanged?.Invoke(false);
        ShortcutCapture.Content = ShortcutLabel(selectedShortcut);
        UndoShortcutCapture.Content = ShortcutLabel(selectedUndoShortcut);
        CommandShortcutCapture.Content = ShortcutLabel(selectedCommandShortcut);
    }

    private void ShortcutCaptureLostFocus(object sender, KeyboardFocusChangedEventArgs e) => EndCapture();

    private void ShortcutKeyDown(object sender, KeyEventArgs e)
    {
        if (!capturingShortcut && !capturingUndo && !capturingCommand) return;
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        int vk = KeyInterop.VirtualKeyFromKey(key);
        var mods = Keyboard.Modifiers;
        uint mask = ((mods & ModifierKeys.Alt) != 0 ? 1u : 0) | ((mods & ModifierKeys.Control) != 0 ? 2u : 0) | ((mods & ModifierKeys.Shift) != 0 ? 4u : 0) | ((mods & ModifierKeys.Windows) != 0 ? 8u : 0);
        if (capturingCommand)
        {
            var chosenCommand = new ShortcutBinding(vk, mask, false);
            if (!chosenCommand.Valid || chosenCommand == selectedUndoShortcut || (chosenCommand.Key == selectedShortcut.Key && chosenCommand.Modifiers == selectedShortcut.Modifiers)) return;
            selectedCommandShortcut = chosenCommand;
            CommandShortcutStatus.Text = "Ask Ivy shortcut not checked until saved.";
        }
        else if (capturingUndo)
        {
            var chosenUndo = new ShortcutBinding(vk, mask, false);
            // Two different actions on one key would mean only one of them ever fires.
            if (!chosenUndo.Valid || chosenUndo == selectedShortcut || chosenUndo == selectedCommandShortcut) return;
            selectedUndoShortcut = chosenUndo;
            UndoStatus.Text = "Undo shortcut not checked until saved.";
        }
        else
        {
            var chosen = new ShortcutBinding(vk, mask, ShortcutMode.SelectedIndex == 1);
            if (!chosen.Valid || chosen == selectedUndoShortcut || (chosen.Key == selectedCommandShortcut.Key && chosen.Modifiers == selectedCommandShortcut.Modifiers)) return;
            selectedShortcut = chosen;
            ShortcutStatus.Text = "Shortcut not checked until saved.";
        }
        EndCapture();
        MarkDirty(this, new RoutedEventArgs(Selector.SelectionChangedEvent, ShortcutMode));
    }
    internal static string ShortcutLabel(ShortcutBinding binding) =>
        binding.Valid
            ? ShortcutNames.Label(binding.Key, binding.Modifiers, key => KeyInterop.KeyFromVirtualKey(key).ToString())
            : ShortcutNames.Unset;
    public event EventHandler? PreferencesSaved;
    internal Action? DeletePreRoll { get; set; }
    internal Action? DisablePreRoll { get; set; }
    private void DeleteBufferedAudio(object sender, RoutedEventArgs e) => DeletePreRoll?.Invoke();
    private int saveVersion;
    internal bool IsSecretEditor(TextBoxBase editor) => ReferenceEquals(editor, VisibleApiKey);
    // "Save" is easy to forget when the app has been quietly saving other things for years. A
    // change on a number or a switch applies itself a moment after the last edit; the bar says so,
    // and the button is still there for anybody who would rather press it. Words and corrections
    // stay manual: they are a deliberately separate store with their own delete.
    private readonly DispatcherTimer autoSave = new() { Interval = TimeSpan.FromMilliseconds(900) };
    // Typed numbers wait for the Save button: they can be half-finished. The history
    // switches live on the History page now, so nothing here needs a confirmation dialog.
    private static bool NeedsConfirmation(object source) => source is TextBox;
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
    public SettingsView()
    {
        InitializeComponent();
        var preferences = Preferences.Load();
        SpokenLanguage.ItemsSource = SpeechLanguages.Choices(preferences.RecentLanguages);
        SpokenLanguage.SelectedItem = SpeechLanguages.All.FirstOrDefault(x => x.Code == preferences.Language) ?? SpeechLanguages.All[0];
        TranscriptionMode.SelectedIndex = TranscriptionModes.Normalize(preferences.TranscriptionMode) switch { "cloud" => 1, "local" => 2, _ => 0 };
        RefreshLocalSpeech();
        RefreshStatus(); RefreshStats(); ShowKeyPanel(!KeyStore.Exists && !TranscriptionSetup.IsReady(preferences, false)); RefreshUpdateStatus();
        SpellingHints.Text = preferences.SpellingHints;
        Compression.SelectedIndex = preferences.CompressionKbps switch { 24 => 1, 32 => 2, 48 => 3, _ => 0 };
        RefreshMicrophoneList(preferences.Microphone);
        microphoneSignature = string.Join("|", AudioRecorder.EnumerateDevices().Select(d => d.Name));
        KeepMicrophoneReady.IsChecked = preferences.KeepMicrophoneReady;
        PreRollEnabled.IsChecked = preferences.PreRollEnabled;
        PreRollEnabled.Checked += (_, _) => { if (initialized && !updatingPreRoll) preRollEdited = true; };
        PreRollEnabled.Unchecked += (_, _) =>
        {
            if (!initialized || updatingPreRoll) return;
            preRollEdited = true;
            DisablePreRoll?.Invoke();
            try { var saved = Preferences.Load(); saved.PreRollEnabled = false; saved.Save(); } catch { /* Keep it disabled in memory even if saving failed. */ }
        };
        KeepMicrophoneReady.Unchecked += (_, _) => { if (initialized) DisablePreRoll?.Invoke(); };
        ShowVine.IsChecked = preferences.ShowVine;
        StartOnLogin.IsChecked = preferences.StartOnLogin;
        RefreshStartupStatus(preferences.StartOnLogin);
        ShowComparison.IsChecked = preferences.ShowComparison;
        ShowTestingTools.IsChecked = preferences.ShowTestingTools;
        ShareNearbyText.IsChecked = preferences.ShareNearbyText;
        ShowSelectionBubble.IsChecked = preferences.ShowSelectionBubble;
        DiagnosticsEnabled.IsChecked = preferences.DiagnosticsEnabled;
        TestingTools.Visibility = preferences.ShowTestingTools ? Visibility.Visible : Visibility.Collapsed;
        chosenNotesFolder = preferences.QuickNotesFolder ?? "";
        ShowNotesFolder(chosenNotesFolder);
        UsePersonalization.IsChecked = preferences.UsePersonalization;
        LearnCorrections.IsChecked = preferences.LearnCorrections;
        LearningStatus.Text = LearningFeedback.Message;
        LearnAppStyles.IsChecked = preferences.LearnAppStyles;
        using (var updates = new AutomaticUpdates())
            UpdateStatus.Text = UpdateDescription(updates);
        UseSnippets.IsChecked = preferences.UseSnippets;
        SmartSnippetsEnabled.IsChecked = preferences.SmartSnippets;
        try { var data = PersonalizationStore.Load(); Vocabulary.Text = data.Vocabulary; LearnedWords.Text = data.LearnedWords; Corrections.Text = data.Corrections; Snippets.Text = data.Snippets; RefreshAppStyles(data); }
        catch { personalizationReadable = false; IvyDialog.Show("Your saved words can't be opened. Delete them before saving new ones.", "Ivy Say"); }
        selectedShortcut = ShortcutBinding.From(preferences);
        selectedUndoShortcut = new ShortcutBinding(preferences.UndoShortcutKey, preferences.UndoShortcutModifiers, false);
        selectedCommandShortcut = new ShortcutBinding(preferences.CommandShortcutKey, preferences.CommandShortcutModifiers, false);
        ShortcutMode.SelectedIndex = selectedShortcut.Hold ? 1 : 0;
        ShortcutCapture.Content = ShortcutLabel(selectedShortcut);
        UndoShortcutCapture.Content = ShortcutLabel(selectedUndoShortcut);
        CommandShortcutCapture.Content = ShortcutLabel(selectedCommandShortcut);
        AddHandler(Selector.SelectionChangedEvent, new SelectionChangedEventHandler(MarkDirty));
        AddHandler(TextBox.TextChangedEvent, new TextChangedEventHandler(MarkDirty));
        AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler(MarkDirty));
        AddHandler(ToggleButton.UncheckedEvent, new RoutedEventHandler(MarkDirty));
        Detached += (_, _) =>
        {
            // The page is being put away. Nothing here survives a host change, so this is the
            // same cleanup the old window's Closed handler did: stop capturing, drop both copies
            // of a key that was typed but never saved.
            EndCapture();
            ClearKeyEditors();
            WipeKeyBuffers();
        };
        initialized = true;
    }
    private void SavePreferences(object sender, RoutedEventArgs e)
    {
        try
        {
            string selectedLanguage = SpokenLanguage.SelectedValue as string ?? "";
            string selectedMode = TranscriptionMode.SelectedIndex switch { 1 => TranscriptionModes.Cloud, 2 => TranscriptionModes.Local, _ => TranscriptionModes.Auto };
            if (!SpeechLanguages.Supported(selectedLanguage))
            {
                IvyDialog.Show("Choose a spoken language from the list.", "Ivy Say · Language");
                return;
            }
            if (selectedMode == TranscriptionModes.Local && !LocalSpeechModels.CanHandle(selectedLanguage))
            {
                IvyDialog.Show("Offline speech is not installed for that language. Add it in Windows speech settings, or choose Auto or Cloud.", "Ivy Say · Offline speech");
                return;
            }
            if (!Preferences.TryLoad(out var existing))
            {
                IvyDialog.Show("Could not read your preferences. Nothing was changed; check file access and try again.", "Ivy Say");
                return;
            }
            // A missing folder is not an error: it is created. Only an unusable path stops a save.
            // Opening a note is what creates it now, so the check runs on every save.
            {
                try { NotesStore.EnsureFolder(chosenNotesFolder); }
                catch (Exception folderError) when (folderError is System.IO.IOException or UnauthorizedAccessException)
                { IvyDialog.Show("The notes folder can't be created. Choose another one.", "Ivy Say · Notes"); return; }
            }
            EndCapture();
            string previousTranscriptionMode = existing.TranscriptionMode;
            var proposed = selectedShortcut with { Hold = ShortcutMode.SelectedIndex == 1 };
            var oldShortcut = ShortcutBinding.From(existing);
            // An unbound dictation shortcut is a valid state: the user is asked to pick one, not
            // forced to keep a default. Only a real change is registered.
            string? shortcutError = proposed.Valid && proposed != oldShortcut ? ApplyShortcut?.Invoke(proposed) : null;
            if (shortcutError != null) { IvyDialog.Show(shortcutError, "Ivy Say · Shortcut"); return; }
            var proposedUndo = selectedUndoShortcut;
            var oldUndo = new ShortcutBinding(existing.UndoShortcutKey, existing.UndoShortcutModifiers, false);
            string? undoError = proposedUndo != oldUndo ? ApplyUndoShortcut?.Invoke(proposedUndo) : null;
            if (undoError != null) { IvyDialog.Show(undoError, "Ivy Say · Undo shortcut"); return; }
            var oldCommand = new ShortcutBinding(existing.CommandShortcutKey, existing.CommandShortcutModifiers, false);
            string? commandError = selectedCommandShortcut != oldCommand ? ApplyCommandShortcut?.Invoke(selectedCommandShortcut) : null;
            if (commandError != null)
            {
                if (proposed != oldShortcut) ApplyShortcut?.Invoke(oldShortcut);
                if (proposedUndo != oldUndo) ApplyUndoShortcut?.Invoke(oldUndo);
                IvyDialog.Show(commandError, "Ivy Say · Command shortcut"); return;
            }
            StartupRegistration.Previous? previousStartup = null;
            bool startupChanged = (StartOnLogin.IsChecked == true) != existing.StartOnLogin;
            if (startupChanged)
            {
                try
                {
                    previousStartup = StartupRegistration.Read(StartupKeyPath);
                    StartupRegistration.Set(StartOnLogin.IsChecked == true, StartupExecutable, StartupKeyPath);
                }
                catch
                {
                    if (previousStartup != null) { try { StartupRegistration.Restore(previousStartup, StartupKeyPath); } catch { } }
                    if (proposed != oldShortcut) ApplyShortcut?.Invoke(oldShortcut);
                    if (selectedCommandShortcut != oldCommand) ApplyCommandShortcut?.Invoke(oldCommand);
                    if (proposedUndo != oldUndo) ApplyUndoShortcut?.Invoke(oldUndo);
                    IvyDialog.Show("Could not change Windows startup. Check Windows permissions and try again.", "Ivy Say · Startup");
                    return;
                }
            }
            try
            {
                // Mutate the freshly loaded object. Fields owned by other features (and future
                // fields) must survive even if they changed while Settings was open.
                existing.ShortcutKey = proposed.Key;
                existing.ShortcutModifiers = proposed.Modifiers;
                existing.ShortcutMode = proposed.Hold ? "Hold" : "Toggle";
                if (!proposed.Valid) existing.Shortcut = "";
                existing.UndoShortcutKey = proposedUndo.Key;
                existing.UndoShortcutModifiers = proposedUndo.Modifiers;
                existing.CommandShortcutKey = selectedCommandShortcut.Key;
                existing.CommandShortcutModifiers = selectedCommandShortcut.Modifiers;
                existing.StartOnLogin = StartOnLogin.IsChecked == true;
                existing.KeepMicrophoneReady = KeepMicrophoneReady.IsChecked == true;
                if (preRollEdited) existing.PreRollEnabled = PreRollEnabled.IsChecked == true;
                existing.CompressionKbps = Compression.SelectedIndex switch { 1 => 24, 2 => 32, 3 => 48, _ => 0 };
                existing.ShowSelectionBubble = ShowSelectionBubble.IsChecked == true;
                existing.QuickNotesFolder = chosenNotesFolder;
                if (existing.Language != selectedLanguage && SpeechLanguages.IsHint(selectedLanguage))
                    existing.RecentLanguages = SpeechLanguages.Remember(existing.RecentLanguages, selectedLanguage);
                existing.Language = selectedLanguage;
                existing.TranscriptionMode = selectedMode;
                existing.SpellingHints = SpellingHints.Text.Trim();
                existing.Microphone = (Microphone.SelectedItem as MicrophoneOption)?.DeviceName;
                existing.ShowVine = ShowVine.IsChecked == true;
                existing.ShowComparison = ShowComparison.IsChecked == true;
                existing.ComparisonSettingMigrated = true;
                existing.ShowTestingTools = ShowTestingTools.IsChecked == true;
                existing.DiagnosticsEnabled = DiagnosticsEnabled.IsChecked == true;
                bool shareNearby = ShareNearbyText.IsChecked == true;
                if (shareNearby != existing.ShareNearbyText) existing.NearbySharingChoiceMade = true;
                existing.ShareNearbyText = shareNearby;
                existing.Save();
            }
            catch
            {
                bool restored = true;
                if (previousStartup != null) { try { StartupRegistration.Restore(previousStartup, StartupKeyPath); } catch { restored = false; } }
                if (proposed != oldShortcut) ApplyShortcut?.Invoke(oldShortcut);
                if (selectedCommandShortcut != oldCommand) ApplyCommandShortcut?.Invoke(oldCommand);
                if (proposedUndo != oldUndo) ApplyUndoShortcut?.Invoke(oldUndo);
                IvyDialog.Show(restored ? "Could not save preferences." : "Could not save preferences or restore Windows startup. Check Windows startup settings.", "Ivy Say");
                return;
            }
            updatingPreRoll = true;
            try { PreRollEnabled.IsChecked = existing.PreRollEnabled; } finally { updatingPreRoll = false; }
            preRollEdited = false;
            LocalActivation.Observe(TranscriptionSetup.IsReady(existing, KeyStore.Exists));
            if (proposed != oldShortcut && proposed.Valid) Diagnostics.Record(DiagnosticKind.ShortcutSet, DiagnosticStage.Setup);
            selectedShortcut = proposed;
            RefreshStartupStatus(StartOnLogin.IsChecked == true);
            if (previousTranscriptionMode != selectedMode)
                Diagnostics.Record(DiagnosticKind.EngineChanged, DiagnosticStage.Setup,
                    model: selectedMode == TranscriptionModes.Local ? DiagnosticModel.WindowsSpeech : DiagnosticModel.Unknown);
            RefreshStatus();
            RefreshLocalSpeech();
            RefreshDiagnostics();
            SavedFeedback();
            PreferencesSaved?.Invoke(this, EventArgs.Empty);

        }
        catch { IvyDialog.Show("Could not save preferences.", "Ivy Say"); }
    }
    private void RefreshStartupStatus(bool enabled)
    {
        if (!enabled) { StartupStatus.Text = "Ivy Say is set not to start with Windows."; return; }
        try
        {
            var saved = StartupRegistration.Read(StartupKeyPath);
            string? expected = StartupCommand.ForExecutable(StartupExecutable ?? Environment.ProcessPath);
            StartupStatus.Text = expected != null && saved.Existed && saved.Value is string value && string.Equals(value, expected, StringComparison.OrdinalIgnoreCase)
                ? "Set for this account. Windows may also turn it off in its settings."
                : "Not set yet. Start Ivy Say from its normal install location once.";
        }
        catch { StartupStatus.Text = "Could not check Windows startup settings."; }
    }
    private void OpenHistory(object sender, RoutedEventArgs e) => OpenHistoryRequested?.Invoke();
    // The host owns the windows; this page only asks for them.
    internal Action? OpenHistoryRequested { get; set; }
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
        QuickNotesFolderLabel.Text = "Notes folder: " + folder + (string.IsNullOrWhiteSpace(configured) ? " (created for you)" : "");
    }
    private void OpenNotesFromSettings(object sender, RoutedEventArgs e)
    {
        if (OpenNotes == null) { IvyDialog.Show("The notes window is not available right now.", "Ivy Say"); return; }
        OpenNotes();
        LetGo();
    }
    // The same window, opened on the snippet action, so "make snippets from a note" is one path
    // from the settings page where snippets live.
    private void OpenNotesForSnippets(object sender, RoutedEventArgs e)
    {
        if (OpenNotesForSnippetsRequested == null) { OpenNotesFromSettings(sender, e); return; }
        OpenNotesForSnippetsRequested();
        LetGo();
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
    private void TestingToolsToggled(object sender, RoutedEventArgs e)
    {
        if (TestingTools == null) return;
        TestingTools.Visibility = ShowTestingTools.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SettingsTabChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SettingsTabs == null || GeneralSettingsSave == null || PersonalSettingsSave == null || e.Source != SettingsTabs) return;
        if (SettingsTabs.SelectedIndex == 4) RefreshDiagnostics();
        // Tabs are Start here · Extras · My words · Updates · Advanced. My words has its
        // own save and delete actions, so the shared Save button stands down there.
        bool wordsTab = SettingsTabs.SelectedIndex == 2;
        GeneralSettingsSave.Visibility = wordsTab ? Visibility.Collapsed : Visibility.Visible;
        PersonalSettingsSave.Visibility = wordsTab ? Visibility.Visible : Visibility.Collapsed;
        RefreshSaveState();
        // Every tab starts at its own top. One scroll region is shared by all five tabs, so
        // without this, scrolling halfway down Advanced and then opening Start here would land
        // in the middle of a page that has nothing above the fold to explain the offset.
        if (SettingsTabs.Template?.FindName("TabScroll", SettingsTabs) is ScrollViewer tabScroll) tabScroll.ScrollToTop();
        int selected = SettingsTabs.SelectedIndex;
        if (initialized && SettingsTabs.SelectedContent is FrameworkElement view)
            Lively.Page(view, previousSettingsTab >= 0 && selected < previousSettingsTab ? -1 : 1);
        previousSettingsTab = selected;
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
        // The Garden's header Bud holds the same state as this dot: a knot while something is
        // wrong or unsaved, a landed leaf when everything is saved. Two places, one meaning, and
        // the page owns the value so the shell never has to guess it.
        bool draft = HasCorrectionDraft();
        bool unsavedNow = settingsDirty || personalDirty;
        var next = draft ? IvyBudView.BudState.Knot : unsavedNow ? IvyBudView.BudState.Grow : IvyBudView.BudState.Leaf;
        if (SaveStateBud != next)
        {
            SaveStateBud = next;
            SaveStateChanged?.Invoke(this, next);
        }
    }
    private void BackToGarden(object sender, RoutedEventArgs e) => LetGo();

    private void TranscriptionModeChanged(object sender, SelectionChangedEventArgs e) => RefreshLocalSpeech();

    private void RefreshLocalSpeech()
    {
        if (LocalSpeechStatus == null || LocalSpeechList == null) return;
        var models = LocalSpeechModels.Installed();
        LocalSpeechStatus.Text = models.Count == 0
            ? "No Windows speech engine found. Add one in Windows settings, or use a Groq key."
            : $"{models.Count} Windows speech {(models.Count == 1 ? "engine" : "engines")} installed.";
        LocalSpeechList.Children.Clear();
        foreach (var model in models)
            LocalSpeechList.Children.Add(new TextBlock { Text = model.Display, Style = (Style)FindResource("HintText"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 1) });
    }

    private void RefreshLocalSpeechModels(object sender, RoutedEventArgs e) { LocalSpeechModels.Refresh(); RefreshLocalSpeech(); }

    private void OpenSpeechSettings(object sender, RoutedEventArgs e)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:speech") { UseShellExecute = true }); }
        catch { IvyDialog.Show("Open Windows Settings, then Time and language, then Speech.", "Ivy Say · Offline speech"); }
    }

    // The key fields are the one thing that used to hide behind an expander's header. A button
    // that says what it does is the same affordance without a control that looks like a label.
    private void ToggleKeySection(object sender, RoutedEventArgs e) => ShowKeyPanel(KeyPanel.Visibility != Visibility.Visible);
    private void ShowKeyPanel(bool open)
    {
        KeyPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        KeyToggle.Content = open ? "Hide key fields" : KeyStore.Exists ? "Change key" : "Add key";
        if (open) return;
        // Never leave a typed-but-unsaved key in the plaintext box once the panel is shut.
        if (VisibleApiKey.Visibility == Visibility.Visible)
        {
            ApiKey.Password = VisibleApiKey.Text; VisibleApiKey.Clear();
            VisibleApiKey.Visibility = Visibility.Collapsed; ApiKey.Visibility = Visibility.Visible; KeyVisibility.Content = "Show";
        }
    }

    // Asking to leave is asynchronous: the host may refuse while something is unsaved. The host
    // answers by calling Detach (via LetGo) once it is satisfied, so this is the only place the
    // page has to know about being put away.
    internal event EventHandler? Detached;
    internal event EventHandler? CloseRequested;
    private void LetGo() => CloseRequested?.Invoke(this, EventArgs.Empty);
    internal void Detach() => Detached?.Invoke(this, EventArgs.Empty);

    // The Garden can be asked to show a specific page, so "Manage words" lands on My words rather
    // than at the top of Start here.
    internal bool HasUnsavedChanges => initialized && (settingsDirty || personalDirty || HasCorrectionDraft());

    // What the page's own state means, in the shape the shell draws beside the title.
    internal IvyBudView.BudState SaveStateBud { get; private set; } = IvyBudView.BudState.Leaf;
    internal event EventHandler<IvyBudView.BudState>? SaveStateChanged;
    internal bool ConfirmDiscard() =>
        !HasUnsavedChanges || IvyDialog.Show("You have unsaved changes. Close without saving?", "Ivy Say", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;

    // Entering the page puts the caret somewhere sensible without scrolling the page away from
    // what the user asked for. Start here begins at the first control; every other page begins at
    // its own content, which the TabControl's own focus already does.
    internal void FocusFirstControl()
    {
        try
        {
            if (KeyPanel.Visibility == Visibility.Visible) { ApiKey.Focus(); return; }
            ShortcutCapture.Focus();
        }
        catch { /* Focus is a convenience; the page is fully usable without it. */ }
    }

    // The host owns the hotkey, so it owns whether the key above actually works. Reporting it here
    // means the page never shows a binding as fine while the app is saying it is taken.
    internal void ReportShortcutProblem(string? problem)
    {
        ShortcutProblem.Text = problem ?? "";
        TextDirection.Apply(ShortcutProblem, ShortcutProblem.Text);
        ShortcutProblem.Visibility = string.IsNullOrEmpty(problem) ? Visibility.Collapsed : Visibility.Visible;
    }

    internal void ReportRegistration(bool dictationRegistered, bool undoRegistered, bool commandRegistered)
    {
        ShortcutStatus.Text = dictationRegistered ? "Dictation shortcut registered with Windows." : "Dictation shortcut is not registered.";
        UndoStatus.Text = undoRegistered ? "Undo shortcut registered with Windows." : "Undo shortcut is not registered; choose another.";
        CommandShortcutStatus.Text = commandRegistered ? "Ask Ivy shortcut registered with Windows." : "Ask Ivy shortcut is not registered; choose another.";
    }

    internal void RefreshMicrophones()
    {
        try
        {
            var devices = AudioRecorder.EnumerateDevices();
            string signature = string.Join("|", devices.Select(d => d.Name));
            if (signature == microphoneSignature) return;
            if (string.IsNullOrEmpty(microphoneSignature)) { microphoneSignature = signature; return; }
            microphoneSignature = signature;
            RefreshMicrophoneList(null);
        }
        catch { /* The list keeps its previous contents. */ }
    }

    // The Garden's pages link straight to the tab that answers them. Naming pages by what the
    // user is trying to do, rather than by tab index, keeps that link readable from the caller.
    internal void MoveToPage(string page)
    {
        int index = page switch
        {
            "words" => 2,
            "updates" => 3,
            "advanced" => 4,
            // The mocks' drawer groups map here too, so "More" and "All settings" land where the
            // control they describe actually lives.
            "extras" => 1,
            _ => 0,
        };
        if (SettingsTabs != null && index < SettingsTabs.Items.Count) SettingsTabs.SelectedIndex = index;
    }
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
            // Quiet buttons: the row is the content, and two filled buttons on every line would
            // turn the list into a wall of green.
            var edit = new Button { Content = "Edit", Style = TryStyle("QuietButton"), ToolTip = "Edit " + heard };
            var remove = new Button { Content = "Remove", Style = TryStyle("QuietButton"), Margin = new Thickness(6, 0, 0, 0), ToolTip = "Remove " + heard };
            edit.Click += (_, _) => { editingHeard = heard; HeardInput.Text = heard; WrittenInput.Text = written; AddCorrectionButton.Content = "Update"; ShowCorrectionMessage("Editing this entry. Update it, or clear it to cancel."); HeardInput.Focus(); };
            remove.Click += (_, _) => { var current = Corrections.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(x => !string.Equals(x, line, StringComparison.Ordinal)).ToArray(); Corrections.Text = string.Join("\n", current); if (editingHeard == heard) ClearCorrectionDraft(); };
            Grid.SetColumn(edit, 1); Grid.SetColumn(remove, 2); row.Children.Add(label); row.Children.Add(edit); row.Children.Add(remove);
            // A correction is a leaf-shaped card, the same shape as every other row in the app.
            CorrectionCards.Children.Add(new Border { Background = Palette.Brush(Palette.Card), BorderBrush = Palette.Brush(Palette.Border), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(6, 4, 6, 4), Child = row, Margin = new Thickness(0, 0, 0, 6) });
        }
    }
    // Styles live in the merged theme, so a code-painted button asks for one by key. A missing
    // key must not throw: the default style is still a usable button.
    private Style? TryStyle(string key) => TryFindResource(key) as Style;
    // A correction can be quoted Arabic or Hebrew. The message follows its own text so an
    // inline error does not read as left-aligned English inside a right-to-left entry.
    private void ShowCorrectionMessage(string message)
    {
        CorrectionMessage.Text = message;
        TextDirection.Apply(CorrectionMessage, message);
    }
    private void ClearCorrectionDraft() { editingHeard = null; HeardInput.Clear(); WrittenInput.Clear(); AddCorrectionButton.Content = "Add"; CancelCorrectionEdit.Visibility = Visibility.Collapsed; ShowCorrectionMessage(""); RefreshSaveState(); }
    private void AddCorrection(object sender, RoutedEventArgs e)
    {
        string heard = HeardInput.Text.Trim(), written = WrittenInput.Text.Trim();
        if (heard.Contains("=>") || written.Contains("=>")) { ShowCorrectionMessage("Phrases cannot contain the correction separator."); return; }
        var lines = Corrections.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        if (editingHeard != null)
        {
            int index = lines.FindIndex(x => x.Split("=>", StringSplitOptions.None) is var parts && parts.Length == 2 && string.Equals(parts[0].Trim(), editingHeard, StringComparison.OrdinalIgnoreCase));
            if (index < 0) { ShowCorrectionMessage("That entry changed. Select it again before updating."); return; }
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
        catch (ArgumentException ex) { ShowCorrectionMessage(ex.Message); }
    }
    private void SavePersonalization(object sender, RoutedEventArgs e)
    {
        if (HasCorrectionDraft()) { ShowCorrectionMessage("Add or clear the current entry before saving."); SettingsTabs.SelectedIndex = 2; return; }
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
    private void RefreshStatus()
    {
        bool hasKey = KeyStore.Exists;
        var preferences = Preferences.Load();
        string mode = TranscriptionModes.Normalize(preferences.TranscriptionMode);
        bool localReady = LocalSpeechModels.CanHandle(preferences.Language);
        bool ready = TranscriptionSetup.IsReady(preferences, hasKey);
        bool localOnly = ready && mode == TranscriptionModes.Local;
        KeyStatus.Text = mode == TranscriptionModes.Local && !localReady
            ? "Offline speech is not installed for this language. Add it in Windows speech settings, or choose Auto or Cloud."
            : hasKey ? "A key is saved. Enter a new one to replace it."
            : localOnly ? "No key is needed for offline speech. Add one only for the cloud."
            : ready ? "Offline speech is ready. Add a key only to use the cloud as well."
            : "Paste your Groq key to start. It stays on this device.";
    }
    private void SaveKey(object sender, RoutedEventArgs e)
    {
        string key = (VisibleApiKey.Visibility == Visibility.Visible ? VisibleApiKey.Text : ApiKey.Password).Trim();
        if (key.Length < 10 || key.Length > 512 || key.Any(char.IsWhiteSpace) || key.Any(char.IsControl)) { IvyDialog.Show("Enter a valid Groq API key without spaces.", "Ivy Say"); return; }
        try { KeyStore.Save(key); LocalActivation.Observe(keyReady: true); Diagnostics.Record(DiagnosticKind.KeySaved, DiagnosticStage.Setup); ClearKeyEditors(); RefreshStatus(); ShowKeyPanel(false); IvyDialog.Show("Key saved securely.", "Ivy Say"); }
        catch { IvyDialog.Show("Couldn't save the key for this Windows account.", "Ivy Say"); }
    }
    private void RemoveKey(object sender, RoutedEventArgs e)
    {
        try { KeyStore.Delete(); ClearKeyEditors(); RefreshStatus(); ShowKeyPanel(true); }
        catch { IvyDialog.Show("Could not remove the saved key.", "Ivy Say"); }
    }
    // Quitting from the footer looked like closing the window and instead stopped dictation for
    // the rest of the day. The label now says what it does, and it asks once.
    internal Action? Exit { get; set; }
    private void Quit(object sender, RoutedEventArgs e)
    {
        if (settingsDirty || personalDirty)
        {
            if (IvyDialog.Show("You have unsaved changes. Quit anyway?", "Ivy Say · Quit", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        }
        else if (IvyDialog.Show("Quit Ivy Say? Dictation stops until you start it again.", "Ivy Say · Quit", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        // The host owns the application lifetime. Without one (a bare page in a harness), quitting
        // still has to mean quitting rather than silently doing nothing.
        if (Exit != null) Exit();
        else Application.Current?.Shutdown();
    }

    // Escape belongs to the Garden now: it closes the drawer, then the Settings page, then the
    // window, and it must not do any of that while a shortcut is being captured.
    internal bool IsCapturingShortcut => capturingShortcut || capturingUndo || capturingCommand;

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
            : updates.DisabledReason);
        sb.Append(" Last checked: ").Append(lastUpdateCheck.HasValue ? lastUpdateCheck.Value.ToString("t", System.Globalization.CultureInfo.CurrentCulture) : "on startup").Append('.');
        if (DownloadUpdateButton.Visibility == Visibility.Visible)
            sb.Append(" An update is ready. Close this and leave Ivy Say alone a moment.");
        if (AutomaticUpdates.HasRecentFailure()) sb.Append(" The last update failed. It retries tomorrow, or reinstall from the official release.");
        // Surface why an automatic check produced nothing, instead of implying success.
        if (LastUpdateProblem?.Invoke() is { Length: > 0 } problem) sb.Append(" Last check: ").Append(problem);
        // An install that fails is different from a check that finds nothing, and the old text
        // conflated the two: the failure was swallowed and the app simply kept running.
        if (LastInstallProblem?.Invoke() is { Length: > 0 } install) sb.Append(" Install: ").Append(install).Append(" It retries after the pause; a manual check can retry sooner. If it keeps failing, reinstall from the release page.");
        return sb.ToString();
    }

    private void RefreshUpdateStatus()
    {
        using var updates = new AutomaticUpdates();
        UpdateStatus.Text = UpdateDescription(updates);
    }

    internal Func<string>? DiagnosticsRuntimeStatus { get; set; }
    internal Func<Task<string>>? TestMicrophone { get; set; }
    private string DiagnosticsReport(bool includeDeviceName)
    {
        var p = Preferences.Load();
        var b = new System.Text.StringBuilder();
        b.AppendLine("Ivy Say " + AppVersion.Stamp);
        b.AppendLine("Windows " + Environment.OSVersion.Version + " · " + System.Runtime.InteropServices.RuntimeInformation.OSArchitecture);
        b.AppendLine("Install: " + SupportInstallKind());
        b.AppendLine("Key: " + (KeyStore.Exists ? "saved" : "not saved"));
        b.AppendLine(DiagnosticsRuntimeStatus?.Invoke() ?? "Shortcut and update status: unavailable in this window");
        b.AppendLine("Microphone: " + (includeDeviceName ? (string.IsNullOrWhiteSpace(p.Microphone) ? DefaultMicrophoneName() : p.Microphone) : (string.IsNullOrWhiteSpace(p.Microphone) ? "Windows default" : "custom device (name omitted)")));
        b.AppendLine("Last microphone: " + DescribeDiagnostic(Diagnostics.LastMicrophone));
        b.AppendLine("Last dictation: " + DescribeDiagnostic(Diagnostics.LastDictation));
        var failures = Diagnostics.RecentFailures();
        b.AppendLine("Recent failures: " + (failures.Count == 0 ? "none recorded" : ""));
        foreach (var item in failures) b.AppendLine("  " + DescribeDiagnostic(item));
        b.AppendLine("Diagnostic history: " + (p.DiagnosticsEnabled ? "on" : "off") + ". Nothing is uploaded automatically.");
        var latency = LatencySummary.From(Diagnostics.Recent().Where(x => x.Kind == DiagnosticKind.OutputLatency && x.DurationMs.HasValue).Select(x => x.DurationMs!.Value));
        b.AppendLine(latency is { } summary
            ? $"Stop-to-insertion: p50 {summary.P50} ms, p95 {summary.P95} ms ({summary.Count} local samples)."
            : "Stop-to-insertion: no local samples recorded.");
        if (LocalActivation.Read() is { } activation)
        {
            b.AppendLine("Local activation since opt-in: started " + activation.StartedUtc.ToString("yyyy-MM-dd") +
                "; key " + (activation.KeyReadyUtc.HasValue ? "observed" : "not observed") +
                "; first dictation " + (activation.FirstDictationUtc.HasValue ? "observed" : "not observed") +
                "; return after 7 days " + (activation.ReturnedDay7Utc.HasValue ? "observed" : "not observed"));
        }
        if (includeDeviceName)
        {
            b.AppendLine("Last 20 state transitions (duration is time in the previous state):");
            foreach (var item in Diagnostics.RecentTransitions()) b.AppendLine("  " + DescribeDiagnostic(item));
            b.AppendLine("Local event history (review before sharing):");
            foreach (var item in Diagnostics.Recent()) b.AppendLine("  " + DescribeDiagnostic(item));
        }
        return b.ToString();
    }
    private static string DescribeDiagnostic(DiagnosticEvent? e)
    {
        if (e == null) return "not recorded";
        return $"{e.TimestampUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss} · {e.Kind} · {e.Stage} · {e.Error}" +
            (e.HttpStatus is int code ? $" HTTP {code}" : "") + (e.DurationMs is long duration ? $" · {duration} ms" : "") +
            (e.Model != DiagnosticModel.Unknown ? " · model " + e.Model : "") + (e.MicrophoneFault != DiagnosticMicrophoneFault.None ? " · microphone " + e.MicrophoneFault : "") +
            (e.ExceptionTypes != null ? " · " + e.ExceptionTypes : "") + (e.StackHash != null ? " · stack " + e.StackHash : "");
    }
    private static string DefaultMicrophoneName()
    {
        try
        {
            using var devices = new NAudio.CoreAudioApi.MMDeviceEnumerator();
            using var device = devices.GetDefaultAudioEndpoint(NAudio.CoreAudioApi.DataFlow.Capture, NAudio.CoreAudioApi.Role.Multimedia);
            return "Windows default: " + device.FriendlyName;
        }
        catch { return "Windows default (name unavailable)"; }
    }
    private static string SupportInstallKind()
    {
        try
        {
            int length = 0;
            if (GetCurrentPackageFullName(ref length, null) == 122) return "Windows package";
            string? directory = System.IO.Path.GetDirectoryName(Environment.ProcessPath);
            return directory != null && System.IO.File.Exists(System.IO.Path.Combine(directory, "unins000.exe")) ? "per-user installer" : "portable or development";
        }
        catch { return "unknown"; }
    }
    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int GetCurrentPackageFullName(ref int packageFullNameLength, System.Text.StringBuilder? packageFullName);
    internal void RefreshDiagnostics()
    {
        try { DiagnosticsStatus.Text = DiagnosticsReport(includeDeviceName: false); }
        catch { DiagnosticsStatus.Text = "Status is temporarily unavailable."; }
    }
    private void CopyDiagnostics(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText(DiagnosticsReport(includeDeviceName: true)); DiagnosticsAction.Text = "Copied with microphone name. Review before sharing."; }
        catch { DiagnosticsAction.Text = "Could not copy diagnostics."; }
    }
    private void SaveDiagnostics(object sender, RoutedEventArgs e)
    {
        try
        {
            var dialog = new Microsoft.Win32.SaveFileDialog { Title = "Save diagnostics for support", Filter = "Text file (*.txt)|*.txt", FileName = "ivy-diagnostics.txt", AddExtension = true };
            if (dialog.ShowDialog() != true) return;
            System.IO.File.WriteAllText(dialog.FileName, DiagnosticsReport(includeDeviceName: true), System.Text.Encoding.UTF8);
            DiagnosticsAction.Text = "Saved with microphone name. Review before attaching.";
        }
        catch { DiagnosticsAction.Text = "Could not save diagnostics."; }
    }
    private void OpenGroqStatus(object sender, RoutedEventArgs e)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://status.groq.com/") { UseShellExecute = true }); }
        catch { DiagnosticsAction.Text = "Could not open Groq status."; }
    }
    private void OpenUpdateStatus(object sender, RoutedEventArgs e)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://www.githubstatus.com/") { UseShellExecute = true }); }
        catch { DiagnosticsAction.Text = "Could not open GitHub status."; }
    }
    private void OpenDiagnosticsFolder(object sender, RoutedEventArgs e)
    {
        try { System.IO.Directory.CreateDirectory(Diagnostics.DirectoryPath); System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Diagnostics.DirectoryPath) { UseShellExecute = true }); }
        catch { DiagnosticsAction.Text = "Could not open the diagnostics folder."; }
    }
    private void ClearDiagnostics(object sender, RoutedEventArgs e)
    {
        try { Diagnostics.Clear(); DiagnosticsAction.Text = "Diagnostic history cleared."; RefreshDiagnostics(); }
        catch { DiagnosticsAction.Text = "Could not clear diagnostic history."; }
    }
    private async void TestMicrophoneNow(object sender, RoutedEventArgs e)
    {
        if (TestMicrophone == null) { DiagnosticsAction.Text = "Microphone test is unavailable."; return; }
        TestMicrophoneButton.IsEnabled = false;
        try { DiagnosticsAction.Text = "Testing microphone…"; DiagnosticsAction.Text = await TestMicrophone(); }
        catch { DiagnosticsAction.Text = "Microphone test failed."; }
        finally { TestMicrophoneButton.IsEnabled = true; RefreshDiagnostics(); }
    }
    private void CheckUpdatesFromDiagnostics(object sender, RoutedEventArgs e) => CheckForUpdatesNow(sender, e);
    private void OpenSupportReport(object sender, RoutedEventArgs e)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://github.com/vish-io/Ivy-say-v0.1/issues/new?template=bug_report.yml") { UseShellExecute = true }); }
        catch { DiagnosticsAction.Text = "Could not open the support page."; }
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
            var problem = LastUpdateProblem?.Invoke();
            updateResult = found
                ? problem is { Length: > 0 } ? "An update is ready, but the latest check failed: " + problem : "A newer version is ready to install."
                : problem is { Length: > 0 } ? problem : "You have the latest version.";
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
            RefreshDiagnostics();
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
