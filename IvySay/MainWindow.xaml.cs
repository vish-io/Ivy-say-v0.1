using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Win32;
using Forms = System.Windows.Forms;
using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;
using System.Text;

namespace IvySay;
public partial class MainWindow : Window
{
    private readonly GroqDictationProvider provider;
    private readonly SessionCoordinator session;
    private readonly CancellationTokenSource lifetime = new();
    private AudioRecorder? recorder;
    private ChunkedTranscription? chunkSession;
    private CancellationTokenSource? recordingCancellation;
    private Preferences? recordingPreferences;
    private PersonalizationData? recordingPersonal;
    private string? recordingKey;
    private Task<string?>? recordingAppName;
    private Task<NearbyContextReader.Snapshot?>? recordingNearby;
    private Task<HistoryFieldSafety.Target?>? recordingHistoryTarget;
    private long recordingHistoryGeneration;
    private IInputElement? settingsTargetElement;
    // Set while dictating into the notes window: the finished text is written into the note that
    // is open, at the caret, instead of being pasted into another application.
    private Action<string>? noteInsertTarget;
    private readonly DispatcherTimer levelTimer = new() { Interval = TimeSpan.FromMilliseconds(80) };
    private readonly DispatcherTimer chunkTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private IntPtr target;
    private IntPtr targetControl;
    private uint targetProcessId;
    private string? pillVisualState;
    private string shortcutLabel = "Ctrl + Win + Space";
    private bool busy => session.Busy;
    private bool hotkeyRegistered;
    private bool startupRegistrationFailed;
    private bool selectionHotkeyRegistered, menuHotkeyRegistered, notesHotkeyRegistered;
    private bool quickNoteHotkeyRegistered, modeHotkeyRegistered, commandHotkeyRegistered, recordingQuickNote, recordingVoiceCommand;
    private const int quickNoteHotkeyId = 9193, modeHotkeyId = 9194, commandHotkeyId = 9195;
    private const int selectionHotkeyId = 9192, menuHotkeyId = 9196, notesHotkeyId = 9197;
    private int selectionLookupActive;
    private int learningGeneration;
    private int hotkeyId = 1;
    private ShortcutBinding currentShortcut;
    private HoldShortcut? holdShortcut;
    private bool holdSession, holdReleased;
    private bool shortcutCapture;
    private SettingsWindow? settings;
    private NotificationArea? notificationArea;
    private (string Text, string Explanation, bool AllowUnsafeCopy)? pendingRecovery;
    private HwndSource? source;
    private readonly DispatcherTimer idleHideTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    // 80 ms is imperceptible to the user and costs nothing: the check is one GetCursorPos call.
    private readonly DispatcherTimer hoverTimer = new() { Interval = TimeSpan.FromMilliseconds(80) };
    // Whether the pointer is currently holding the pill open. Separate from islandExpanded, so a
    // dictation that starts while hovering still drives the shape normally.
    private bool hoverExpanded;
    private readonly DispatcherTimer historyCleanupTimer = new() { Interval = TimeSpan.FromHours(1) };
    // Holds the recording endpoint open so Windows cannot suspend it while Ivy Say sits idle.
    // Without this, the first press after a few quiet minutes reliably failed: the endpoint had
    // been powered down and the handle Ivy Say opened on demand could not wake it.
    private readonly MicrophoneKeeper microphoneKeeper = new();
    private readonly DispatcherTimer keeperTimer = new() { Interval = TimeSpan.FromMinutes(1) };
    private readonly AutomaticUpdates updater = new();
    // The last update problem, shown in Settings. A failed check must never be reported as
    // "up to date": that is what hid five broken releases.
    internal string? LastUpdateProblem => updater.LastProblem;
    // Two hand-offs, not one. checkedUpdate is a verified, published result: it is safe for the
    // settings window or the install path to consume. stagedUpdate is the single owner of the
    // downloaded file, set only when checkedUpdate is null. Before this split, a background check
    // that completed just as the user pressed "Check for updates" overwrote the download the user
    // had just requested, with a null, while the awaiting caller still reported success.
    private AutomaticUpdates.Staged? checkedUpdate;
    private AutomaticUpdates.Staged? stagedUpdate;
    private bool updateCheckRunning, updateApplying;
    // A check that missed because macOS/user activity changed under it is retried at once rather
    // than waiting for the next three-minute tick.
    private bool updateCheckAgain;
    private readonly DispatcherTimer updateCheckTimer = new() { Interval = TimeSpan.FromMinutes(3) };
    // Polled more often than the idle threshold, so a pause of just over fifteen seconds is enough
    // to be noticed; a 15 s poll against a 15 s gate would need thirty seconds of quiet in the
    // worst case and would read as "it still never installs".
    private readonly DispatcherTimer updateInstallTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly DispatcherTimer recordingTimer = new() { Interval = TimeSpan.FromSeconds(115) };
    public MainWindow(bool startupLaunch = false) : this(startupLaunch, null, null, null) { }
    internal MainWindow(bool startupLaunch, ITranscriber? transcriber, IFormatter? formatter, ITextInserter? inserter)
    {
        provider = new GroqDictationProvider();
        session = new SessionCoordinator(transcriber ?? provider, formatter ?? provider, inserter ?? new WindowsTextInserter());
        InitializeComponent();
        // The tray icon must exist before anything that can be slow or throw, and the pill
        // fallback is wired into it so a broken pill never strands the user.
        try { notificationArea = new NotificationArea(ShowSettings, () => Application.Current.Shutdown(), RecoverLast, ChangeMode, () => pendingRecovery != null, () => FormattingModes.Label(Preferences.Load().FormattingMode), ShowRecoveryMenu, ToggleNotes); }
        catch { notificationArea = null; } // Do not hide the only UI if the tray icon cannot be created.
        double startAnchor = SystemParameters.WorkArea.Left + SystemParameters.WorkArea.Width / 2;
        try
        {
            var savedPreferences = Preferences.Load();
            // A saved anchor from a monitor that no longer exists is clamped, not honoured.
            if (savedPreferences.PillAnchorX is double saved && !double.IsNaN(saved)) startAnchor = saved;
        }
        catch { }
        PinToTopEdge(startAnchor, SystemParameters.WorkArea);
        levelTimer.Tick += (_, _) =>
        {
            if (recorder == null || !InputMeter.IsVisible) return;
            InputMeter.Level = recorder.Level;
            // While the room is quiet the bars still move gently: a dead meter reads as a dead app.
            if (Lively.MotionAllowed) InputMeter.Repaint();
        };
        chunkTimer.Tick += (_, _) => { if (recorder != null && recordingPreferences?.EnableChunking == true) chunkSession?.Update(recorder.SnapshotPcm()); };
        recordingTimer.Tick += async (_, _) => { recordingTimer.Stop(); if (recorder != null) await ToggleAsync(); };
        historyCleanupTimer.Tick += (_, _) => _ = CleanupHistoryAsync();
        historyCleanupTimer.Start();
        _ = CleanupHistoryAsync();
        // Deleted notes are kept for a week, then removed, so Trash does not grow forever.
        try { Task.Run(() => NotesStore.CleanTrash(null, TimeSpan.FromDays(7))); } catch { }
        SourceInitialized += OnSourceInitialized;
        hoverTimer.Tick += (_, _) => PollPillHover();
        idleHideTimer.Tick += (_, _) =>
        {
            idleHideTimer.Stop();
            if (recorder != null || busy) return; // Still working: the status path reschedules.
            // A pointer resting near the bar is the user looking at it. Do not pull it back down
            // from under them; the hover poll re-arms this when the pointer leaves.
            if (hoverExpanded) return;
            // Resting comes first: a finished dictation shrinks back to the bar, and only a
            // user who asked for "hide when idle" never sees it happen.
            if (islandExpanded) ApplyIslandShape(false, animate: true);
            if (PillVisibilityPolicy.ShouldHide(Preferences.Load().HidePillWhenIdle, hotkeyRegistered, recorder != null, busy, settings?.IsVisible == true, notificationArea != null)) Hide();
        };
        // Whenever nothing is recording, make sure the endpoint is held open. Cheap: it only
        // reopens when the handle is gone or the user changed the saved device.
        keeperTimer.Tick += (_, _) =>
        {
            if (recorder != null || busy) return;
            var preferences = Preferences.Load();
            if (!preferences.KeepMicrophoneReady) { microphoneKeeper.Stop(); return; }
            microphoneKeeper.EnsureRunning(preferences.Microphone);
        };
        updateCheckTimer.Tick += (_, _) => _ = TickUpdateCheckAsync();
        updateInstallTimer.Tick += (_, _) => TryApplyUpdate();
        Loaded += (_, _) =>
        {
            // Warm the microphone as soon as the app is usable, and again whenever the user
            // picks a different input, so the first press after any idle period just works.
            hoverTimer.Start();
            var loaded = Preferences.Load();
            if (loaded.KeepMicrophoneReady) microphoneKeeper.Start(loaded.Microphone);
            keeperTimer.Start();
            PillSurface.UpdateLayout();
            // Always appear expanded for a moment on every launch, so the version and build
            // are readable. Then rest in the natural shape.
            ApplyIslandShape(true, animate: false);
            // Shortcut registration happens in OnSourceInitialized; settle the shape after it.
            Dispatcher.BeginInvoke(new Action(() => UpdateIslandShape(animate: false)), DispatcherPriority.Loaded);
            if (updater.Enabled) { updateCheckTimer.Start(); updateInstallTimer.Start(); _ = CheckForUpdatesAsync(); }
            if (!KeyStore.Exists) ShowSettings();
            else if (startupRegistrationFailed) ShowPill();
            // A sign-in launch used to hide the bar, on the theory that nobody wants a new
            // window after logging in. Hiding it was removed as an option, so leaving it hidden
            // here would be the same behaviour by a different door. The bar rests collapsed on
            // the top edge instead, and ExpandOnLaunch (above) still shows the version first.
            else ScheduleIdleHide();
        };
        Closed += (_, _) => { updateCheckTimer.Stop(); updateInstallTimer.Stop(); if (stagedUpdate != null) AutomaticUpdates.DeleteStage(stagedUpdate.Directory); updater.Dispose(); levelTimer.Stop(); keeperTimer.Stop(); microphoneKeeper.Dispose(); notificationArea?.Dispose(); holdShortcut?.Dispose(); idleHideTimer.Stop(); StopMorph(); hoverTimer.Stop(); recordingTimer.Stop(); chunkTimer.Stop(); historyCleanupTimer.Stop(); DictationHistory.Invalidate(); lifetime.Cancel(); recordingCancellation?.Cancel(); recorder?.Dispose(); if (hotkeyRegistered && source != null) Native.UnregisterHotKey(source.Handle, hotkeyId); if (selectionHotkeyRegistered && source != null) Native.UnregisterHotKey(source.Handle, selectionHotkeyId); if (quickNoteHotkeyRegistered && source != null) Native.UnregisterHotKey(source.Handle, quickNoteHotkeyId); if (modeHotkeyRegistered && source != null) Native.UnregisterHotKey(source.Handle, modeHotkeyId); if (commandHotkeyRegistered && source != null) Native.UnregisterHotKey(source.Handle, commandHotkeyId); if (menuHotkeyRegistered && source != null) Native.UnregisterHotKey(source.Handle, menuHotkeyId); SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged; source?.RemoveHook(Hook); provider.Dispose(); lifetime.Dispose(); };
    }
    // See UpdateSchedule: the interval widens while nothing changes and retries quickly after a
    // transient failure.
    private DateTime lastUpdateCheckUtc = DateTime.UtcNow;
    private int quietUpdateChecks;
    private async Task TickUpdateCheckAsync()
    {
        if (stagedUpdate != null) return; // Downloaded: the install timer is what matters now.
        var interval = UpdateSchedule.Interval(quietUpdateChecks, updateCheckAgain);
        if (!UpdateSchedule.Due(lastUpdateCheckUtc, DateTime.UtcNow, interval)) return;
        updateCheckAgain = false;
        await CheckForUpdatesAsync();
        lastUpdateCheckUtc = DateTime.UtcNow;
        quietUpdateChecks = UpdateSchedule.NextQuietCount(quietUpdateChecks, stagedUpdate != null);
    }
    // Anything the user does means they are present: poll at the base interval again. The elapsed
    // time is kept, so opening the menu repeatedly does not fire a GitHub check each time — it only
    // stops the quiet back-off.
    private void WakeUpdateCheck() => quietUpdateChecks = 0;
    private async Task CheckForUpdatesAsync(bool manual = false)
    {
        if (updateCheckRunning || !updater.Enabled) return;
        // The file is already downloaded and verified: nothing to fetch, so the check must report
        // success rather than silently doing nothing (which read as "no update found").
        if (stagedUpdate != null) { checkedUpdate = stagedUpdate; return; }
        updateCheckRunning = true;
        try
        {
            if (manual) AutomaticUpdates.ClearFailure();
            var staged = await Task.Run(() => updater.CheckAsync(lifetime.Token), lifetime.Token);
            if (lifetime.IsCancellationRequested) { if (staged != null) AutomaticUpdates.DeleteStage(staged.Directory); return; }
            if (staged == null) { checkedUpdate = null; return; }
            // Never take the file from an install that is already running, and never discard a
            // verified download just because this check finished second.
            if (updateApplying) { checkedUpdate = staged; return; }
            if (stagedUpdate == null) { stagedUpdate = staged; checkedUpdate = staged; }
            else { AutomaticUpdates.DeleteStage(staged.Directory); checkedUpdate = stagedUpdate; }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Retry next check; never disrupt dictation on a network or signature failure.
            // A transient failure must not turn into a permanent no-update verdict, so the retry is
            // scheduled from the failure itself rather than from the fixed three-minute timer.
            updateCheckAgain = true;
        }
        finally { updateCheckRunning = false; }
    }
    // Returns true when the check completed and a signed newer version is staged.
    private async Task<bool> CheckForUpdatesFromSettingsAsync()
    {
        if (!updater.Enabled) return false;
        if (stagedUpdate == null) await CheckForUpdatesAsync(manual: true);
        return (stagedUpdate ?? checkedUpdate) != null;
    }
    private async Task<bool> DownloadUpdateFromSettingsAsync()
    {
        if (!updater.Enabled) return false;
        if (stagedUpdate == null) await CheckForUpdatesAsync(manual: true);
        if (stagedUpdate == null) return false;
        // Adopt a verified download this window did not make, so the install path owns exactly
        // the file Settings just told the user was ready.
        checkedUpdate = null;
        // Installation waits until Settings closes, because Ivy only restarts when no
        // other window is open. That is stated in the settings text.
        return true;
    }
    private bool AnyOtherIvyWindowOpen() => Application.Current.Windows.OfType<Window>().Any(w => w != this && w.IsVisible);
    private bool CanApplyUpdate() => CanApplyUpdate(AutomaticUpdates.UserIdle());
    private bool CanApplyUpdate(bool idle) => UpdatePolicy.CanInstall(stagedUpdate != null && !updateApplying, busy, recorder != null, holdSession, shortcutCapture, pendingRecovery != null,
        AnyOtherIvyWindowOpen() || MenuOpen(), idle);
    // The install pass. Two faults made updates stop arriving for some users:
    //   1. It required a full untouched minute of the whole machine, polled every fifteen seconds.
    //      Someone who types, dictates or moves the mouse more often than once a minute never
    //      presented a qualifying moment, so a verified installer sat in the temp folder and was
    //      never used. The threshold is now fifteen seconds, and the poll runs every five, so an
    //      ordinary pause is enough. What still protects a dictation is UpdatePolicy: no recording,
    //      no processing, no recovery text, no open Ivy window, no open menu.
    //   2. A throw from the helper was swallowed into an anonymous "retry later", so a machine
    //      whose install always failed looked like a machine that merely never found an update.
    //      The reason is kept and shown in Settings.
    private async void TryApplyUpdate()
    {
        if (!CanApplyUpdate()) return;
        updateApplying = true;
        AutomaticUpdates.Helper? helper = null;
        try
        {
            helper = await updater.PrepareApplyAsync(stagedUpdate!, lifetime.Token);
            updateApplying = false;
            // A recording, window or in-app activity may have started during helper startup.
            if (!CanApplyUpdate(idle: true)) { helper.Cancel(); return; }
            helper.Commit();
            stagedUpdate = null; // The updater owns this staged file after commit.
            checkedUpdate = null;
            Application.Current.Shutdown();
        }
        catch (Exception ex)
        {
            lastInstallProblem = ex is OperationCanceledException ? null : DescribeInstallProblem(ex);
            helper?.Cancel(); /* Keep the running app and retry later. */
        }
        finally { updateApplying = false; }
    }
    // Shown in Settings next to the check result: an install that fails every time must say so.
    private string? lastInstallProblem;
    internal string? LastInstallProblem => lastInstallProblem;
    private static string DescribeInstallProblem(Exception ex) => ex switch
    {
        TimeoutException => "The updater did not start in time, so the install was cancelled.",
        UnauthorizedAccessException => "Windows blocked the updater from writing to the install folder.",
        InvalidOperationException when ex.Message.Contains("start", StringComparison.OrdinalIgnoreCase) => "The updater could not be started, so the install was cancelled.",
        _ => "The update could not be started; Ivy Say kept running unchanged."
    };
    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
        source.AddHook(Hook);
        // Load once into the encrypted store's in-memory cache; failures are surfaced when used.
        try { PersonalizationStore.Load(); } catch { }
        selectionHotkeyRegistered = Native.RegisterHotKey(source.Handle, selectionHotkeyId, Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_WIN | Native.MOD_NOREPEAT, 0x44);
        quickNoteHotkeyRegistered = Native.RegisterHotKey(source.Handle, quickNoteHotkeyId, Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_WIN | Native.MOD_NOREPEAT, 0x4E);
        modeHotkeyRegistered = Native.RegisterHotKey(source.Handle, modeHotkeyId, Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_WIN | Native.MOD_NOREPEAT, 0x4D);
        commandHotkeyRegistered = Native.RegisterHotKey(source.Handle, commandHotkeyId, Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_WIN | Native.MOD_NOREPEAT, 0x56);
        // The way back in when the pill is hidden, off screen or not rendering at all.
        menuHotkeyRegistered = Native.RegisterHotKey(source.Handle, menuHotkeyId, RecoveryAccess.MenuModifiers, RecoveryAccess.MenuKey);
        // Notes get their own shortcut, so opening them never depends on the pill, the tray, or
        // finding a menu. Ctrl+Alt+Win+W: N is already taken by the Quick Notes recording shortcut,
        // and two registrations of the same key would silently mean only one of them ever fires.
        notesHotkeyRegistered = Native.RegisterHotKey(source.Handle, notesHotkeyId, Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_WIN | Native.MOD_NOREPEAT, 0x57);
        bool preferencesReadable = Preferences.TryLoad(out var preferences);
        // Startup is fixed behaviour now: every signed-in launch is registered, and a Windows
        // block is reported rather than silently accepted.
        if (preferencesReadable) { try { StartupRegistration.Set(ProductDefaults.StartOnLogin); } catch { startupRegistrationFailed = true; } }
        else startupRegistrationFailed = true;
        currentShortcut = ShortcutBinding.From(preferences);
        string? error = ConfigureShortcut(currentShortcut, true);
        if (error != null) SetStatus("Shortcut taken", "Open Settings and choose another shortcut", PillState.Problem);
        else if (startupRegistrationFailed) SetStatus("Startup blocked", "Windows blocked starting with Windows; see Settings", PillState.Problem);
        else SetStatus("Ready", !selectionHotkeyRegistered || !quickNoteHotkeyRegistered || !modeHotkeyRegistered || !commandHotkeyRegistered ? "One shortcut is in use by another app" : shortcutLabel, PillState.Idle);
        EnsurePillReachable();
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
    }
    private string? ConfigureShortcut(ShortcutBinding next, bool force = false)
    {
        if (source == null || !next.Valid) return "Choose a valid key along with any desired modifiers.";
        if (!force && (busy || recorder != null || holdSession)) return "Finish the current dictation before changing its shortcut.";
        if (!force && next == currentShortcut && hotkeyRegistered) return null;
        HoldShortcut? newHook = null;
        int nextId = hotkeyId == 1 ? 2 : 1;
        try
        {
            if (next.Hold)
                newHook = new HoldShortcut(next, () => !busy && recorder == null && !holdSession && !shortcutCapture && !recordingQuickNote, () => { var captured = Native.CaptureForeground(); Dispatcher.BeginInvoke(new Action(() => HoldPressed(captured))); }, () => Dispatcher.BeginInvoke(new Action(HoldReleased)));
            else if (!Native.RegisterHotKey(source.Handle, nextId, next.Modifiers | Native.MOD_NOREPEAT, (uint)next.Key))
                return "Windows could not register this shortcut. It may be reserved or already in use; choose another. Your previous shortcut remains active.";
        }
        catch (Exception) { newHook?.Dispose(); return "Windows could not enable hold-to-speak. Your previous shortcut remains active."; }
        if (hotkeyRegistered && !currentShortcut.Hold) Native.UnregisterHotKey(source.Handle, hotkeyId);
        holdShortcut?.Dispose(); holdShortcut = newHook;
        currentShortcut = next; hotkeyId = nextId; hotkeyRegistered = true;
        shortcutLabel = SettingsWindow.ShortcutLabel(next);
        return null;
    }
    private void CaptureChanged(bool capturing)
    {
        shortcutCapture = capturing;
        if (capturing)
        {
            if (source != null && hotkeyRegistered && !currentShortcut.Hold) Native.UnregisterHotKey(source.Handle, hotkeyId);
            holdShortcut?.Dispose(); holdShortcut = null; hotkeyRegistered = false;
        }
        else if (ConfigureShortcut(currentShortcut, true) != null)
        {
            hotkeyRegistered = false; ShowPill(); SetStatus("Shortcut taken", "Choose another shortcut in Settings", PillState.Problem);
        }
    }
    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == 0x0021) { handled = true; return new IntPtr(3); } // WM_MOUSEACTIVATE: interact without stealing the dictation target.
        if (msg == Native.WM_HOTKEY && wParam.ToInt32() == commandHotkeyId && commandHotkeyRegistered && !shortcutCapture)
        {
            handled = true;
            if (!busy && (recorder == null || recordingVoiceCommand)) _ = ToggleAsync(default, voiceCommand: true);
            else if (recorder != null) SetStatus("One at a time", "Voice commands use a separate recording", PillState.Problem);
            return IntPtr.Zero;
        }
        if (msg == Native.WM_HOTKEY && wParam.ToInt32() == quickNoteHotkeyId && quickNoteHotkeyRegistered && !shortcutCapture)
        {
            handled = true;
            if (!busy && (recorder == null || recordingQuickNote)) _ = ToggleAsync(default, true);
            else if (recorder != null) SetStatus("One at a time", "Quick Notes is a separate recording", PillState.Problem);
            return IntPtr.Zero;
        }
        if (msg == Native.WM_HOTKEY && wParam.ToInt32() == notesHotkeyId && notesHotkeyRegistered)
        {
            handled = true;
            Dispatcher.BeginInvoke(new Action(ToggleNotes));
            return IntPtr.Zero;
        }
        if (msg == Native.WM_HOTKEY && wParam.ToInt32() == menuHotkeyId && menuHotkeyRegistered)
        {
            handled = true;
            Dispatcher.BeginInvoke(new Action(ShowRecoveryMenu));
            return IntPtr.Zero;
        }
        if (msg == Native.WM_HOTKEY && wParam.ToInt32() == modeHotkeyId && modeHotkeyRegistered && !shortcutCapture)
        { handled = true; ChangeMode(); return IntPtr.Zero; }
        if (msg == Native.WM_HOTKEY && wParam.ToInt32() == selectionHotkeyId && selectionHotkeyRegistered && !shortcutCapture)
        {
            handled = true;
            if (!busy && recorder == null) _ = AddSelectionAsync(Native.CaptureForeground());
            return IntPtr.Zero;
        }
        if (msg == Native.WM_HOTKEY && wParam.ToInt32() == hotkeyId && !currentShortcut.Hold && !shortcutCapture) { handled = true; if ((recordingQuickNote || recordingVoiceCommand) && recorder != null) { SetStatus("Finish current recording", recordingVoiceCommand ? "Press the command shortcut again to finish" : "Press the note shortcut again to finish", PillState.Problem); return IntPtr.Zero; } var captured = recorder == null && !busy ? Native.CaptureForeground() : default; _ = ToggleAsync(captured); }
        return IntPtr.Zero;
    }
    private async Task AddSelectionAsync((IntPtr Window, uint ProcessId) captured)
    {
        if (settings?.IsVisible == true)
        {
            IvyDialog.Show("Close Settings before adding a selection, so unsaved edits are not overwritten.", "Ivy Say");
            return;
        }
        if (Interlocked.Exchange(ref selectionLookupActive, 1) != 0) return;
        string? value = null;
        var lookup = Task.Run(() => { try { return SelectionReader.Read(captured); } finally { Interlocked.Exchange(ref selectionLookupActive, 0); } });
        try { value = await lookup.WaitAsync(TimeSpan.FromSeconds(2)); }
        catch (TimeoutException) { }
        catch { }
        if (settings?.IsVisible == true) { IvyDialog.Show("Close Settings before adding a selection, so unsaved edits are not overwritten.", "Ivy Say"); return; }
        if (string.IsNullOrEmpty(value)) { IvyDialog.Show("Couldn't read that selection. Select a word in a text box and try again.", "Ivy Say"); return; }
        if (IvyDialog.Show($"Add this selection to your encrypted dictionary?\n\n{value}\n\nWhen personal words are enabled, it may be sent to Groq.", "Ivy Say", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try
        {
            var data = PersonalizationStore.Load();
            var terms = data.Vocabulary.Split(new[] { '\r', '\n', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (terms.Contains(value, StringComparer.OrdinalIgnoreCase)) { IvyDialog.Show("That word is already in your dictionary.", "Ivy Say"); return; }
            data.Vocabulary = string.IsNullOrWhiteSpace(data.Vocabulary) ? value : data.Vocabulary.TrimEnd() + "\n" + value;
            PersonalizationStore.Save(data);
            IvyDialog.Show("Added. Turn on 'Use my words' in Settings to use it.", "Ivy Say");
        }
        catch { IvyDialog.Show("Couldn't add that word. Check that your saved words can still be read.", "Ivy Say"); }
    }
    private async void HoldPressed((IntPtr Window, uint ProcessId) captured)
    {
        if (shortcutCapture || busy || recorder != null || holdSession) return;
        holdSession = true; holdReleased = false;
        await ToggleAsync(captured);
        if (holdReleased && recorder != null && !busy) { holdSession = false; await ToggleAsync(); }
        else if (recorder == null) holdSession = false;
    }
    private void HoldReleased()
    {
        if (!holdSession) return;
        holdReleased = true;
        if (!busy && recorder != null) { holdSession = false; _ = ToggleAsync(); }
        else if (!busy) holdSession = false;
    }

    private async Task ToggleAsync((IntPtr Window, uint ProcessId) captured = default, bool quickNote = false, bool voiceCommand = false)
    {
        if (busy) return;
        idleHideTimer.Stop();
        if (recorder == null)
        {
            LearningFeedback.Cancel("Learning check stopped because a new dictation started.");
            learningGeneration++; // A new dictation invalidates any pending edit observation.
            if (!KeyStore.Exists) { ShowPill(); ShowSettings(); return; }
            if (!session.TryBegin()) return;
            string startStage = "Setup";
            try
            {
                recordingQuickNote = quickNote;
                recordingVoiceCommand = voiceCommand;
                if (voiceCommand && (!Preferences.TryLoad(out var commandPreferences) || !commandPreferences.VoiceCommandsEnabled)) { recordingVoiceCommand = false; ShowPill(); IvyDialog.Show("Turn on voice commands in Advanced first.", "Ivy Say · Voice commands"); return; }
                var settingsSnapshot = Preferences.Load();
                if (settingsSnapshot.LearnCorrections || settingsSnapshot.LearnAppStyles) LearningFeedback.Finish("No learning check has completed for the current dictation yet.");
                // Quick Notes no longer requires a folder to have been chosen: the notes folder is
                // created on first use, which is the friction this whole release removes.
                if (quickNote && !settingsSnapshot.QuickNotesEnabled) { recordingQuickNote = false; ShowPill(); IvyDialog.Show("Turn on Quick Notes in Settings → Advanced first.", "Ivy Say"); return; }
                if (quickNote && !settingsSnapshot.Polish) { recordingQuickNote = false; ShowPill(); IvyDialog.Show("Turn on 'Make my words clear and polished' first.", "Ivy Say"); return; }
                target = captured.Window;
                targetProcessId = captured.ProcessId;
                if (!quickNote && !voiceCommand && (target == IntPtr.Zero || target == source?.Handle)) throw new InvalidOperationException("Focus the app where you want to type first.");
                targetControl = quickNote || voiceCommand ? IntPtr.Zero : Native.FocusedControl(target);
                // Record the user's target before showing the non-activating pill.
                ShowPill();
                settingsTargetElement = null;
                if (!quickNote && !voiceCommand && settings?.IsVisible == true && new WindowInteropHelper(settings).Handle == target)
                {
                    // Win32 exposes only WPF's top-level HWND, not which WPF control has focus.
                    // Do not dictate into buttons or secret-key fields, and remember the exact editor.
                    if (Keyboard.FocusedElement is not TextBoxBase editor || !editor.IsEnabled || editor.IsReadOnly || settings.IsSecretEditor(editor))
                        throw new InvalidOperationException("Click an editable text box before starting dictation. The API key field cannot be used for dictation.");
                    settingsTargetElement = editor;
                }
                if (!quickNote && !voiceCommand && notesWindow is { IsVisible: true })
                {
                    // Notes is open, so a dictation belongs to the note even after the user looks
                    // away: reading something in a browser with a note open and pressing the
                    // shortcut is the single most likely thing this feature is for, and it used
                    // to type into the browser instead. Anything focused inside Notes wins; a
                    // different app keeps its own insertion unless the note path was started
                    // explicitly. This is the "capture into the open note" rule, applied plainly.
                    noteInsertTarget ??= text => notesWindow?.InsertDictation(text);
                    if (notesWindow.IsActive)
                    {
                        target = IntPtr.Zero; targetControl = IntPtr.Zero;
                    }
                }
                string keySnapshot = KeyStore.Load();
                recordingKey = keySnapshot;
                var personal = (!voiceCommand && (settingsSnapshot.UsePersonalization || settingsSnapshot.UseSnippets || settingsSnapshot.LearnCorrections || settingsSnapshot.LearnAppStyles)) ? PersonalizationStore.Load() : new PersonalizationData();
                string vocabulary = string.Join("\n", new[] { settingsSnapshot.UsePersonalization ? personal.Vocabulary : "", settingsSnapshot.LearnCorrections ? personal.LearnedWords : "" }.Where(x => x.Length > 0));
                string hints = voiceCommand ? "" : vocabulary.Length > 0 ? PersonalizationRules.BuildPrompt(vocabulary, settingsSnapshot.SpellingHints) : settingsSnapshot.SpellingHints;
                recordingPreferences = settingsSnapshot;
                recordingAppName = !voiceCommand && (settingsSnapshot.UseAppContext || settingsSnapshot.LearnAppStyles) && settingsSnapshot.Polish && captured.ProcessId != 0
                    ? Task.Run(() => Native.ResolveProcessName(captured)) : null;
                recordingPersonal = personal;
                IntPtr contextControl = targetControl;
                recordingNearby = settingsSnapshot.UseNearbyText && settingsSnapshot.Polish && !quickNote && !voiceCommand && settingsTargetElement == null && captured.ProcessId != 0 && targetControl != IntPtr.Zero
                    ? CorrectionReader.TryAsync(() => NearbyContextReader.Read(captured, contextControl)) : null;
                recordingHistoryGeneration = DictationHistory.Generation;
                recordingHistoryTarget = settingsSnapshot.HistoryEnabled && !quickNote && !voiceCommand && settingsTargetElement == null && captured.ProcessId != 0 && contextControl != IntPtr.Zero
                    ? HistoryFieldSafety.TryAsync(() => HistoryFieldSafety.Capture(captured, contextControl)) : null;
                recordingCancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                chunkSession = new ChunkedTranscription(settingsSnapshot.ChunkThresholdSeconds, settingsSnapshot.CompressionKbps, hints,
                    (audio, opus, prompt, token) => session.TranscribeAsync(audio, opus, keySnapshot, settingsSnapshot.TranscriptionModel, settingsSnapshot.Language, prompt, token), recordingCancellation.Token);
                startStage = "Microphone";
                // Borrow the handle the keeper already holds. Opening a second handle on the
                // same input is what made the first press fail every time: WinMM does not
                // release a stopped device synchronously, so the new open raced the old one.
                recorder = new AudioRecorder(settingsSnapshot.Microphone, microphoneKeeper);
                SetStatus("Getting your mic…", "Wait for Listening before speaking", PillState.Working);
                await recorder.StartAsync(lifetime.Token);
                recordingTimer.Start();
                chunkTimer.Start();
                CancellationToken token = lifetime.Token;
                _ = Task.Run(async () =>
                {
                    try { await session.WarmAsync(keySnapshot, token); }
                    catch { /* Warmup is best-effort and must never prevent recording. */ }
                });
                // A microphone that went away is reported, never silently swapped: the pill says
                // which input is actually recording and how to change it.
                string listeningDetail = voiceCommand ? "Press Ctrl + Alt + Win + V again to finish" : quickNote ? "Press Quick Note shortcut again to finish" : currentShortcut.Hold ? "Release your shortcut to finish" : "Press shortcut again to finish";
                if (recorder?.SelectionFellBack == true) listeningDetail = recorder.SelectionDetail;
                SetStatus(voiceCommand ? "Command listening…" : quickNote ? "Note listening…" : "Listening…",
                    notesWindow is { IsVisible: true } && !quickNote && !voiceCommand ? "Goes into your open note" : listeningDetail,
                    PillState.Listening);
                // The chime is played through the speakers while the microphone is open, so a
                // user who stops on the chime records the chime. Mark the window and let the
                // stop path explain it instead of pretending the microphone failed.
                listeningStartedAt = Stopwatch.StartNew();
                StatusSounds.Play(settingsSnapshot.StatusSounds, 680);
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
            catch (Exception ex) { StatusSounds.Play(recordingPreferences?.StatusSounds == true, 250); recordingQuickNote = false; recordingVoiceCommand = false; recordingCancellation?.Cancel(); recordingCancellation?.Dispose(); recordingCancellation = null; chunkSession = null; recordingPreferences = null; recordingPersonal = null; recordingKey = null; recordingAppName = null; recordingNearby = null; recordingHistoryTarget = null; settingsTargetElement = null; recorder?.Dispose(); recorder = null; ShowPill(); ShowError(ex, startStage); }
            finally { session.Prepared(recorder != null); if (recorder == null) { ScheduleIdleHide(); ResumeMicrophoneKeeper(); } }
            return;
        }
        recordingTimer.Stop();
        chunkTimer.Stop();
        session.BeginProcessing();
        var current = recorder;
        recorder = null;
        string? recoverableText = null;
        string? formattingError = null;
        bool allowUnsafeCopy = false;
        string stage = "Microphone";
        CancellationToken sessionToken = recordingCancellation!.Token;
        try
        {
            SetStatus("One moment…", "Transcribing your voice", PillState.Working);
            var nearbyTarget = Native.CaptureForeground();
            var nearbyControl = targetControl;
            var capturedNearby = recordingNearby is { IsCompletedSuccessfully: true } ? recordingNearby.Result : null;
            Task<string?>? verifiedNearby = capturedNearby != null && nearbyTarget.Window == target
                ? CorrectionReader.TryAsync(() => NearbyContextReader.Verify(nearbyTarget, nearbyControl, capturedNearby)) : null;
            byte[] wav;
            double recordingMs = listeningStartedAt?.Elapsed.TotalMilliseconds ?? 0;
            try { wav = await current.StopAsync(); }
            catch (InvalidOperationException ex) when (ex.Message == "Recording was too short. Please try again.")
            {
                // "Too short" is almost never a microphone fault. Say what actually happened,
                // using the real elapsed time and captured size.
                var advice = ShortRecordingGuide.Explain(recordingMs, current.SnapshotPcm().Length);
                StatusSounds.Play(recordingPreferences?.StatusSounds == true, 250);
                SetStatus("Didn't catch that", advice.Explanation, PillState.Problem);
                return;
            }
            // Audio is 16 kHz, mono, 16-bit PCM with a 44-byte WAV header.
            TimeSpan recordingDuration = TimeSpan.FromSeconds((wav.Length - 44) / 32000d);
            var preferences = recordingPreferences!;
            var personal = recordingPersonal!;
            string formatterVocabulary = string.Join("\n", new[] { preferences.UsePersonalization ? personal.Vocabulary : "", preferences.LearnCorrections ? personal.LearnedWords : "" }.Where(x => x.Length > 0));
            string key = recordingKey!;
            allowUnsafeCopy = preferences.SecurityLevel == "Unrestricted";
            stage = "Transcription";
            var transcriptionTimer = Stopwatch.StartNew();
            if (preferences.EnableChunking) chunkSession!.Update(wav[44..]);
            string raw = await chunkSession!.FinishAsync(wav);
            if (chunkSession.UsedFullRecordingFallback) SetStatus("Heard you", "Full recording retry used", PillState.Working);
            transcriptionTimer.Stop();
            TimeSpan? formattingTime = null;
            TimeSpan? firstDeltaTime = null;
            string? polishedText = null;
            if (raw.Length == 0) { StatusSounds.Play(preferences.StatusSounds, 250); SetStatus("Didn't catch that", "Try speaking a little louder", PillState.Problem); return; }
            if (recordingVoiceCommand) { ExecuteVoiceCommand(raw, preferences.VoiceCommandsAutoOpen); return; }
            // Layer I: explicit spoken formatting controls, only at the start or end.
            var spokenCommand = SpeechCommands.Parse(raw, preferences.VoiceCommandsEnabled && preferences.Polish);
            string commandSource = spokenCommand?.Remainder ?? raw;
            // A spoken retraction is interpreted here, not left to the model: the revoked text is
            // passed explicitly so the formatter is told what to remove, instead of being asked to
            // work it out from a long transcript. This is the edit it most often gets wrong.
            var retraction = RetractionGuard.Find(commandSource);
            // Layer B: conservative deterministic cleanup. Never rewrites ordinary words.
            var cleaned = SpeechCleanup.Apply(commandSource, preferences.CleanHesitations);
            if (preferences.CleanHesitations && cleaned.RemovedHesitations > 0 && SpeechCleanup.IsEmpty(cleaned.Text))
            {
                StatusSounds.Play(preferences.StatusSounds, 250);
                SetStatus("Didn't catch that", "Only filler words were captured", PillState.Problem);
                return;
            }
            string cleanedText = cleaned.Text;
            string corrected = preferences.UsePersonalization ? PersonalizationRules.Parse(personal.Corrections).Apply(cleanedText) : cleanedText;
            string? expansion = null;
            var snippetRules = preferences.UseSnippets ? SnippetRules.Parse(personal.Snippets) : null;
            bool isSnippet = snippetRules != null && snippetRules.TryMatch(raw, out expansion);
            var names = snippetRules?.Entries ?? Array.Empty<KeyValuePair<string, string>>();
            bool smartEnabled = !isSnippet && !recordingQuickNote && preferences.Polish && preferences.SmartSnippets && names.Count > 0 && string.Join("\n", names.Select(x => x.Key)) == personal.ApprovedSnippetNames;
            SmartSnippets? smartSnippets = smartEnabled ? new SmartSnippets(names) : null;
            bool smartMatched = false;
            recoverableText = isSnippet ? expansion! : corrected;
            bool structured = System.Text.RegularExpressions.Regex.IsMatch(raw, @"^\s*(code|bullet|bullets)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
            if (isSnippet || (preferences.Polish && preferences.FormattingMode == "structured")) structured = true; // Preserve the exact saved expansion.
            string? nearby = preferences.UseNearbyText && verifiedNearby is { IsCompletedSuccessfully: true } && Native.GetForegroundWindow() == target && Native.FocusedControl(target) == targetControl ? verifiedNearby.Result : null;
            string? sharedNearby = NearbyContext.ForSharing(preferences.UseNearbyText, preferences.ShareNearbyText, nearby);
            bool guardedQuestion = DictationGuard.RequiresGuard(corrected);
            bool directComplete = false;
            var formatterChoice = FormatterSelection.Select(raw, preferences.SmartFormatterRouting, preferences.FormatterWordThreshold);
            string formattingModel = formatterChoice.Model;
            bool usedFallback = false;
            FirstWordTimer? firstWordTimer = null;
            string? editSummary = null;
            if (preferences.Polish && preferences.EditBasedFormatting && !isSnippet && smartSnippets == null)
            {
                SetStatus("One moment…", "Tidying your words", PillState.Working);
                try
                {
                    // Never wait for context lookup; omission beats delaying dictation.
                    string? editAppKey = recordingAppName is { IsCompletedSuccessfully: true } ? recordingAppName.Result : null;
                    string? editAppName = preferences.UseAppContext ? editAppKey : null;
                    string? editStyle = preferences.LearnAppStyles ? AppStyleProfiles.Hint(personal.AppStyles, editAppKey, corrected, preferences.FormattingMode) : null;
                    var editTimer = Stopwatch.StartNew();
                    string editOutput = await FormatterRouter.RunAsync(
                        (model, callback, token) => session.FormatEditsAsync(corrected, key, model, callback, token, editAppName, formatterVocabulary, preferences.FormattingMode, editStyle, sharedNearby, retraction.Found ? retraction.Revoked : null),
                        _ => Task.CompletedTask,
                        () => { usedFallback = true; },
                        false, sessionToken, formatterChoice.Model, model => formattingModel = model);
                    formattingTime = editTimer.Elapsed;
                    var parsedEdits = FormatterEdits.Parse(editOutput);
                    if (parsedEdits == null) throw new System.IO.InvalidDataException("The formatter returned an invalid edit list.");
                    var edited = FormatterEdits.Apply(corrected, parsedEdits);
                    if (spokenCommand != null) edited = new FormatterEdits.Result(SpeechCommands.ApplyShape(edited.Text, spokenCommand), edited.Applied, edited.Skipped) { ChangedCharacters = edited.ChangedCharacters };
                    if (SpeechCleanup.IsEmpty(edited.Text)) throw new InvalidOperationException("Formatting returned an empty result.");
                    polishedText = edited.Text;
                    recoverableText = polishedText;
                    editSummary = FormatterEdits.Describe(edited.Applied, edited.Skipped);
                    structured = spokenCommand is { Shape: SpeechCommands.Shape.Bullets or SpeechCommands.Shape.Numbered } || edited.Text.Contains('\n');
                }
                catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { throw; }
                catch (Exception ex)
                {
                    if (ex is TimeoutException || sessionToken.IsCancellationRequested) throw;
                    formattingError = ex switch
                    {
                        HttpRequestException { StatusCode: not null } httpError => $"Groq HTTP {(int)httpError.StatusCode.Value}",
                        HttpRequestException => "Network error",
                        OperationCanceledException => "Request timed out",
                        System.IO.IOException => "Connection interrupted",
                        JsonException or KeyNotFoundException => "Invalid Groq response",
                        InvalidOperationException or System.IO.InvalidDataException => "Invalid edit result",
                        _ => "Formatting error"
                    };
                }
            }
            if (preferences.Polish && !isSnippet && !preferences.EditBasedFormatting)
            {
                SetStatus("One moment…", "Tidying your words", PillState.Working);
                bool direct = !smartEnabled && NearbyContext.CanStreamDirect(preferences.StreamDirect, allowUnsafeCopy, recordingQuickNote, guardedQuestion, sharedNearby);
                bool directAttempted = false;
                var streamed = new StringBuilder();
                try
                {
                    if (direct)
                    {
                        await WaitForShortcutReleaseAsync(sessionToken);
                    }
                    // Never wait for context lookup: omission is preferable to delaying dictation.
                    string? appKey = recordingAppName is { IsCompletedSuccessfully: true } ? recordingAppName.Result : null;
                    string? appName = preferences.UseAppContext ? appKey : null;
                    string? appStyle = preferences.LearnAppStyles ? AppStyleProfiles.Hint(personal.AppStyles, appKey, corrected, preferences.FormattingMode) : null;
                    var formattingTimer = Stopwatch.StartNew();
                    var currentWordTimer = new FirstWordTimer(() => formattingTimer.Elapsed);
                    firstWordTimer = currentWordTimer;
                    var directBuffer = new DirectStreamBuffer(async text =>
                    {
                        await WaitForShortcutReleaseAsync(sessionToken);
                        directAttempted = true; // Even a failed call can insert part of a submission.
                        session.Insert(text, target, targetControl, currentWordTimer.Observe, ValidateSettingsTarget);
                    });
                    string polished = await FormatterRouter.RunAsync(
                        (model, callback, token) => session.FormatAsync(corrected, key, model, callback, token, appName, formatterVocabulary, preferences.FormattingMode, appStyle, sharedNearby, smartSnippets?.PromptData, retraction.Found ? retraction.Revoked : null),
                        async fragment =>
                    {
                        firstDeltaTime ??= formattingTimer.Elapsed;
                        streamed.Append(fragment);
                        int start = Math.Max(0, streamed.Length - 90);
                        string preview = streamed.ToString(start, streamed.Length - start).Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');
                        SetStatus(direct ? "Typing…" : "Tidying…", (smartEnabled ? "Checking snippets" : guardedQuestion ? "Checking your dictation" : preview) ?? "", PillState.Working);
                        if (direct)
                        {
                            await directBuffer.AppendAsync(fragment);
                        }
                    },
                    () =>
                    {
                        usedFallback = true;
                        streamed.Clear();
                        firstDeltaTime = null;
                        SetStatus("Trying again…", "Trying again", PillState.Working);
                    }, direct, sessionToken, formatterChoice.Model, model => formattingModel = model);
                    formattingTime = formattingTimer.Elapsed;
                    if (string.IsNullOrWhiteSpace(polished)) throw new InvalidOperationException("Formatting returned an empty result.");
                    if (smartSnippets != null)
                    {
                        if (!smartSnippets.TryExpand(polished, out var expanded, out smartMatched))
                        {
                            SetStatus("Quick check needed", "Snippet check didn't finish", PillState.Problem);
                            SaveRecovery(corrected, "Snippet matching returned an invalid result. Nothing was inserted; review the transcript before copying.", allowUnsafeCopy);
                            recoverableText = null;
                            return;
                        }
                        polished = expanded;
                        if (smartMatched) { isSnippet = true; expansion = expanded; structured = true; }
                    }
                    if (direct) await directBuffer.FinishAsync();
                    if (direct && !structured && !char.IsWhiteSpace(polished[^1]))
                    {
                        await WaitForShortcutReleaseAsync(sessionToken);
                        directAttempted = true;
                        session.Insert(" ", target, targetControl, currentWordTimer.Observe, ValidateSettingsTarget);
                    }
                    if (direct) currentWordTimer.Complete();
                    directComplete = direct;
                    polishedText = direct ? polished : polished.Trim();
                    if (!direct && !structured && nearby != null) polishedText = NearbyContext.ApplyCase(polishedText, nearby);
                    recoverableText = polishedText;
                }
                catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { throw; }
                catch (Exception ex)
                {
                    if (directAttempted)
                    {
                        StatusSounds.Play(preferences.StatusSounds, 250);
                        SetStatus("Cut off", "Some text may already be there", PillState.Problem);
                        SaveRecovery(streamed.ToString(), "Streaming stopped before completion. Some or all of this partial text may already be in the original app. Check it before copying; do not blindly paste it again.", allowUnsafeCopy);
                        recoverableText = null;
                        return;
                    }
                    if (ex is TimeoutException || sessionToken.IsCancellationRequested) throw;
                    // Never display or log the provider response, transcript, or API key.
                    formattingError = ex switch
                    {
                        HttpRequestException { StatusCode: not null } httpError => $"Groq HTTP {(int)httpError.StatusCode.Value}",
                        HttpRequestException => "Network error",
                        OperationCanceledException => "Request timed out",
                        System.IO.IOException => "Connection interrupted",
                        JsonException or KeyNotFoundException => "Invalid Groq response",
                        InvalidOperationException => "Empty or incomplete result",
                        _ => "Formatting error"
                    };
                }
            }
            if (recordingQuickNote)
            {
                if (preferences.LearnCorrections || preferences.LearnAppStyles) LearningFeedback.Finish("Quick Notes do not use correction or app-style learning.");
                if (formattingError != null)
                {
                    SetStatus("Note wasn't saved", "Formatting failed; review your text", PillState.Problem);
                    StatusSounds.Play(preferences.StatusSounds, 250);
                    SaveRecovery(recoverableText!, "Quick Note formatting failed, so nothing was saved. Review and copy if needed.", allowUnsafeCopy);
                    recoverableText = null;
                    return;
                }
                try { await QuickNotes.AppendAsync(NotesStore.EnsureFolder(preferences.QuickNotesFolder), recoverableText!, DateTimeOffset.Now, lifetime.Token); }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    SetStatus("Note wasn't saved", "Check your notes folder", PillState.Problem);
                    StatusSounds.Play(preferences.StatusSounds, 250);
                    SaveRecovery(recoverableText!, "Quick Note could not be saved completely. The file may contain a partial entry; check it before copying or retrying.", allowUnsafeCopy);
                    recoverableText = null;
                    return;
                }
                _ = UsageStatistics.Default.RecordAsync(recoverableText!, recordingDuration, DateTime.Now);
                recoverableText = null;
                SetStatus("Note saved", "Saved to inbox.md in your notes folder", PillState.Done);
                notificationArea?.ShowSavedNote();
                StatusSounds.Play(preferences.StatusSounds, 900);
                return;
            }
            if (directComplete)
            {
                if (preferences.LearnCorrections || preferences.LearnAppStyles) LearningFeedback.Finish("Direct streaming skips learning; choose Wait until the text is ready to learn from edits.");
                _ = UsageStatistics.Default.RecordAsync(polishedText!, recordingDuration, DateTime.Now);
                if (preferences.HistoryEnabled && !isSnippet) _ = SaveHistoryAsync(raw, polishedText!, wav, preferences.HistoryAudioEnabled, recordingHistoryTarget, recordingHistoryGeneration, lifetime.Token);
                recoverableText = null;
                ClearReportedProblem();
                SetCompletionStatus(firstWordTimer, formattingModel, usedFallback);
                StatusSounds.Play(preferences.StatusSounds, 900);
                if (noteInsertTarget != null)
                {
                    // Direct streaming into a note is not offered: a note is a document, and
                    // partial sentences appearing in it are worse than waiting a moment.
                    noteInsertTarget(polishedText!);
                    noteInsertTarget = null;
                    recoverableText = null;
                    ClearReportedProblem();
                    SetStatus("Note updated", "Saved automatically", PillState.Done);
                    StatusSounds.Play(preferences.StatusSounds, 900);
                    return;
                }
                if (preferences.ShowComparison)
                    new ComparisonWindow(raw, corrected, polishedText, preferences.TranscriptionModel + (chunkSession!.UsedFullRecordingFallback ? " · full WAV retry" : chunkSession.ChunkCount > 0 ? " · chunked" : " · full recording"), transcriptionTimer.Elapsed, formattingTime, firstDeltaTime, formattingError, ModelLabel(formattingModel), usedFallback, preferences.Polish && !isSnippet, preferences.UsePersonalization, wav, preferences.Microphone ?? "Windows default (may change after restart)", formatterChoice.Reason, isSnippet ? expansion : null).Show();
                return;
            }
            // Never review, insert, or record a missing result. This also makes the
            // non-null invariant explicit after the early-return streaming paths.
            if (recoverableText is not string resultText)
            {
                SetStatus("Nothing to type", "There was no finished text", PillState.Problem);
                StatusSounds.Play(preferences.StatusSounds, 250);
                return;
            }
            // In unrestricted mode, skip the extra process lookup and optional review checks.
            var (riskyTarget, targetUnknown) = allowUnsafeCopy && !smartMatched ? (false, false) : Native.AssessTarget(target);
            string? reviewReason = InsertionGuard.ReviewReason(resultText, riskyTarget, targetUnknown || targetControl == IntPtr.Zero, preferences.SecurityLevel);
            if (smartMatched) reviewReason ??= "A saved phrase may have matched. Check it before it's typed.";
            // The formatter is not allowed to change polarity. When the count of negations in
            // the output differs from the transcript it was given, the text is held for review
            // rather than typed: a dropped "not" silently reverses what the user said, and no
            // later stage can detect it. Applies at every security level, because this is a
            // correctness check, not a sandbox.
            if (!isSnippet && preferences.Polish && formattingError == null)
            {
                var polarity = NegationGuard.Compare(corrected, resultText);
                if (polarity.NeedsReview) reviewReason ??= polarity.Explanation + " Nothing was typed automatically.";
                // "No, delete all that" is an instruction about the text, and the one edit whose
                // failure returns the user's own unwanted words. If they survived, do not type.
                var retracted = RetractionGuard.Compare(corrected, resultText);
                if (retracted.NeedsReview) reviewReason ??= retracted.Explanation + " Nothing was typed automatically; remove the revoked sentence before inserting.";
            }
            if (reviewReason != null)
            {
                SetStatus("Check before typing", "Nothing typed automatically", PillState.Problem);
                if (preferences.LearnCorrections || preferences.LearnAppStyles) LearningFeedback.Finish("Learning skipped because the text was held for security review.");
                // Freeze the original target; never use mutable fields from later recordings.
                IntPtr reviewTarget = target, reviewControl = targetControl;
                uint reviewProcess = targetProcessId;
                ShortcutBinding reviewShortcut = currentShortcut;
                // A polarity review is safe to insert from the review window (the user has read
                // it), but it must never be inserted automatically.
                bool polarityReview = !isSnippet && preferences.Polish && formattingError == null &&
                    (NegationGuard.Compare(corrected, resultText).NeedsReview || RetractionGuard.Compare(corrected, resultText).NeedsReview);
                bool canInsert = (preferences.SecurityLevel == "ReviewAll" || smartMatched || polarityReview) && !riskyTarget && !targetUnknown && reviewTarget != IntPtr.Zero && reviewControl != IntPtr.Zero && reviewProcess != 0 && settingsTargetElement == null;
                async Task<string?> InsertReviewed(string text, CancellationToken cancel)
                {
                    // User explicitly returns focus to the original field. Do not force focus or paste.
                    for (int i = 0; i < 150; i++)
                    {
                        cancel.ThrowIfCancellationRequested();
                        if (busy || recorder != null) return "Another dictation is active. Nothing was sent; copy the text if needed.";
                        var currentTarget = Native.CaptureForeground();
                        if (currentTarget.Window == reviewTarget && currentTarget.ProcessId == reviewProcess && Native.FocusedControl(reviewTarget) == reviewControl && !Native.ShortcutHeld(reviewShortcut))
                        {
                            if (InsertionGuard.HasUnsafeCharacters(text)) return "Unsafe control characters were found; nothing was sent.";
                            // No retry: Windows may accept only part, or the target may render incorrectly.
                            try { session.Insert(text + (structured ? "" : " "), reviewTarget, reviewControl); }
                            catch { return "Insertion may be incomplete. Check the target before copying; do not blindly retry."; }
                            return null; // Accepted by Windows, not verified in the target.
                        }
                        await Task.Delay(100, cancel);
                    }
                    return "The original field was not focused in time. Nothing was sent; copy the text if needed.";
                }
                string editNote = editSummary != null ? $" Edits applied to your words: {editSummary}." : "";
                new ReviewWindow(resultText, raw, (usedFallback && polishedText != null ? $"{ModelLabel(formattingModel)} fallback was used. " : "") + reviewReason + editNote + " Review meaning before inserting. Windows accepting input does not prove it appeared correctly.", wav, canInsert ? InsertReviewed : null, preferences.EditBasedFormatting).Show();
                recoverableText = null;
                return;
            }
            // Do not inject while modifiers from the shortcut are still held.
            await WaitForShortcutReleaseAsync(sessionToken);
            // Separate consecutive prose dictations without adding trailing whitespace to code or lists.
            string insertedText = resultText + (structured ? "" : " ");
            CorrectionReader.Snapshot? learningSnapshot = null;
            var learningTarget = Native.CaptureForeground();
            string? learningApp = recordingAppName is { IsCompletedSuccessfully: true } ? recordingAppName.Result : null;
            bool learnStyle = preferences.LearnAppStyles && preferences.Polish && learningApp != null && AppStyleProfiles.Eligible(corrected, preferences.FormattingMode);
            if ((preferences.LearnCorrections || learnStyle) && !isSnippet && formattingError == null && settingsTargetElement == null && settings?.IsVisible != true && learningTarget.Window == target && insertedText.Length <= 160)
            {
                try { learningSnapshot = await CorrectionReader.TryAsync(() => CorrectionReader.Before(learningTarget.Window, learningTarget.ProcessId)).WaitAsync(TimeSpan.FromMilliseconds(150), lifetime.Token); }
                catch (TimeoutException) { }
            }
            if (noteInsertTarget != null)
            {
                noteInsertTarget(insertedText);
                noteInsertTarget = null;
                SetStatus("Note updated", "Saved automatically", PillState.Done);
                StatusSounds.Play(preferences.StatusSounds, 900);
                return;
            }
            session.Insert(insertedText, target, targetControl, polishedText != null && firstWordTimer != null ? firstWordTimer.Observe : null, ValidateSettingsTarget);
            if (learningSnapshot != null)
            {
                LearningFeedback.Start();
                _ = ObserveCorrectionAsync(learningTarget, learningSnapshot, insertedText, learningGeneration, preferences.LearnCorrections, learnStyle ? learningApp : null, lifetime.Token);
            }
            else if (preferences.LearnCorrections || preferences.LearnAppStyles)
                LearningFeedback.Finish("Learning skipped: this insertion or field was not eligible or could not be read safely.");
            if (polishedText != null) firstWordTimer?.Complete();
            _ = UsageStatistics.Default.RecordAsync(resultText, recordingDuration, DateTime.Now);
            if (preferences.HistoryEnabled && !isSnippet) _ = SaveHistoryAsync(raw, resultText, wav, preferences.HistoryAudioEnabled, recordingHistoryTarget, recordingHistoryGeneration, lifetime.Token);
            recoverableText = null;
            StatusSounds.Play(preferences.StatusSounds, 900);
            if (formattingError != null) SetStatus("Typed untidied", usedFallback ? $"{formattingError} · cleanup failed" : formattingError, PillState.Done);
            else if (isSnippet) SetStatus("Phrase typed", "AI formatting skipped", PillState.Done);
            else if (polishedText != null) SetCompletionStatus(firstWordTimer, formattingModel, usedFallback);
            else SetStatus("Ready", shortcutLabel, PillState.Idle);
            if (preferences.ShowComparison)
                new ComparisonWindow(raw, corrected, polishedText, preferences.TranscriptionModel + (chunkSession!.UsedFullRecordingFallback ? " · full WAV retry" : chunkSession.ChunkCount > 0 ? " · chunked" : " · full recording"), transcriptionTimer.Elapsed, formattingTime, firstDeltaTime, formattingError, ModelLabel(formattingModel), usedFallback, preferences.Polish && !isSnippet, preferences.UsePersonalization, wav, preferences.Microphone ?? "Windows default (may change after restart)", formatterChoice.Reason, isSnippet ? expansion : null).Show();
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception ex) when (ex is TimeoutException || (ex is OperationCanceledException && sessionToken.IsCancellationRequested))
        {
            if (recoverableText != null) { SaveRecovery(recoverableText, "Processing was cancelled or timed out. Check the target before copying; text may already have been sent.", allowUnsafeCopy); recoverableText = null; }
            else SetStatus("Cancelled", "Stopped", PillState.Idle);
        }
        catch (Exception ex)
        {
            StatusSounds.Play(recordingPreferences?.StatusSounds == true, 250);
            if (recoverableText != null)
            {
                if (recordingPreferences?.LearnCorrections == true || recordingPreferences?.LearnAppStyles == true) LearningFeedback.Finish("Learning skipped because insertion did not complete.");
                SetStatus("Check this over", "Some text may not have been typed", PillState.Problem);
                SaveRecovery(recoverableText, "Text could not be fully inserted into the original window. Some text may already have been inserted.", allowUnsafeCopy);
            }
            else ShowError(ex, stage);
        }
        finally { listeningStartedAt = null; ResumeMicrophoneKeeper(); recordingCancellation?.Cancel(); recordingCancellation?.Dispose(); recordingCancellation = null; chunkSession = null; recordingPreferences = null; recordingPersonal = null; recordingKey = null; recordingAppName = null; recordingNearby = null; recordingHistoryTarget = null; recordingQuickNote = false; recordingVoiceCommand = false; settingsTargetElement = null; current.Dispose(); session.Complete(); ScheduleIdleHide(); }
    }

    private void SaveRecovery(string text, string explanation, bool allowUnsafeCopy)
    {
        pendingRecovery = (text, explanation, allowUnsafeCopy);
        ShowPill();
        SetStatus("Needs a quick look", "Right-click the bar and choose Recover last dictation", PillState.Problem);
        notificationArea?.ShowRecoveryAvailable();
    }
    // Runs on every right-click. Anything thrown here used to propagate on the UI thread and
    // close the app, which is why opening the menu could look like Ivy Say quitting.
    // A WPF context menu is not a Window, so AnyOtherIvyWindowOpen cannot see it.
    private bool MenuOpen() => PillMenu.IsOpen || System.Windows.Controls.ContextMenuService.GetContextMenu(this)?.IsOpen == true;
    private void PillMenuClosed(object sender, RoutedEventArgs e) { updateInstallTimer.Start(); ScheduleIdleHide(); }
    private void PillMenuOpened(object sender, RoutedEventArgs e)
    {
        // The user is here and looking at the pill; if an update is waiting, notice it now.
        WakeUpdateCheck();
        try { CancelProcessingMenu.Visibility = session.State == SessionCoordinator.Phase.Processing ? Visibility.Visible : Visibility.Collapsed; }
        catch { CancelProcessingMenu.Visibility = Visibility.Collapsed; }
        RecoveryBadge.Visibility = pendingRecovery != null ? Visibility.Visible : Visibility.Collapsed;
        try { StyleBadge.Text = FormattingModes.Label(Preferences.Load().FormattingMode); }
        catch { StyleBadge.Text = "Clean"; }
        // The running version is always reachable here, even when the bar never shows.
        VersionBadge.Text = "Ivy Say " + AppVersion.Stamp;
        // Opening the menu is user activity, so an idle update must not start under it. The
        // install is also blocked while a menu is open (see CanApplyUpdate).
        updateInstallTimer.Stop();
    }
    private void RecoverLastClicked(object sender, RoutedEventArgs e) => RecoverLast();
    // The first-run screen is also the clearest explanation of the app anybody has written, so it
    // stays one click away instead of being shown once and lost.
    private void ShowWelcome(object sender, RoutedEventArgs e) => new WelcomeWindow().Show();
    private void RecoverLast()
    {
        if (pendingRecovery is not { } item) { ShowPill(); SetStatus("Nothing to recover", "There's nothing waiting to recover", PillState.Idle); return; }
        new RecoveryWindow(item.Text, item.Explanation, item.AllowUnsafeCopy).Show();
        OfferReviewModeOnce();
    }

    // Recovering text is the one moment the user has visibly needed a safety net. This offers the
    // setting that would have caught it — once, in plain words, without blocking the recovery they
    // just asked for. Declining is remembered.
    private void OfferReviewModeOnce()
    {
        try
        {
            var preferences = Preferences.Load();
            if (!ReviewOffer.ShouldOffer(preferences.ReviewOfferSeen, preferences.SecurityLevel == "ReviewAll", pendingRecovery != null)) return;
            preferences.ReviewOfferSeen = true;
            preferences.Save();
            if (IvyDialog.Show("Want to check each dictation before it types? It adds a step, and nothing goes out unread.", "Ivy Say · A safer mode", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            var updated = Preferences.Load();
            updated.SecurityLevel = "ReviewAll";
            updated.Save();
            SetStatus("Review mode is on", "Every dictation waits for you to press Insert", PillState.Done);
        }
        catch { /* An offer must never break recovery. */ }
    }

    private Task WaitForShortcutReleaseAsync(CancellationToken token) => ShortcutReleaseWait.WaitAsync(
        () => Native.ShortcutHeld(currentShortcut, currentShortcut.Hold ? holdShortcut?.TriggerHeld : null),
        () => SetStatus("Let go of the keys…", "Let go of the shortcut, or right-click to cancel", PillState.Listening),
        TimeSpan.FromSeconds(10), token);
    private void CancelProcessing(object sender, RoutedEventArgs e)
    {
        if (session.State == SessionCoordinator.Phase.Processing) recordingCancellation?.Cancel();
    }

    private static async Task CleanupHistoryAsync()
    {
        try { await DictationHistory.CleanupAsync(Preferences.Load().HistoryDays); }
        catch { /* Retention cleanup is retried later; never interrupt dictation. */ }
    }
    private async Task SaveHistoryAsync(string raw, string result, byte[] wav, bool includeAudio, Task<HistoryFieldSafety.Target?>? captured, long generation, CancellationToken token)
    {
        try
        {
            if (captured is not { IsCompletedSuccessfully: true } || captured.Result == null) return;
            var target = await HistoryFieldSafety.TryAsync(() => HistoryFieldSafety.Verify(captured.Result)).WaitAsync(TimeSpan.FromSeconds(2), token);
            if (target == null || token.IsCancellationRequested) return;
            if (!await DictationHistory.RecordAsync(raw, result, wav, includeAudio, generation) && !token.IsCancellationRequested && recorder == null && !busy)
                SetStatus("Dictation inserted", "Could not save history", PillState.Done);
        }
        catch { if (!token.IsCancellationRequested && recorder == null && !busy) SetStatus("Dictation inserted", "Could not save history", PillState.Done); }
    }

    private void ValidateSettingsTarget()
    {
        if (settingsTargetElement != null)
            SettingsTargetGuard.Validate(settingsTargetElement, Keyboard.FocusedElement, settings?.IsVisible == true, settings?.IsActive == true);
    }

    private async Task ObserveCorrectionAsync((IntPtr Window, uint ProcessId) captured, CorrectionReader.Snapshot snapshot, string inserted, int generation, bool learnWords, string? app, CancellationToken token)
    {
        try
        {
            // Confirm that the exact inserted text is present before considering any later edit.
            await Task.Delay(TimeSpan.FromSeconds(1), token);
            string? initial = await CorrectionReader.TryAsync(() => CorrectionReader.After(captured.Window, captured.ProcessId, snapshot)).WaitAsync(TimeSpan.FromSeconds(1), token);
            if (generation != learningGeneration) return;
            if (initial != inserted) { LearningFeedback.Finish("Learning skipped: Ivy Say could not verify the inserted text in the same field after one second."); return; }
            await Task.Delay(TimeSpan.FromSeconds(24), token);
            string? edited = await CorrectionReader.TryAsync(() => CorrectionReader.After(captured.Window, captured.ProcessId, snapshot)).WaitAsync(TimeSpan.FromSeconds(1), token);
            if (generation != learningGeneration || settings?.IsVisible == true) return;
            if (edited == null) { LearningFeedback.Finish("Learning skipped: the same text field or insertion could not be read at the final check."); return; }
            var current = Preferences.Load();
            bool useWords = learnWords && current.LearnCorrections;
            bool useStyle = app != null && current.LearnAppStyles;
            if (!useWords && !useStyle) { LearningFeedback.Finish("Learning was disabled before the check finished."); return; }
            var data = PersonalizationStore.Load();
            bool wordChanged = false;
            string? candidate = useWords ? CorrectionLearning.Candidate(inserted, edited) : null;
            if (candidate != null)
            {
                string next = CorrectionLearning.Add(data.LearnedWords, candidate);
                wordChanged = next != data.LearnedWords;
                data.LearnedWords = next;
            }
            bool styleChanged = useStyle && AppStyleProfiles.Observe(data.AppStyles, app, inserted, edited);
            if (wordChanged || styleChanged)
            {
                PersonalizationStore.Save(data);
                LearningFeedback.Finish(wordChanged && styleChanged ? "A word was saved and an app-style signal was recorded." : wordChanged ? "A word was saved. See Learned words below." : "An app-style signal was recorded. Several consistent changes are needed before it is used.");
            }
            else LearningFeedback.Finish(candidate != null ? "That word is already learned or the learned-word list is full." : "Check completed: no supported single-word spelling or app-style edit was found.");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch { if (generation == learningGeneration) LearningFeedback.Finish("Learning check could not complete or save. Your dictation was not affected."); }
    }
    private static string ModelLabel(string model) => model == FormatterRouter.LastResort ? "Backup formatter" : model == FormatterRouter.Fallback ? "GPT-OSS 120B" : "GPT-OSS 20B";
    // Any successful dictation clears the "already reported" latch: the next failure is new
    // information and deserves its own dialog.
    private void ClearReportedProblem() => lastReportedProblem = "";

    private void SetCompletionStatus(FirstWordTimer? timer, string model, bool usedFallback)
    {
        // The user does not need to know which model answered. What they need to know is that the
        // text went out, how quickly it started, and that the target app is worth a glance.
        _ = model; _ = usedFallback;
        if (timer?.FirstWord is TimeSpan elapsed)
            SetStatus($"Sent · {elapsed.TotalSeconds:F1}s", "Typed for you. Check the app: it may not show exactly as sent.", PillState.Done);
        else SetStatus("Sent to app", "Typed for you. Check the app: it may not show exactly as sent.", PillState.Done);
    }
    // One 320 ms pulse, only on success, only when motion is allowed.
    private void Breathe()
    {
        if (!Lively.MotionAllowed) return;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var up = new DoubleAnimationUsingKeyFrames();
        up.KeyFrames.Add(new EasingDoubleKeyFrame(1.06, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(110))) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        up.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(320))) { EasingFunction = ease });
        PillLayersScale.BeginAnimation(ScaleTransform.ScaleXProperty, up);
        PillLayersScale.BeginAnimation(ScaleTransform.ScaleYProperty, up.Clone());
    }
    private void SetStatus(string title, string detail) => SetStatus(title, detail, PillState.Idle);
    // The pill's appearance is decided by a state passed in, not by guessing at the words in the
    // title. Guessing worked only while the copy happened to contain triggers like "Thinking" or
    // "failed", so every reword to plainer language silently changed the animation. A state is
    // explicit, and the status text is free to be written for humans.
    internal enum PillState { Idle, Listening, Working, Done, Problem }
    private void SetStatus(string title, string detail, PillState state)
    {
        StatusTitle.Text = title; StatusTitle.Tag = detail;
        bool listening = state == PillState.Listening;
        bool processing = state == PillState.Working;
        bool problem = state == PillState.Problem;
        bool done = state == PillState.Done;
        string visualState = problem ? "problem" : listening ? "listening" : processing ? "processing" : done ? "done" : "idle";
        if (visualState != pillVisualState)
        {
            pillVisualState = visualState;
            if (SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast)
            {
                var motion = new DoubleAnimation(0.96, 1, TimeSpan.FromMilliseconds(180)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                PillScale.BeginAnimation(ScaleTransform.ScaleXProperty, motion);
                PillScale.BeginAnimation(ScaleTransform.ScaleYProperty, motion.Clone());
            }
        }
        // The pill shows a short label; the full title and detail stay in the tooltip.
        StatusTitle.Text = listening ? "Listening…" : processing ? "Working…" : title;
        StatusTitle.ToolTip = title + " · " + detail;
        ProcessingDots.Visibility = processing ? Visibility.Visible : Visibility.Collapsed;
        MicContainer.Visibility = !processing && !problem && !done ? Visibility.Visible : Visibility.Collapsed;
        StatusIcon.Visibility = !processing && (problem || done) ? Visibility.Visible : Visibility.Collapsed;
        StateGlyph.Text = problem ? "!" : "✓";
        // Obsidian semantic states: red for failure, green reserved for a completed dictation,
        // white for the neutral/idle surface. No neon.
        var statusColor = problem ? Palette.Destructive : Palette.Success;
        StateGlyph.Foreground = Palette.Brush(statusColor);
        StatusRing.Stroke = Palette.Brush(statusColor);
        StatusRing.Fill = done && !problem ? Palette.Brush(statusColor) : System.Windows.Media.Brushes.Transparent;
        if (done && !problem) StateGlyph.Foreground = Palette.Brush(Palette.Card);
        PillSurface.BorderBrush = Palette.Brush(problem ? Palette.Destructive : listening || done ? Palette.Ring : Palette.Input);
        // A finished dictation gets one small breath outward and back. It is the difference between
        // "the text was typed" and "the app noticed and is pleased about it".
        if (done && !problem) Breathe();
        StateDisc.Background = Palette.Brush(listening ? Palette.Foreground : Palette.Muted);
        MicGlyph.Stroke = Palette.Brush(listening ? Palette.Card : Palette.Foreground);
        InputMeter.Visibility = listening ? Visibility.Visible : Visibility.Collapsed;
        StopButton.Visibility = listening && (!currentShortcut.Hold || recordingQuickNote || recordingVoiceCommand) ? Visibility.Visible : Visibility.Collapsed;
        RecoveryButton.Visibility = problem && pendingRecovery != null ? Visibility.Visible : Visibility.Collapsed;
        if (listening && SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast) levelTimer.Start(); else { levelTimer.Stop(); InputMeter.Level = 0; }
        // A finished dictation shows its result for a moment, then rests back to the bar. A
        // failure needs longer: the user has to be able to read what went wrong.
        if (done) ScheduleIdleHide(IslandGeometry.RestAfterInsertion);
        else if (problem) ScheduleIdleHide();
        else if (listening || processing) idleHideTimer.Stop();
        // Collapse to the bar when idle and healthy, expand for anything the user must see.
        // Layout runs first so the collapsed version can measure the expanded content.
        PillSurface.UpdateLayout();
        RefreshIslandWidth();
        UpdateIslandShape();
    }
    private void ShowPill()
    {
        if (IsVisible) return;
        // Coming back from hidden is a user-visible moment; start from the full pill so the
        // status and version are readable, then let the idle timer rest it again.
        Show();
        ApplyIslandShape(true, animate: false);
        ScheduleIdleHide();
    }
    // Re-acquire the warm handle when dictation is over, unless the user turned the feature off.
    private void ResumeMicrophoneKeeper()
    {
        var preferences = Preferences.Load();
        if (preferences.KeepMicrophoneReady) microphoneKeeper.EnsureRunning(preferences.Microphone);
    }
    // The resting bar is a 34 x 10 sliver. When the pointer comes near it, the full pill opens,
    // so the status, stop button and menu are reachable without landing on a few pixels; when the
    // pointer leaves, it goes back to the bar. Hover can only ever open the pill, never close
    // something the user needs to read, and never runs while the pill is hidden.
    private void PollPillHover()
    {
        if (!IsVisible || !IsLoaded) { hoverExpanded = false; return; }
        if (!Native.GetCursorPos(out Native.Point point)) return;
        // Screen pixels to device-independent units: the bar is positioned in DIPs.
        double scaleX = 1, scaleY = 1;
        try
        {
            var transform = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformFromDevice;
            if (transform is { } matrix) { scaleX = matrix.M11 == 0 ? 1 : matrix.M11; scaleY = matrix.M22 == 0 ? 1 : matrix.M22; }
        }
        catch { /* No composition target yet: fall back to 1:1. */ }
        double x = point.X * scaleX, y = point.Y * scaleY;
        // The surface's current bounds: the window's left plus the surface's own offset, and the
        // window's top plus its canvas position. Using the live width and height means an open pill
        // has a correspondingly larger zone, so a pointer already inside it never closes it.
        double barWidth = PillSurface.ActualWidth > 0 ? PillSurface.ActualWidth : PillSurface.Width;
        double barHeight = PillSurface.ActualHeight > 0 ? PillSurface.ActualHeight : PillSurface.Height;
        double left = Left + SurfaceShift.X;
        double top = Top + Canvas.GetTop(PillSurface);
        bool near = PillHoverPolicy.IsNear(x, y, left, top, barWidth, barHeight, hoverExpanded);
        if (near == hoverExpanded) return;
        hoverExpanded = near;
        UpdateIslandShape();
        // Leaving re-arms the normal rest timer, so a hover session ends the same way a
        // dictation does: back to the bar, then hidden if the user asked for that.
        if (!near) ScheduleIdleHide();
    }
    private void ScheduleIdleHide(TimeSpan? after = null)
    {
        idleHideTimer.Stop();
        // Resting applies even when the bar is never hidden; "hide when not in use" only
        // decides whether the bar disappears entirely instead of shrinking.
        if (recorder == null && !busy && settings?.IsVisible != true && notificationArea != null)
        {
            idleHideTimer.Interval = after ?? IslandGeometry.RestWhenIdle;
            idleHideTimer.Start();
        }
    }
    private void QuitPill(object sender, RoutedEventArgs e) => Application.Current.Shutdown();
    // The pill is the primary surface for a problem, and a dialog is reserved for the first
    // time a given problem appears. Pressing the shortcut again used to raise the same modal
    // on every attempt, which made a mic that was merely busy feel like the app was broken.
    private string lastReportedProblem = "";
    // When the user was told "Listening" — the moment speech (or a chime they can beat) began.
    private Stopwatch? listeningStartedAt;
    private void ShowError(Exception ex, string stage)
    {
        string message = FailureDetails.Explain(ex, stage);
        SetStatus("Something went wrong", message, PillState.Problem);
        bool repeated = message == lastReportedProblem;
        lastReportedProblem = message;
        // A repeated problem only re-raises the dialog after a pause, so recovery is visible
        // without turning each retry into another modal.
        if (repeated && DateTime.UtcNow - lastProblemDialogAt < TimeSpan.FromSeconds(60)) return;
        lastProblemDialogAt = DateTime.UtcNow;
        IvyDialog.Show(message, "Ivy Say · " + stage, MessageBoxButton.OK, MessageBoxImage.Warning);
    }
    private DateTime lastProblemDialogAt = DateTime.MinValue;
    private void CycleMode(object sender, RoutedEventArgs e) => ChangeMode();
    private void ChangeMode()
    {
        if (busy || recorder != null) { ShowPill(); SetStatus("One at a time", "Style applies to the next recording", PillState.Problem); return; }
        try
        {
            var preferences = Preferences.Load();
            preferences.FormattingMode = FormattingModes.Next(preferences.FormattingMode);
            preferences.Save();
            ShowPill(); SetStatus("Style: " + FormattingModes.Label(preferences.FormattingMode), "Applies when cleanup is on", PillState.Idle); ScheduleIdleHide();
        }
        catch { IvyDialog.Show("Could not save formatting style.", "Ivy Say"); }
    }
    private void OpenSettings(object sender, RoutedEventArgs e) => ShowSettings();
    private void OpenNotes(object sender, RoutedEventArgs e) { PillMenu.IsOpen = false; ToggleNotes(); }
    // Notes: one window, reused, opened from anywhere.
    private NotesWindow? notesWindow;
    private void ToggleNotes()
    {
        try
        {
            if (notesWindow is { IsVisible: true })
            {
                // A second press hides it, which is what a toggle shortcut should do, and keeps
                // the open note exactly where it was.
                notesWindow.Hide();
                ScheduleIdleHide();
                return;
            }
            EnsurePillReachable();
            if (notesWindow == null || !notesWindow.IsLoaded)
            {
                notesWindow = new NotesWindow
                {
                    Owner = notesWindow == null ? null : notesWindow.Owner,
                    StartDictation = () => StartNotesDictationAsync(),
                    SnippetDraftRequested = notes => ShowSnippetDraftAsync(notes)
                };
                notesWindow.Closed += (_, _) => notesWindow = null;
            }
            notesWindow.Show();
            notesWindow.Activate();
            notesWindow.WindowState = WindowState.Normal;
        }
        catch (Exception exception) { CrashGuard.Report(exception, "opening notes"); ShowPill(); }
    }
    // Dictating into a note is the same pipeline as everywhere else with one difference: the
    // text is written into the note in this window instead of being sent to another app. The
    // hook simply focuses the note editor before the normal shortcut path runs.
    private Task StartNotesDictationAsync()
    {
        if (busy || recorder != null) { SetStatus("One at a time", "One recording at a time", PillState.Problem); return Task.CompletedTask; }
        if (notesWindow == null) return Task.CompletedTask;
        // The text lands in the open note, so no other app needs focus. The window stays put
        // while the pill reports listening, which is what makes "dictate this note" one action.
        noteInsertTarget = text => notesWindow?.InsertDictation(text);
        notesWindow.FocusNoteBody();
        ShowPill();
        SetStatus("Note listening…", "Press the shortcut again to stop", PillState.Listening);
        _ = ToggleAsync(default);
        return Task.CompletedTask;
    }
    // Snippet drafting: the notes window proposes, this window owns the encrypted snippet store.
    private async Task ShowSnippetDraftAsync(IReadOnlyList<Note> notes)
    {
        try
        {
            var data = PersonalizationStore.Load();
            var existing = SnippetRules.Parse(data.Snippets).Entries.ToList();
            var dialog = new SnippetDraftWindow(notes, existing, chosen => ApplySnippetDrafts(data, chosen))
            {
                Owner = notesWindow
            };
            dialog.ShowDialog();
            await Task.CompletedTask;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            IvyDialog.Show("Couldn't make snippets from those notes. Your notes are fine.", "Ivy Say · Snippets");
        }
    }
    // Save merged snippets, then turn expansion on if the user asked for it. A failure here must
    // leave the existing snippets exactly as they were.
    private (int Added, IReadOnlyList<string> Skipped) ApplySnippetDrafts(PersonalizationData data,
        IReadOnlyList<(string Phrase, string Expansion)> chosen)
    {
        var (merged, added, skipped) = NoteSnippets.Merge(data.Snippets, chosen, candidate =>
        {
            SnippetRules.Parse(candidate);
            if (candidate.Length > 10000) throw new ArgumentException("too long");
        });
        if (added > 0)
        {
            data.Snippets = merged;
            PersonalizationStore.Save(data);
            var preferences = Preferences.Load();
            preferences.UseSnippets = true;
            preferences.Save();
        }
        return (added, skipped);
    }
    private void ShowSettings()
    {
        if (recorder != null || busy) { ShowPill(); SetStatus("One at a time", "Press shortcut to stop recording", PillState.Problem); return; }
        // Recover the pill first so a broken window cannot hide the only route to Settings.
        EnsurePillReachable();
        if (settings?.IsVisible == true) { settings.Activate(); return; }
        LearningFeedback.Cancel("Learning check stopped because Settings opened before the 25-second check.");
        learningGeneration++;
        idleHideTimer.Stop();
        settings = new SettingsWindow();
        settings.CanCaptureShortcut = () => !busy && recorder == null && !holdSession;
        settings.ShortcutCaptureChanged = CaptureChanged;
        settings.ApplyShortcut = binding => ConfigureShortcut(binding);
        settings.PreferencesSaved += (_, _) =>
        {
            var saved = Preferences.Load();
            // Apply the microphone choice now: the user just changed it, and the next press
            // should use it without a restart.
            if (saved.KeepMicrophoneReady) { microphoneKeeper.Stop(); microphoneKeeper.Start(saved.Microphone); }
            else microphoneKeeper.Stop();
            if (!saved.HidePillWhenIdle) { idleHideTimer.Stop(); ShowPill(); }
        };
        WakeUpdateCheck();
        settings.CheckForUpdates = () => CheckForUpdatesFromSettingsAsync();
        settings.DownloadLatestUpdate = () => DownloadUpdateFromSettingsAsync();
        settings.LastUpdateProblem = () => LastUpdateProblem;
        settings.LastInstallProblem = () => LastInstallProblem;
        settings.OpenNotes = ToggleNotes;
        settings.OpenNotesForSnippetsRequested = () =>
        {
            ToggleNotes();
            // The window is created on the first call, so this runs after Show.
            notesWindow?.PromptSnippets();
        };
        settings.Closed += (_, _) => Dispatcher.BeginInvoke(new Action(() => ScheduleIdleHide()));
        settings.Show();
        settings.Activate();
    }
    private void ExecuteVoiceCommand(string raw, bool autoOpenAtStart)
    {
        if (!Preferences.TryLoad(out var currentPreferences) || !currentPreferences.VoiceCommandsEnabled) { SetStatus("Cancelled", "Voice commands are disabled", PillState.Idle); return; }
        var action = VoiceCommand.Parse(raw);
        if (action == null) { SetStatus("Didn't catch that", "No action was run", PillState.Problem); IvyDialog.Show("No supported command was recognized. Nothing was run.\n\nHeard: " + raw, "Ivy Say · Voice commands"); return; }
        bool autoOpen = autoOpenAtStart && currentPreferences.VoiceCommandsAutoOpen;
        if (VoiceCommand.RequiresConfirmation(action, autoOpen))
        {
            if (action.Type == VoiceCommand.Kind.Shell)
            {
                var review = new CommandReviewWindow(action.ShellText!) { Topmost = true };
                if (review.ShowDialog() != true || review.ApprovedCommand == null) { SetStatus("Cancelled", "Nothing was run", PillState.Idle); return; }
                action = action with { ShellText = review.ApprovedCommand };
            }
            else if (IvyDialog.Show(action.Description + "?\n\nHeard: " + raw, "Ivy Say · Confirm action", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) { SetStatus("Cancelled", "Nothing was run", PillState.Idle); return; }
            if (!Preferences.TryLoad(out currentPreferences) || !currentPreferences.VoiceCommandsEnabled) { SetStatus("Cancelled", "Voice commands are disabled", PillState.Idle); return; }
        }
        try
        {
            switch (action.Type)
            {
                case VoiceCommand.Kind.OpenSettings: Dispatcher.BeginInvoke(new Action(ShowSettings)); break;
                case VoiceCommand.Kind.OpenYouTube: Process.Start(new ProcessStartInfo("https://www.youtube.com/") { UseShellExecute = true }); break;
                case VoiceCommand.Kind.OpenNotepad: Process.Start(new ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory, "notepad.exe")) { UseShellExecute = false }); break;
                case VoiceCommand.Kind.OpenCalculator: Process.Start(new ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory, "calc.exe")) { UseShellExecute = false }); break;
                case VoiceCommand.Kind.Shell:
                    // Spoken commands are attacker-influenceable (audio, a misheard transcript, or
                    // a prompt-injected nearby-text excerpt), so pass them with an explicit quoting
                    // convention instead of relying on cmd.exe's own /s handling.
                    var start = new ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory, "cmd.exe")) { UseShellExecute = false, WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) };
                    start.ArgumentList.Add("/d"); start.ArgumentList.Add("/c");
                    start.ArgumentList.Add(ShellCommand.Wrap(action.ShellText!));
                    Process.Start(start); break;
            }
            SetStatus("Starting it", "Watch its window to see if it worked.", PillState.Working);
        }
        catch (Exception) { SetStatus("Something went wrong", "Could not start the requested action", PillState.Problem); IvyDialog.Show("Could not start the requested action.", "Ivy Say · Voice commands"); }
    }
    private async void StopPillRecording(object sender, RoutedEventArgs e)
    {
        if (recorder != null && !busy && (!currentShortcut.Hold || recordingQuickNote || recordingVoiceCommand)) await ToggleAsync();
    }
    // The pill's own context menu, opened from the keyboard shortcut or the tray icon. Works
    // whether or not the pill window is visible, on screen, or rendering correctly.
    private void ShowRecoveryMenu()
    {
        try
        {
            // Come back on screen first: a menu attached to an off-screen window is useless.
            EnsurePillReachable();
            ShowPill();
            // Placement must not depend on where the window is, only on the user's pointer.
            PillMenu.PlacementTarget = null;
            PillMenu.Placement = PlacementMode.MousePoint;
            PillMenu.HorizontalOffset = 0;
            PillMenu.VerticalOffset = 0;
            PillMenu.IsOpen = true;
            SetStatus("Menu", $"Settings, recovery, style and quit. Also opens with {RecoveryAccess.MenuShortcutLabel}", PillState.Idle);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException or System.ArgumentException)
        {
            // A context menu cannot open without a live window; Settings still must open.
            try { ShowSettings(); }
            catch (Exception inner) when (inner is not OutOfMemoryException) { IvyDialog.Show("Ivy Say can't open its menu or Settings. Quit it from the tray icon and start again.", "Ivy Say"); }
        }
    }
    private Forms.Screen? CurrentScreen()
    {
        try
        {
            return Forms.Screen.FromPoint(Forms.Cursor.Position) ?? Forms.Screen.PrimaryScreen;
        }
        catch { return null; }
    }
    // Bring the pill back from anywhere: wrong monitor, changed display layout, or a window
    // that ended up zero-sized. Called on startup, after the shortcut is registered, from
    // the menu, and whenever the display configuration changes.
    private void EnsurePillReachable()
    {
        var screen = CurrentScreen();
        if (screen == null || !IsLoaded) return;
        var area = screen.WorkingArea;
        var bounds = new RecoveryAccess.Rect((int)Math.Round(Left), (int)Math.Round(Top), (int)Math.Round(Width), (int)Math.Round(Height));
        var screens = Forms.Screen.AllScreens
            .Select(s => new RecoveryAccess.Rect(s.WorkingArea.X, s.WorkingArea.Y, s.WorkingArea.Width, s.WorkingArea.Height))
            .ToArray();
        if (RecoveryAccess.IsUsablePosition(bounds, screens))
        {
            // Keep the user's horizontal position, but snap to the edge of the monitor the
            // pointer is on, so the bar cannot be left on a display that is gone.
            double center = Math.Clamp(Left + Width / 2, area.Left + IslandGeometry.WindowWidth / 2.0, Math.Max(area.Left + IslandGeometry.WindowWidth / 2.0, area.Right - IslandGeometry.WindowWidth / 2.0));
            PinToTopEdge(center, area.Left, area.Top, area.Right);
            return;
        }
        // Position is on no monitor at all: come back to the top edge of the active screen.
        PinToTopEdge(area.X + area.Width / 2.0, area.Left, area.Top, area.Right);
        SetStatus("Centred", $"Moved back to the top of your screen. Press {RecoveryAccess.MenuShortcutLabel} for the menu", PillState.Done);
    }
    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        if (!IsLoaded) return;
        EnsurePillReachable();
        // A display change can leave the surface mid-morph; settle it without animating.
        ApplyIslandShape(islandExpanded, animate: false);
    }
    // The window is a fixed box; only its horizontal position is meaningful. It is always
    // flush with the top of the working area, like the system's own top-edge surfaces.
    private double islandAnchorX = double.NaN;
    private void PinToTopEdge(double anchorCenterX) => PinToTopEdge(anchorCenterX, SystemParameters.WorkArea);
    private void PinToTopEdge(double anchorCenterX, System.Windows.Rect area) => PinToTopEdge(anchorCenterX, area.Left, area.Top, area.Right);
    // Takes plain numbers so both the WPF work area and a WinForms screen area can be used.
    private void PinToTopEdge(double anchorCenterX, double left, double top, double right)
    {
        Left = IslandGeometry.LeftForAnchor(anchorCenterX, left, right);
        islandAnchorX = Left + IslandGeometry.WindowWidth / 2;
        Top = IslandGeometry.TopFor(top);
        RememberPlacement();
    }
    // The bar came back to the middle of the screen on every launch. Moving it is a preference —
    // people put it where their cursor lives — so the position is remembered and restored.
    // Only the horizontal anchor: the vertical position is always the top edge by design.
    private void RememberPlacement()
    {
        try
        {
            var preferences = Preferences.Load();
            if (preferences.PillAnchorX is double existing && Math.Abs(existing - islandAnchorX) < 1) return;
            preferences.PillAnchorX = islandAnchorX;
            preferences.Save();
        }
        catch { /* A remembered position is a convenience, never a requirement. */ }
    }
    private void DragPill(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed) return;
        if (e.ClickCount == 2) { PinToTopEdge(SystemParameters.WorkArea.Left + SystemParameters.WorkArea.Width / 2, SystemParameters.WorkArea); return; }
        try { DragMove(); }
        catch (InvalidOperationException) { return; } // Button released between press and drag.
        PinToTopEdge(Left + IslandGeometry.WindowWidth / 2, SystemParameters.WorkArea);
    }

    // Dynamic Island style morph. The surface's bounds are the real animated property, so
    // the shape itself grows rather than a scaled copy of it. Content cross-fades, and when
    // the island opens it arrives just after the shape, the way content is revealed once the
    // island has opened. Everything is skipped for reduced motion or high contrast.
    private bool islandExpanded;
    private static bool IslandMotionAllowed => SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;
    private double IslandContentWidth()
    {
        // Measure even while collapsed, so the island opens to the right size in one motion
        // instead of opening narrow and then widening.
        PillContent.Measure(new Size(double.PositiveInfinity, IslandGeometry.ExpandedHeight));
        double width = Math.Max(PillContent.ActualWidth, PillContent.DesiredSize.Width);
        return width > 0 ? width + 28 : 150;
    }
    // One place decides what the surface looks like. "Settle" is the state the island must
    // converge to for the current pillVisualState; the animated path is only a transition
    // towards it, and every animation ends by re-applying it. That makes a stuck or
    // half-faded pill impossible: whatever interrupts a morph, the next layout pass or
    // state change lands back on a fully consistent shape, opacity and visibility.
    private void ApplyIslandShape(bool expanded, bool animate)
    {
        islandExpanded = expanded;
        if (animate && IslandMotionAllowed && IsVisible && PillSurface.IsLoaded)
        {
            double width = expanded ? IslandGeometry.ExpandedWidth(IslandContentWidth()) : IslandGeometry.CollapsedWidth;
            StartMorph(expanded ? IslandShape.Expanded(width) : IslandShape.Collapsed,
                expanded ? IslandGeometry.ExpandDuration : IslandGeometry.CollapseDuration);
            return; // The morph owns the shape until it completes and settles.
        }
        StopMorph();
        SettleIsland();
    }
    // One morph, driven frame by frame from a single interpolator. Every value that describes
    // the shape comes from IslandShape.Lerp, so width, height, radius and offset cannot drift
    // apart; the radius is derived from the live height and is therefore always a capsule.
    //
    // The frames come from CompositionTarget.Rendering, not a 16 ms DispatcherTimer. A timer is
    // only sampled by the UI thread when it happens to be free, so on a loaded machine its ticks
    // land unevenly, sit in the same frame as each other, or arrive twice as far apart as asked —
    // which reads as jitter and judder. Rendering fires once per composed frame, timed by the
    // compositor, and every frame is delivered to the screen: one shape per frame, no more and no
    // less. The morph also advances by the frame's *real* elapsed time, so a frame that was long
    // (a slow layout pass, a sleeping machine) moves further instead of showing a jump.
    private IslandMorphState? morphState;
    private TimeSpan morphTicks;
    private void StartMorph(IslandShape target, TimeSpan duration)
    {
        if (morphState is { Running: true }) morphState.Retarget(target, duration);
        else morphState = IslandMorphState.Start(CurrentShape(), target, duration);
        // Both layers are laid out and hit-test-inert for the duration; only the arriving one
        // takes clicks once the morph settles.
        PillContent.IsHitTestVisible = false;
        IslandDots.IsHitTestVisible = false;
        // Opening stops the resting pulse: two independent motions over one surface read as noise.
        if (islandExpanded) IdleDot.BeginAnimation(UIElement.OpacityProperty, null);
        morphTicks = TimeSpan.Zero;
        CompositionTarget.Rendering -= OnMorphFrame;
        CompositionTarget.Rendering += OnMorphFrame;
    }
    private void StopMorph()
    {
        morphState?.Stop();
        CompositionTarget.Rendering -= OnMorphFrame;
    }
    private void OnMorphFrame(object? sender, EventArgs e)
    {
        if (morphState is not { Running: true }) { StopMorph(); SettleIsland(); return; }
        // RenderingEventArgs gives the composition clock, which is the same clock the frame will be
        // presented on. A negative or repeated stamp (possible on resume) advances by nothing.
        var now = e is RenderingEventArgs args ? args.RenderingTime : morphTicks + TimeSpan.FromMilliseconds(16);
        var delta = now > morphTicks ? now - morphTicks : TimeSpan.Zero;
        morphTicks = now;
        if (!morphState.Advance(delta, out var shape))
        {
            // The final frame is the exact resting shape, so a morph never lands a fraction short.
            StopMorph();
            SettleIsland();
            return;
        }
        ApplyShape(shape, final: false);
    }
    // The horizontal offset is interpolated in the same shape as everything else, so the surface
    // slides as it grows instead of snapping to centre when the morph ends.
    private IslandShape CurrentShape() => new(
        PillSurface.ActualWidth > 0 ? PillSurface.ActualWidth : PillSurface.Width,
        PillSurface.ActualHeight > 0 ? PillSurface.ActualHeight : PillSurface.Height,
        SurfaceShift.X,
        PillContent.Opacity,
        IslandDots.Opacity);
    private void ApplyShape(IslandShape shape, bool final)
    {
        // Setting these directly wins over any property animation; a leftover animation holding
        // the radius is exactly what produced the boxed pill.
        PillSurface.Width = shape.Width;
        PillSurface.Height = shape.Height;
        PillSurface.CornerRadius = new CornerRadius(shape.Radius);
        SurfaceShift.X = shape.Left;
        PillContent.Opacity = shape.TextOpacity;
        IslandDots.Opacity = shape.DotsOpacity;
        // The resting bar only ever shows its dots; the open pill only ever its content. During
        // a morph both are visible and cross-fading, and neither is clickable until it settles.
        PillContent.Visibility = shape.TextOpacity > 0.01 ? Visibility.Visible : Visibility.Collapsed;
        IslandDots.Visibility = shape.DotsOpacity > 0.01 ? Visibility.Visible : Visibility.Collapsed;
        PillContent.IsHitTestVisible = final && islandExpanded;
        // A small, subtle scale as the content arrives. It is driven from the same interpolated
        // opacity as the content itself rather than by its own animation, so it cannot outlive
        // the morph and leave the label permanently shrunk.
        double scale = 0.92 + 0.08 * Math.Clamp(shape.TextOpacity, 0, 1);
        PillScale.ScaleX = scale; PillScale.ScaleY = scale;
    }
    // The single source of truth for the resting appearance. Safe to call at any time,
    // including in the middle of a morph, and it is what every finished morph ends with.
    private void SettleIsland()
    {
        StopMorph();
        bool expanded = islandExpanded;
        double width = expanded ? IslandGeometry.ExpandedWidth(IslandContentWidth()) : IslandGeometry.CollapsedWidth;
        var shape = expanded ? IslandShape.Expanded(width) : IslandShape.Collapsed;
        ApplyShape(shape, final: true);
        PillSurface.Cursor = expanded ? AppCursors.Hand : AppCursors.Arrow;
        PillContent.IsHitTestVisible = true;
        IslandDots.IsHitTestVisible = false;
        if (!expanded) { PillContent.Visibility = Visibility.Collapsed; PillContent.Opacity = 0; IslandDots.Visibility = Visibility.Visible; IslandDots.Opacity = 1; PulseIdleDot(); }
        else { IslandDots.Visibility = Visibility.Collapsed; IslandDots.Opacity = 0; PillContent.Visibility = Visibility.Visible; PillContent.Opacity = 1; }
        PillScale.ScaleX = 1; PillScale.ScaleY = 1;
        // Re-anchor so the window's edge never drifts off screen as the surface grows.
        if (!double.IsNaN(islandAnchorX) && IsLoaded) PinToTopEdge(islandAnchorX);
    }
    // The resting bar's green dot breathes slowly, so the app looks awake even when nothing is
    // happening. 2.6 s is slow enough to read as calm rather than as a notification demanding
    // attention, and it stops the moment the pill opens so the two motions never compete.
    private void PulseIdleDot()
    {
        if (!Lively.MotionAllowed) { IdleDot.Opacity = 1; return; }
        var breathe = new DoubleAnimation(1, 0.35, TimeSpan.FromSeconds(1.3))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        IdleDot.BeginAnimation(UIElement.OpacityProperty, breathe);
    }
    // Called after every status change. A status swap inside the open island only re-measures
    // and nudges the width; only a collapsed <-> expanded flip runs the morph.
    private void UpdateIslandShape(bool animate = true)
    {
        bool shouldExpand = !PillVisibilityPolicy.IsCollapsed(pillVisualState ?? "idle", Preferences.Load().HidePillWhenIdle, hotkeyRegistered, notificationArea != null);
        // Hover opens the resting bar; it never collapses an active pill.
        shouldExpand = PillHoverPolicy.ShouldExpand(shouldExpand, hoverExpanded, pillHidden: !IsVisible);
        if (!IsVisible) { ApplyIslandShape(shouldExpand, animate: false); return; }
        if (shouldExpand == islandExpanded)
        {
            // Same shape: an open island may still need to widen for a longer status, and a
            // resting pill must still be fully consistent.
            if (shouldExpand && PillSurface.IsLoaded) RefreshIslandWidth();
            if (!animate) SettleIsland();
            return;
        }
        ApplyIslandShape(shouldExpand, animate);
    }
    // A longer status text widens the open island without re-running the entrance.
    private void RefreshIslandWidth()
    {
        if (!islandExpanded) return;
        double width = IslandGeometry.ExpandedWidth(IslandContentWidth());
        if (Math.Abs(width - PillSurface.Width) < 1)
        {
            // Same width, but the corner radius is still derived from the current height: a
            // status change must never be able to leave the surface boxed.
            PillSurface.CornerRadius = new CornerRadius(IslandGeometry.RadiusFor(true, PillSurface.Width, PillSurface.Height));
            return;
        }
        if (!IslandMotionAllowed || !PillSurface.IsLoaded) { SettleIsland(); return; }
        // A status swap inside the open island only changes the width; it runs through the same
        // interpolator as a full morph so the outline stays a capsule while it widens.
        StartMorph(IslandShape.Expanded(width), IslandGeometry.WidenDuration);
    }
}