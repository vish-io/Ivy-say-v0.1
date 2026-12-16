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
    private ForegroundActionTracker? foregroundActions;
    private readonly ActionApprovalCoordinator actionApprovals = new();
    private readonly ActionLatencyMetrics actionLatencyMetrics = new();
    private ActionLatencySession? actionLatency;
    private AudioRecorder? recorder;
    private ChunkedTranscription? chunkSession;
    private LocalActionSpeech? localActionSpeech;
    private Task<ActionPreparation.Snapshot?>? actionPreparation;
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
    private bool menuHotkeyRegistered, undoHotkeyRegistered, commandHotkeyRegistered, actionsHotkeyRegistered;
    private const int actionsHotkeyId = 9199;
    private ShortcutBinding actionsShortcut = ShortcutBinding.None;
    private const int commandHotkeyId = 9197;
    private ShortcutBinding commandShortcut = ShortcutBinding.None;
    private bool commandRecording, actionsRecording, actionsCancelled;
    private WindowActionTarget? actionWindowTarget;
    private ActionWakeListener? wakeListener;
    private Task? wakeStartup;
    private int wakeGeneration;
    private bool wakeLocked, waking;
    private string wakeStatus = "Wake listening is off.";
    private CommandSelection.Snapshot? commandSelection;
    private const int menuHotkeyId = 9196, undoHotkeyId = 9198;
    // Quick undo: the last insertion this app made, so "that came out wrong" has an answer.
    private readonly UndoBuffer undoBuffer = new();
    private ShortcutBinding undoShortcut = ShortcutBinding.Default;
    private int learningGeneration;
    private int hotkeyId = 1;
    private ShortcutBinding currentShortcut;
    private HoldShortcut? holdShortcut;
    private bool holdSession, holdReleased;
    private bool shortcutCapture;
    private SettingsView? settings;
    // "Settings is open" is a property of the Garden now, not of a window of its own. One place
    // answers it, so the pill, learning and the target guard cannot disagree.
    private bool SettingsOpen => garden is { IsShowingSettings: true };
    private GardenWindow? garden;
    // The pill's state, readable by any other surface. Updated only by SetStatus.
    private PillState CurrentPillState { get; set; } = PillState.Idle;
    private string? lastProblemText;
    private NotificationArea? notificationArea;
    private (string Text, string Explanation, bool AllowUnsafeCopy)? pendingRecovery;
    private HwndSource? source;
    private readonly DispatcherTimer idleHideTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private bool postInsertionRestPending;
    private bool suppressHoverUntilLeave;
    // 80 ms is imperceptible to the user and costs nothing: the check is one GetCursorPos call.
    private readonly DispatcherTimer hoverTimer = new() { Interval = TimeSpan.FromMilliseconds(80) };
    private readonly DispatcherTimer lifeTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly IvyIdleReactions idleReactions = new();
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
    private readonly DispatcherTimer actionSilenceTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private bool actionSpeechSeen, actionVoiceFinish;
    private CancellationTokenSource? actionVoiceControlCancel;
    private ActionWakeListener? processingStopListener;
    private bool processingStopAvailable;
    private Task? processingStopShutdown;
    private int actionSessionVersion;
    private DateTime wakeCooldownUntil = DateTime.MinValue;
    private double actionLastSound;
    private readonly DispatcherTimer recordingTimer = new() { Interval = TimeSpan.FromSeconds(115) };
    public MainWindow(bool startupLaunch = false) : this(startupLaunch, null, null, null) { }
    internal MainWindow(bool startupLaunch, ITranscriber? transcriber, IFormatter? formatter, ITextInserter? inserter)
    {
        provider = new GroqDictationProvider();
        session = new SessionCoordinator(transcriber ?? provider, formatter ?? provider, inserter ?? new WindowsTextInserter());
        InitializeComponent();
        IvyVoice.IsBlocked = () => session.State != SessionCoordinator.Phase.Idle || recorder != null || CurrentPillState != PillState.Idle;
        // The tray icon must exist before anything that can be slow or throw, and the pill
        // fallback is wired into it so a broken pill never strands the user.
        try { notificationArea = new NotificationArea(ShowSettingsFromMenu, () => Application.Current.Shutdown(), RecoverLast, ChangeMode, () => pendingRecovery != null, () => FormattingModes.Label(Preferences.Load().FormattingMode), ShowRecoveryMenu, ToggleNotes, ShowGarden); }
        catch { notificationArea = null; } // Do not hide the only UI if the tray icon cannot be created.
        var work = SystemParameters.WorkArea;
        double startAnchor = work.Left + work.Width / 2;
        double startBottom = work.Bottom - IslandGeometry.BottomGap;
        try
        {
            var savedPreferences = Preferences.Load();
            if (savedPreferences.PillAnchorX is double sx && double.IsFinite(sx)) startAnchor = sx;
            if (savedPreferences.PillAnchorY is double sy && double.IsFinite(sy)) startBottom = sy;
        }
        catch { }
        PositionPill(startAnchor, startBottom, remember: false);
        levelTimer.Tick += (_, _) =>
        {
            if (recorder == null || !InputMeter.IsVisible) return;
            InputMeter.Level = recorder.Level;
            // The vine grows with the real level, so a quiet room keeps a short stem.
            Bud.Level = recorder.Level;
            // The level tick is already 60 a second, so the elapsed chip rides on it instead of
            // starting a second timer that would eventually disagree with the audio.
            string clock = ElapsedLabel();
            if (TimerText.Text != clock) TimerText.Text = clock;
            // While the room is quiet the bars still move gently: a dead meter reads as a dead app.
            if (Lively.MotionAllowed) InputMeter.Repaint();
        };
        chunkTimer.Tick += (_, _) => { if (recorder != null) chunkSession?.Update(recorder.SnapshotPcm()); };
        actionSilenceTimer.Tick += async (_, _) =>
        {
            if (!actionsRecording || recorder == null || busy || listeningStartedAt == null) { actionSilenceTimer.Stop(); return; }
            try { localActionSpeech?.Feed(recorder.SnapshotPcm()); }
            catch { actionSilenceTimer.Stop(); await StopIvyActionAsync(); garden?.SetActionStatus("Local speech stopped. Check the Windows recognizer and try again."); return; }
            double seconds = listeningStartedAt.Elapsed.TotalSeconds;
            if ((localActionSpeech != null || seconds >= 1) && recorder.Level >= .035) { actionSpeechSeen = true; actionLastSound = seconds; }
            if (seconds >= ActionVoiceControl.MaximumActionSeconds)
            {
                actionSilenceTimer.Stop();
                wakeCooldownUntil = DateTime.UtcNow.AddSeconds(ActionVoiceControl.WakeCooldownSeconds);
                await StopIvyActionAsync();
                garden?.SetActionStatus("Stopped after 20 seconds. Wake listening is paused for one minute.");
                _ = ResumeWakeAfterCooldownAsync();
            }
            else if (actionSpeechSeen && seconds - actionLastSound >= 1.5) { actionSilenceTimer.Stop(); garden?.SetActionStatus("Transcribing…"); await ToggleAsync(); }
            else if (!actionSpeechSeen && seconds >= ActionVoiceControl.NoSpeechSeconds) { actionSilenceTimer.Stop(); await StopIvyActionAsync(); garden?.SetActionStatus("Stopped: no request was heard."); }
        };
        recordingTimer.Tick += async (_, _) => { recordingTimer.Stop(); if (recorder != null) await ToggleAsync(); };
        historyCleanupTimer.Tick += (_, _) => _ = CleanupHistoryAsync();
        historyCleanupTimer.Start();
        _ = CleanupHistoryAsync();
        // Deleted notes are kept for a week, then removed, so Trash does not grow forever.
        try { Task.Run(() => NotesStore.CleanTrash(null, TimeSpan.FromDays(7))); } catch { }
        SourceInitialized += OnSourceInitialized;
        hoverTimer.Tick += (_, _) => PollPillHover();
        lifeTimer.Tick += (_, _) => PollLife();
        idleHideTimer.Tick += (_, _) =>
        {
            idleHideTimer.Stop();
            if (recorder != null || busy)
            {
                // Completion may still be finishing bookkeeping. Do not lose the fast return.
                if (postInsertionRestPending) { idleHideTimer.Interval = TimeSpan.FromMilliseconds(20); idleHideTimer.Start(); }
                return;
            }
            if (postInsertionRestPending)
            {
                postInsertionRestPending = false;
                hoverExpanded = false;
                suppressHoverUntilLeave = true;
                SetStatus("Ready", shortcutLabel, PillState.Idle);
                if (islandExpanded) ApplyIslandShape(false, animate: true);
                if (PillVisibilityPolicy.ShouldHide(Preferences.Load().HidePillWhenIdle, hotkeyRegistered, false, false, SettingsOpen, notificationArea != null)) Hide();
                return;
            }
            // A pointer resting near the bar is the user looking at it. Do not pull it back down
            // from under them; the hover poll re-arms this when the pointer leaves.
            if (hoverExpanded) return;
            // Resting comes first: a finished dictation shrinks back to the bar, and only a
            // user who asked for "hide when idle" never sees it happen.
            if (islandExpanded) ApplyIslandShape(false, animate: true);
            if (PillVisibilityPolicy.ShouldHide(Preferences.Load().HidePillWhenIdle, hotkeyRegistered, recorder != null, busy, SettingsOpen, notificationArea != null)) Hide();
        };
        // Whenever nothing is recording, make sure the endpoint is held open. Cheap: it only
        // reopens when the handle is gone or the user changed the saved device.
        keeperTimer.Tick += (_, _) =>
        {
            if (recorder != null || busy || wakeListener != null || wakeStartup != null) return;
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
            lifeTimer.Start();
            EnsurePillReachable();
            var loaded = Preferences.Load();
            if (loaded.KeepMicrophoneReady) microphoneKeeper.Start(loaded.Microphone);
            _ = StartWakeAsync();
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
            // here would be the same behaviour by a different door. The bar rests collapsed at
            // the bottom of the screen instead, and StartsExpanded (above) still shows the version first.
            else ScheduleIdleHide();
        };
        Closed += (_, _) => { foregroundActions?.Dispose(); IvyVoice.Stop(); IvyVoice.IsBlocked = null; updateCheckTimer.Stop(); updateInstallTimer.Stop(); if (stagedUpdate != null) AutomaticUpdates.DeleteStage(stagedUpdate.Directory); updater.Dispose(); levelTimer.Stop(); keeperTimer.Stop(); microphoneKeeper.Dispose(); notificationArea?.Dispose(); holdShortcut?.Dispose(); idleHideTimer.Stop(); StopMorph(); hoverTimer.Stop(); lifeTimer.Stop(); actionSilenceTimer.Stop(); recordingTimer.Stop(); chunkTimer.Stop(); historyCleanupTimer.Stop(); DictationHistory.Invalidate(); lifetime.Cancel(); recordingCancellation?.Cancel(); recorder?.Dispose(); if (hotkeyRegistered && source != null) Native.UnregisterHotKey(source.Handle, hotkeyId); if (undoHotkeyRegistered && source != null) Native.UnregisterHotKey(source.Handle, undoHotkeyId); if (menuHotkeyRegistered && source != null) Native.UnregisterHotKey(source.Handle, menuHotkeyId); if (commandHotkeyRegistered && source != null) Native.UnregisterHotKey(source.Handle, commandHotkeyId); if (actionsHotkeyRegistered && source != null) Native.UnregisterHotKey(source.Handle, actionsHotkeyId); SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged; SystemEvents.SessionSwitch -= OnSessionSwitch; _ = StopWakeAsync(); source?.RemoveHook(Hook); provider.Dispose(); lifetime.Dispose(); };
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
        // Only two shortcuts are pre-assigned now: the way back in when the pill is unreachable
        // (the very last resort, so it cannot be the user's to configure away), and quick undo.
        // Everything else -- dictation, notes, quick notes, tone, adding a word -- is either the
        // user's own combination or a button, because a key nobody chose is a key that may collide.
        menuHotkeyRegistered = Native.RegisterHotKey(source.Handle, menuHotkeyId, RecoveryAccess.MenuModifiers, RecoveryAccess.MenuKey);
        bool preferencesReadable = Preferences.TryLoad(out var preferences);
        // Startup is fixed behaviour now: every signed-in launch is registered, and a Windows
        // block is reported rather than silently accepted.
        if (preferencesReadable) { try { StartupRegistration.Set(ProductDefaults.StartOnLogin); } catch { startupRegistrationFailed = true; } }
        else startupRegistrationFailed = true;
        undoShortcut = new ShortcutBinding(preferences.UndoShortcutKey, preferences.UndoShortcutModifiers, false);
        undoHotkeyRegistered = undoShortcut.Valid && Native.RegisterHotKey(source.Handle, undoHotkeyId, undoShortcut.Modifiers | Native.MOD_NOREPEAT, (uint)undoShortcut.Key);
        commandShortcut = new ShortcutBinding(preferences.CommandShortcutKey, preferences.CommandShortcutModifiers, false);
        commandHotkeyRegistered = commandShortcut.Valid && Native.RegisterHotKey(source.Handle, commandHotkeyId, commandShortcut.Modifiers | Native.MOD_NOREPEAT, (uint)commandShortcut.Key);
        actionsShortcut = new ShortcutBinding(preferences.ActionsShortcutKey, preferences.ActionsShortcutModifiers, false);
        actionsHotkeyRegistered = actionsShortcut.Valid && Native.RegisterHotKey(source.Handle, actionsHotkeyId, actionsShortcut.Modifiers | Native.MOD_NOREPEAT, (uint)actionsShortcut.Key);
        currentShortcut = ShortcutBinding.From(preferences);
        string? error = ConfigureShortcut(currentShortcut, true);
        if (!currentShortcut.Valid)
            SetStatus("Set your shortcut", "Choose your dictation key in Settings", PillState.Problem);
        else if (error != null) SetStatus($"{SettingsView.ShortcutLabel(currentShortcut)} is taken", "Choose a different key in Settings", PillState.Problem);
        else if (startupRegistrationFailed) SetStatus("Startup blocked", "Windows blocked starting with Windows; see Settings", PillState.Problem);
        else SetStatus("Ready", shortcutLabel, PillState.Idle);
        EnsurePillReachable();
        foregroundActions = new ForegroundActionTracker();
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        SystemEvents.SessionSwitch += OnSessionSwitch;
    }
    // The undo shortcut is registered on its own id and its own key, so the two can never
    // shadow each other. A failure here leaves the previous one working, like the dictation key.
    private string? ConfigureActionsShortcut(ShortcutBinding next)
    {
        if (source == null) return "Shortcut registration is not ready.";
        if (next == actionsShortcut && actionsHotkeyRegistered) return null;
        if (next.Valid && ((next.Key == currentShortcut.Key && next.Modifiers == currentShortcut.Modifiers) || next == undoShortcut || next == commandShortcut)) return "Choose a different shortcut; this one is already in use.";
        if (actionsHotkeyRegistered) Native.UnregisterHotKey(source.Handle, actionsHotkeyId);
        if (next.Valid && !Native.RegisterHotKey(source.Handle, actionsHotkeyId, next.Modifiers | Native.MOD_NOREPEAT, (uint)next.Key))
        {
            actionsHotkeyRegistered = actionsShortcut.Valid && Native.RegisterHotKey(source.Handle, actionsHotkeyId, actionsShortcut.Modifiers | Native.MOD_NOREPEAT, (uint)actionsShortcut.Key);
            return "Windows could not register that shortcut. Choose another.";
        }
        actionsShortcut = next; actionsHotkeyRegistered = next.Valid;
        return null;
    }

    private string? ConfigureCommandShortcut(ShortcutBinding next)
    {
        if (source == null) return "Shortcut registration is not ready.";
        if (next == commandShortcut && commandHotkeyRegistered) return null;
        if (next.Valid && ((next.Key == currentShortcut.Key && next.Modifiers == currentShortcut.Modifiers) || next == undoShortcut || next == actionsShortcut)) return "Choose a different shortcut; this one is already in use.";
        if (commandHotkeyRegistered) Native.UnregisterHotKey(source.Handle, commandHotkeyId);
        if (next.Valid && !Native.RegisterHotKey(source.Handle, commandHotkeyId, next.Modifiers | Native.MOD_NOREPEAT, (uint)next.Key))
        {
            commandHotkeyRegistered = commandShortcut.Valid && Native.RegisterHotKey(source.Handle, commandHotkeyId, commandShortcut.Modifiers | Native.MOD_NOREPEAT, (uint)commandShortcut.Key);
            return "Windows could not register that shortcut. Choose another.";
        }
        commandShortcut = next; commandHotkeyRegistered = next.Valid;
        return null;
    }

    private string? ConfigureUndoShortcut(ShortcutBinding next)
    {
        if (source == null || !next.Valid) return "Choose a valid key along with any desired modifiers.";
        if (next == undoShortcut && undoHotkeyRegistered) return null;
        if (next == commandShortcut || next == actionsShortcut) return "This key is already used. Choose another shortcut.";
        // The id is fixed, so the old registration has to go before the new one can be made under
        // it. If the new one is then refused, the old is put back rather than leaving no undo.
        if (undoHotkeyRegistered) Native.UnregisterHotKey(source.Handle, undoHotkeyId);
        if (!Native.RegisterHotKey(source.Handle, undoHotkeyId, next.Modifiers | Native.MOD_NOREPEAT, (uint)next.Key))
        {
            var previous = undoShortcut;
            undoHotkeyRegistered = previous.Valid && Native.RegisterHotKey(source.Handle, undoHotkeyId, previous.Modifiers | Native.MOD_NOREPEAT, (uint)previous.Key);
            return "Windows could not register the undo shortcut. It may already be in use; choose another.";
        }
        undoHotkeyRegistered = true;
        undoShortcut = next;
        return null;
    }
    // Why the shortcut is not working, if it is not. This used to exist only in a pill line that
    // said "Shortcut taken" while Settings went on showing the key as bound, so the two surfaces
    // disagreed about the same fact. It lives here, is set in exactly one place, and both the pill
    // and Settings read it.
    private string? shortcutProblem;
    private string? ShortcutFailure(string message)
    {
        shortcutProblem = message;
        // Both surfaces that show the key are told at the same moment, so neither can go on
        // claiming it works while the other explains why it does not.
        settings?.ReportShortcutProblem(message);
        if (garden != null) garden.ShortcutProblem = message;
        return message;
    }
    private void ClearShortcutProblem()
    {
        shortcutProblem = null;
        settings?.ReportShortcutProblem(null);
        if (garden != null) garden.ShortcutProblem = null;
    }

    private string? ConfigureShortcut(ShortcutBinding next, bool force = false)
    {
        if (source == null || !next.Valid) return ShortcutFailure("Choose a valid key along with any desired modifiers.");
        if (actionsShortcut.Valid && next.Key == actionsShortcut.Key && next.Modifiers == actionsShortcut.Modifiers) return ShortcutFailure("This key is used by Ivy Actions. Choose another shortcut.");
        if (commandShortcut.Valid && next.Key == commandShortcut.Key && next.Modifiers == commandShortcut.Modifiers) return ShortcutFailure("This key is used by Command Mode. Choose another shortcut.");
        if (!force && (busy || recorder != null || holdSession)) return "Finish the current dictation before changing its shortcut.";
        if (!force && next == currentShortcut && hotkeyRegistered) return null;
        HoldShortcut? newHook = null;
        int nextId = hotkeyId == 1 ? 2 : 1;
        try
        {
            if (next.Hold)
                newHook = new HoldShortcut(next, () => !busy && recorder == null && !holdSession && !shortcutCapture, () => { var captured = Native.CaptureForeground(); Dispatcher.BeginInvoke(new Action(() => HoldPressed(captured))); }, () => Dispatcher.BeginInvoke(new Action(HoldReleased)));
            else if (!Native.RegisterHotKey(source.Handle, nextId, next.Modifiers | Native.MOD_NOREPEAT, (uint)next.Key))
                return ShortcutFailure("Windows will not give Ivy Say this key. It is in use by another app, so it will not start a dictation until you pick a different one.");
        }
        catch (Exception) { newHook?.Dispose(); return ShortcutFailure("Windows will not let Ivy Say use this key for hold-to-speak. Your previous shortcut remains active."); }
        if (hotkeyRegistered && !currentShortcut.Hold) Native.UnregisterHotKey(source.Handle, hotkeyId);
        holdShortcut?.Dispose(); holdShortcut = newHook;
        currentShortcut = next; hotkeyId = nextId; hotkeyRegistered = true;
        shortcutLabel = SettingsView.ShortcutLabel(next);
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
            hotkeyRegistered = false; ShowPill();
            SetStatus($"{SettingsView.ShortcutLabel(currentShortcut)} is taken", "Choose a different key in Settings", PillState.Problem);
        }
    }
    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == 0x0021) { handled = true; return new IntPtr(3); } // WM_MOUSEACTIVATE: interact without stealing the dictation target.
        if (msg == Native.WM_HOTKEY && wParam.ToInt32() == actionsHotkeyId && actionsHotkeyRegistered && !shortcutCapture)
        {
            handled = true;
            if (actionsRecording && busy)
            {
                _ = StopIvyActionAsync(); // Emergency stop also works during transcription and confirmation.
            }
            else if (!busy && (recorder == null || actionsRecording) && Preferences.Load().IvyActionsEnabled)
            {
                var actionTarget = recorder == null ? (foregroundActions?.ForGarden() ?? WindowActionTarget.CaptureForeground()) : null;
                if (garden?.IsVisible != true) ShowGarden();
                if (garden != null) garden.StartPage = 3;
                _ = ToggleIvyActionAsync(actionTarget);
            }
            return IntPtr.Zero;
        }
        if (msg == Native.WM_HOTKEY && wParam.ToInt32() == undoHotkeyId && undoHotkeyRegistered && !shortcutCapture)
        {
            handled = true;
            UndoLastDictation();
            return IntPtr.Zero;
        }
        if (msg == Native.WM_HOTKEY && wParam.ToInt32() == commandHotkeyId && commandHotkeyRegistered && !shortcutCapture)
        {
            handled = true;
            if (!busy && !actionsRecording && (recorder == null || commandRecording))
            {
                bool starting = recorder == null;
                if (starting) commandRecording = true;
                _ = ToggleAsync(starting ? Native.CaptureForeground() : default);
            }
            return IntPtr.Zero;
        }
        if (msg == Native.WM_HOTKEY && wParam.ToInt32() == hotkeyId && !currentShortcut.Hold && !shortcutCapture && !commandRecording && !actionsRecording) { handled = true; var captured = recorder == null && !busy ? Native.CaptureForeground() : default; _ = ToggleAsync(captured); }
        return IntPtr.Zero;
    }
    private async void HoldPressed((IntPtr Window, uint ProcessId) captured)
    {
        if (shortcutCapture || busy || recorder != null || holdSession || commandRecording || actionsRecording) return;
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

    private async Task ToggleAsync((IntPtr Window, uint ProcessId) captured = default)
    {
        if (busy) return;
        idleHideTimer.Stop();
        postInsertionRestPending = false;
        if (recorder == null)
        {
            LearningFeedback.Cancel("Learning check stopped because a new dictation started.");
            learningGeneration++; // A new dictation invalidates any pending edit observation.
            bool localAction = actionsRecording && Preferences.Load().IvyActionsLocalSpeech;
            if (!KeyStore.Exists && !localAction) { commandRecording = false; actionsRecording = false; garden?.SetActionStatus("Add a Groq key in Settings or choose local Actions speech."); ShowPill(); ShowSettings(); return; }
            idleReactions.Reset();
            IvyVoice.Stop(); // Cancel even an asynchronously preparing utterance before microphone setup.
            if (!session.TryBegin()) { commandRecording = false; actionsRecording = false; return; }
            string startStage = "Setup";
            try
            {
                await StopWakeAsync().WaitAsync(TimeSpan.FromSeconds(6), lifetime.Token);
                var settingsSnapshot = Preferences.Load();
                if (settingsSnapshot.LearnCorrections || settingsSnapshot.LearnAppStyles) LearningFeedback.Finish("No learning check has completed for the current dictation yet.");
                target = captured.Window;
                targetProcessId = captured.ProcessId;
                if (!actionsRecording && (target == IntPtr.Zero || target == source?.Handle)) throw new InvalidOperationException("Focus the app where you want to type first.");
                targetControl = actionsRecording ? IntPtr.Zero : Native.FocusedControl(target);
                if (commandRecording)
                {
                    if (Native.AssessTarget(target).risky) throw new InvalidOperationException("Command Mode is not available in terminals or consoles.");
                    commandSelection = await CorrectionReader.TryAsync(() => CommandSelection.Capture(target, targetProcessId)).WaitAsync(TimeSpan.FromSeconds(2), lifetime.Token);
                    if (commandSelection == null) throw new InvalidOperationException("Can't read this field's selection. Use a supported non-password text field.");
                    if (Native.GetForegroundWindow() != target || Native.FocusedControl(target) != targetControl) throw new InvalidOperationException("Focus changed before Command Mode started.");
                }
                // Record the user's target before showing the non-activating pill.
                ShowPill();
                settingsTargetElement = null;
                // Settings is a page of the Garden now, so the window to compare against is the
                // Garden's. The rule is unchanged: inside Settings, only a real editable field
                // takes dictation, and the API-key field never does.
                if (!actionsRecording && garden is { IsShowingSettings: true } && settings is { } settingsPage && new WindowInteropHelper(garden).Handle == target)
                {
                    // Win32 exposes only WPF's top-level HWND, not which WPF control has focus.
                    // Do not dictate into buttons or secret-key fields, and remember the exact editor.
                    if (Keyboard.FocusedElement is not TextBoxBase editor || !editor.IsEnabled || editor.IsReadOnly || settingsPage.IsSecretEditor(editor))
                        throw new InvalidOperationException("Click an editable text box before starting dictation. The API key field cannot be used for dictation.");
                    settingsTargetElement = editor;
                }
                // WPF editors share an HWND. Remember the precise practice box so switching
                // controls or pages can never redirect a dictation to a different field.
                if (!actionsRecording && garden is { } home && new WindowInteropHelper(home).Handle == target && home.IsPracticeTarget(Keyboard.FocusedElement))
                    settingsTargetElement = (TextBoxBase)Keyboard.FocusedElement;
                if (!actionsRecording && !commandRecording && notesWindow is { IsVisible: true })
                {
                    // Notes is open, so a dictation belongs to the note even after the user looks
                    // away: reading something in a browser with a note open and pressing the
                    // shortcut is the single most likely thing this feature is for, and it used
                    // to type into the browser instead. Anything focused inside Notes wins; a
                    // different app keeps its own insertion unless the note path was started
                    // explicitly. This is the "capture into the open note" rule, applied plainly.
                    if (notesWindow.IsActive)
                    {
                        noteInsertTarget ??= text => notesWindow?.InsertDictation(text);
                        target = IntPtr.Zero; targetControl = IntPtr.Zero;
                    }
                }
                string keySnapshot = KeyStore.Exists ? KeyStore.Load() : "";
                recordingKey = keySnapshot;
                var personal = !actionsRecording && (settingsSnapshot.UsePersonalization || settingsSnapshot.UseSnippets || settingsSnapshot.LearnCorrections || settingsSnapshot.LearnAppStyles) ? PersonalizationStore.Load() : new PersonalizationData();
                string vocabulary = string.Join("\n", new[] { settingsSnapshot.UsePersonalization ? personal.Vocabulary : "", settingsSnapshot.LearnCorrections ? personal.LearnedWords : "" }.Where(x => x.Length > 0));
                string hints = actionsRecording ? "" : vocabulary.Length > 0 ? PersonalizationRules.BuildPrompt(vocabulary, settingsSnapshot.SpellingHints) : settingsSnapshot.SpellingHints;
                recordingPreferences = settingsSnapshot;
                // History shows which app the text went into, so resolve the name whenever any of
                // the three features that can read it is on.
                recordingAppName = !actionsRecording && (settingsSnapshot.UseAppContext || settingsSnapshot.LearnAppStyles || settingsSnapshot.HistoryEnabled) && (settingsSnapshot.Polish || settingsSnapshot.HistoryEnabled) && captured.ProcessId != 0
                    ? Task.Run(() => Native.ResolveProcessName(captured)) : null;
                recordingPersonal = personal;
                IntPtr contextControl = targetControl;
                recordingNearby = !actionsRecording && settingsSnapshot.UseNearbyText && settingsSnapshot.Polish && settingsTargetElement == null && captured.ProcessId != 0 && targetControl != IntPtr.Zero
                    ? CorrectionReader.TryAsync(() => NearbyContextReader.Read(captured, contextControl)) : null;
                recordingHistoryGeneration = DictationHistory.Generation;
                recordingHistoryTarget = !actionsRecording && settingsSnapshot.HistoryEnabled && settingsTargetElement == null && captured.ProcessId != 0 && contextControl != IntPtr.Zero
                    ? HistoryFieldSafety.TryAsync(() => HistoryFieldSafety.Capture(captured, contextControl)) : null;
                recordingCancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                chunkSession = new ChunkedTranscription(Preferences.TranscribeAfterSeconds, settingsSnapshot.CompressionKbps, hints,
                    (audio, opus, prompt, token) => session.TranscribeAsync(audio, opus, keySnapshot, settingsSnapshot.Language, prompt, token), recordingCancellation.Token);
                // Borrow the handle the keeper already holds. Opening a second handle on the
                // same input is what made the first press fail every time: WinMM does not
                // release a stopped device synchronously, so the new open raced the old one.
                if (actionsRecording && settingsSnapshot.IvyActionsLocalSpeech)
                {
                    startStage = "Local speech";
                    localActionSpeech = await StartLocalActionSpeechAsync(recordingCancellation!.Token);
                }
                startStage = "Microphone";
                recorder = new AudioRecorder(settingsSnapshot.Microphone, microphoneKeeper);
                SetStatus("Getting your mic…", "Wait for Listening before speaking", PillState.Working);
                await recorder.StartAsync(lifetime.Token);
                if (actionsRecording && settingsSnapshot.IvyDesktopCaptureConsent)
                    actionPreparation = ActionPreparation.Start(actionWindowTarget, LocalCaptureAllowed, actionLatencyMetrics, recordingCancellation!.Token);
                recordingTimer.Start();
                if (!actionsRecording) chunkTimer.Start(); // Accidental Actions audio stays local until recording ends.
                CancellationToken token = lifetime.Token;
                _ = Task.Run(async () =>
                {
                    try { if (keySnapshot.Length > 0 && (!actionsRecording || !settingsSnapshot.IvyActionsLocalSpeech)) await session.WarmAsync(keySnapshot, token); }
                    catch { /* Warmup is best-effort and must never prevent recording. */ }
                });
                // A microphone that went away is reported, never silently swapped: the pill says
                // which input is actually recording and how to change it.
                string listeningDetail = actionsRecording ? "Say Ivy done to finish or Ivy stop to cancel" : commandRecording ? "Speak a command; press the command shortcut again to finish" : currentShortcut.Hold ? "Release your shortcut to finish" : "Press shortcut again to finish";
                if (recorder?.SelectionFellBack == true) listeningDetail = recorder.SelectionDetail;
                SetStatus("Listening…",
                    !actionsRecording && !commandRecording && notesWindow is { IsVisible: true } ? "Goes into your open note" : listeningDetail,
                    PillState.Listening);
                // The chime is played through the speakers while the microphone is open, so a
                // user who stops on the chime records the chime. Mark the window and let the
                // stop path explain it instead of pretending the microphone failed.
                if (actionsRecording && settingsSnapshot.IvyActionsLocalSpeech)
                {
                    await StatusSounds.PlayStartAsync(settingsSnapshot.StatusSounds, recordingCancellation!.Token);
                    localActionSpeech!.BeginAt(recorder!.CapturedBytes);
                }
                else StatusSounds.PlayStart(settingsSnapshot.StatusSounds);
                listeningStartedAt = Stopwatch.StartNew();
                if (actionsRecording) { actionSpeechSeen = false; actionLastSound = 0; actionVoiceFinish = false; actionSilenceTimer.Start(); actionVoiceControlCancel = CancellationTokenSource.CreateLinkedTokenSource(recordingCancellation!.Token); _ = MonitorActionRecordingAsync(recorder!, actionVoiceControlCancel.Token); }
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
            catch (Exception ex) { actionPreparation = null; localActionSpeech?.Dispose(); localActionSpeech = null; recordingCancellation?.Cancel(); recordingCancellation?.Dispose(); recordingCancellation = null; chunkSession = null; recordingPreferences = null; recordingPersonal = null; recordingKey = null; recordingAppName = null; recordingNearby = null; recordingHistoryTarget = null; settingsTargetElement = null; recorder?.Dispose(); recorder = null; ShowPill(); ShowError(ex, startStage); }
            finally { session.Prepared(recorder != null); if (recorder == null) { if (actionsRecording) garden?.SetActionStatus(startStage == "Local speech" ? "Local speech couldn't start. Check the Windows English dictation recognizer or choose Groq in Actions setup." : "Couldn't start listening. Check your microphone and try again."); commandRecording = false; actionsRecording = false; commandSelection = null; ScheduleIdleHide(); ResumeMicrophoneKeeper(); _ = StartWakeAsync(); } }
            if (actionsRecording && actionsCancelled && recorder != null) { recordingCancellation?.Cancel(); await ToggleAsync(); }
            return;
        }
        recordingTimer.Stop();
        actionSilenceTimer.Stop();
        actionVoiceControlCancel?.Cancel(); actionVoiceControlCancel?.Dispose(); actionVoiceControlCancel = null;
        chunkTimer.Stop();
        session.BeginProcessing();
        if (actionsRecording) actionLatency?.SpeechEnded();
        var current = recorder;
        bool currentDisposed = false;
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
            try { wav = await current.StopAsync(); if (actionsRecording) { current.Dispose(); currentDisposed = true; } }
            catch (InvalidOperationException ex) when (ex.Message == "Recording was too short. Please try again.")
            {
                // "Too short" is almost never a microphone fault. Say what actually happened,
                // using the real elapsed time and captured size.
                var advice = ShortRecordingGuide.Explain(recordingMs, current.SnapshotPcm().Length);
                SetStatus("Didn't catch that", advice.Explanation, PillState.Problem);
                return;
            }
            if (actionsRecording && actionsCancelled) { garden?.SetActionStatus("Stopped. No action was performed."); return; }
            // Begin a second read-only observation while transcription finishes. It is
            // diagnostic only; every proposed input still captures and revalidates anew.
            Task<ActionPreparation.Snapshot?>? freshPreparation = actionsRecording && recordingPreferences?.IvyDesktopCaptureConsent == true
                ? ActionPreparation.Start(actionWindowTarget, LocalCaptureAllowed, actionLatencyMetrics, sessionToken) : null;
            if (actionsRecording)
            {
                // The recorder has released the device. Stop the keeper before opening the local
                // stop listener; confirmation releases this listener before opening its recorder.
                microphoneKeeper.Stop();
                processingStopAvailable = await StartProcessingStopAsync(sessionToken);
                if (!processingStopAvailable) garden?.SetActionStatus("Voice stop is unavailable during processing. Use Stop or the Actions shortcut.");
            }
            // Audio is 16 kHz, mono, 16-bit PCM with a 44-byte WAV header.
            TimeSpan recordingDuration = TimeSpan.FromSeconds((wav.Length - 44) / 32000d);
            var preferences = recordingPreferences!;
            var personal = recordingPersonal!;
            string formatterVocabulary = string.Join("\n", new[] { preferences.UsePersonalization ? personal.Vocabulary : "", preferences.LearnCorrections ? personal.LearnedWords : "" }.Where(x => x.Length > 0));
            string key = recordingKey!;
            // Always false now: there is no "no checks" level left to grant this. The variable
            // stays because it is what makes direct streaming impossible, which is the point.
            stage = "Transcription";
            var transcriptionTimer = Stopwatch.StartNew();
            string raw;
            if (actionsRecording && preferences.IvyActionsLocalSpeech)
            {
                if (localActionSpeech == null) throw new InvalidOperationException("Local Actions recognition did not start.");
                raw = await localActionSpeech.FinishAsync(wav[44..], sessionToken);
            }
            else
            {
                chunkSession!.Update(wav[44..]);
                raw = await chunkSession.FinishAsync(wav);
            }
            if (actionsRecording) actionLatency?.TranscriptReady();
            if (actionsRecording && actionPreparation is { IsCompletedSuccessfully: true } prior && freshPreparation is { IsCompletedSuccessfully: true } fresh && prior.Result is { } before && fresh.Result is { } after && ActionPreparation.MateriallyDifferent(before, after))
                garden?.SetActionStatus("The window or desktop changed while listening; checking the current screen.");
            TranscriptPreview.SetPreview(raw);
            transcriptAvailable = !string.IsNullOrWhiteSpace(raw);
            if (transcriptAvailable) SetStatus("Working…", "Showing your transcription", PillState.Working);
            if (chunkSession?.UsedFullRecordingFallback == true) SetStatus("Heard you", "Full recording retry used", PillState.Working);
            transcriptionTimer.Stop();
            TimeSpan? formattingTime = null;
            TimeSpan? firstDeltaTime = null;
            string? polishedText = null;
            if (raw.Length == 0) { SetStatus("Didn't catch that", "Try speaking a little louder", PillState.Problem); return; }
            if (actionsRecording)
            {
                sessionToken.ThrowIfCancellationRequested();
                if (actionVoiceFinish)
                {
                    var request = ActionVoiceControl.RemoveFinish(raw);
                    if (request == null) { garden?.SetActionStatus("Couldn't confirm where the request ended. Nothing was done."); return; }
                    raw = request;
                }
                if (actionsCancelled || !Preferences.Load().IvyActionsEnabled) { garden?.SetActionStatus("Stopped. No action was performed."); return; }
                await RunAiActionAsync(raw, preferences.Microphone, preferences.Language, key, sessionToken);
                return;
            }
            if (commandRecording)
            {
                var command = CommandInstruction.Parse(raw);
                var selection = commandSelection ?? throw new InvalidOperationException("The original selection is unavailable.");
                string output = "";
                if (command.Instruction.Length > 0)
                {
                    SetStatus("Working…", "Running your command", PillState.Working);
                    bool search = CommandInstruction.NeedsWebSearch(command.Instruction, selection.Text.Length > 0);
                    output = await provider.RunCommandAsync(command.Instruction, selection.Text, search, key, sessionToken);
                    recoverableText = output;
                }
                await ShortcutReleaseWait.WaitAsync(() => Native.ShortcutHeld(commandShortcut, null), () => SetStatus("Let go of the keys…", "Waiting to insert", PillState.Working), TimeSpan.FromSeconds(10), sessionToken);
                bool verified = await CorrectionReader.TryAsync(() => CommandSelection.Verify(target, targetProcessId, selection) ? new object() : null).WaitAsync(TimeSpan.FromSeconds(2), sessionToken) != null;
                if (!verified || Native.GetForegroundWindow() != target || Native.FocusedControl(target) != targetControl || Native.AssessTarget(target).risky)
                {
                    if (output.Length > 0) { SaveRecovery(output, "The original target or selection changed. Nothing was inserted; review before copying.", false); recoverableText = null; }
                    else SetStatus("Not sent", "The target or selection changed", PillState.Problem);
                    return;
                }
                if (output.Length > 0) session.Insert(output, target, targetControl, validate: ValidateSettingsTarget);
                if (command.PressEnter)
                {
                    if (Native.GetForegroundWindow() != target || Native.FocusedControl(target) != targetControl || Native.AssessTarget(target).risky)
                        throw new InvalidOperationException("Focus changed before Enter; it was not sent.");
                    ValidateSettingsTarget();
                    Native.SendKey(0x0D);
                }
                if (output.Length > 0) SchedulePostInsertionRest();
                recoverableText = null;
                SetStatus("Done", "Command complete", PillState.Done);
                return;
            }
            // Layer I: explicit spoken formatting controls, only at the start or end.
            // Spoken layout words ("bullet point", "new line") used to be gated on the voice-commands
            // switch that opened YouTube and ran shell commands. That feature is gone; this is not.
            // Detect local inline controls before the legacy edge-command parser can strip them.
            // Snippets take precedence below; they are always inserted exactly as saved.
            var inlineFormatting = SpokenFormatting.Apply(raw);
            var spokenCommand = inlineFormatting.Applied ? null : SpeechCommands.Parse(raw, preferences.Polish);
            string commandSource = spokenCommand?.Remainder ?? raw;
            // A spoken retraction is interpreted here, not left to the model: the revoked text is
            // passed explicitly so the formatter is told what to remove, instead of being asked to
            // work it out from a long transcript. This is the edit it most often gets wrong.
            var retraction = RetractionGuard.Find(commandSource);
            // Layer B: conservative deterministic cleanup. Never rewrites ordinary words.
            var cleaned = SpeechCleanup.Apply(commandSource, preferences.CleanHesitations);
            if (preferences.CleanHesitations && cleaned.RemovedHesitations > 0 && SpeechCleanup.IsEmpty(cleaned.Text))
            {
                SetStatus("Didn't catch that", "Only filler words were captured", PillState.Problem);
                return;
            }
            string cleanedText = cleaned.Text;
            string corrected = preferences.UsePersonalization ? PersonalizationRules.Parse(personal.Corrections).Apply(cleanedText) : cleanedText;
            string? expansion = null;
            var snippetRules = preferences.UseSnippets ? SnippetRules.Parse(personal.Snippets) : null;
            bool isSnippet = snippetRules != null && snippetRules.TryMatch(raw, out expansion);
            var names = snippetRules?.Entries ?? Array.Empty<KeyValuePair<string, string>>();
            bool localFormatting = !isSnippet && inlineFormatting.Applied;
            bool smartEnabled = !localFormatting && !isSnippet && preferences.Polish && preferences.SmartSnippets && names.Count > 0 && string.Join("\n", names.Select(x => x.Key)) == personal.ApprovedSnippetNames;
            SmartSnippets? smartSnippets = smartEnabled ? new SmartSnippets(names) : null;
            bool smartMatched = false;
            recoverableText = isSnippet ? expansion! : corrected;
            if (localFormatting)
            {
                // Apply personal spelling and hesitation cleanup before local controls, so neither
                // cleanup nor a remote model can erase the requested whitespace or punctuation.
                var local = SpokenFormatting.Apply(corrected);
                recoverableText = local.Text;
            }
            bool structured = System.Text.RegularExpressions.Regex.IsMatch(raw, @"^\s*(code|bullet|bullets)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
            if (isSnippet || localFormatting || (preferences.Polish && preferences.FormattingMode == "structured")) structured = true; // Preserve the exact saved expansion.
            string? nearby = preferences.UseNearbyText && verifiedNearby is { IsCompletedSuccessfully: true } && Native.GetForegroundWindow() == target && Native.FocusedControl(target) == targetControl ? verifiedNearby.Result : null;
            string? sharedNearby = NearbyContext.ForSharing(preferences.UseNearbyText, preferences.ShareNearbyText, nearby);
            bool guardedQuestion = DictationGuard.RequiresGuard(corrected);
            bool directComplete = false;
            var formatterChoice = FormatterSelection.Select(raw, preferences.SmartFormatterRouting, preferences.FormatterWordThreshold);
            string formattingModel = formatterChoice.Model;
            bool usedFallback = false;
            FirstWordTimer? firstWordTimer = null;
            string? editSummary = null;
            if (preferences.Polish && preferences.EditBasedFormatting && !isSnippet && !localFormatting && smartSnippets == null)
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
            if (preferences.Polish && !isSnippet && !localFormatting && !preferences.EditBasedFormatting)
            {
                SetStatus("One moment…", "Tidying your words", PillState.Working);
                bool direct = !Native.AssessTarget(target).risky && spokenCommand == null && !smartEnabled && NearbyContext.CanStreamDirect(preferences.StreamDirect, allowUnsafeCopy, guardedQuestion, sharedNearby);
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
                            // If matching is invalid, use the unexpanded transcript rather than
                            // guessing a saved phrase or withholding dictation in ordinary apps.
                            expanded = corrected;
                            smartMatched = false;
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
                    if (!direct && spokenCommand != null && !isSnippet)
                    {
                        polishedText = SpeechCommands.ApplyShape(polishedText, spokenCommand);
                        structured |= spokenCommand.Shape != SpeechCommands.Shape.Plain || spokenCommand.NewLine;
                    }
                    if (!direct && !structured && nearby != null) polishedText = NearbyContext.ApplyCase(polishedText, nearby);
                    recoverableText = polishedText;
                }
                catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { throw; }
                catch (Exception ex)
                {
                    if (directAttempted)
                    {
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
            if (directComplete)
            {
                if (preferences.LearnCorrections || preferences.LearnAppStyles) LearningFeedback.Finish("Direct streaming skips learning; choose Wait until the text is ready to learn from edits.");
                _ = UsageStatistics.Default.RecordAsync(polishedText!, recordingDuration, DateTime.Now);
                SproutHistory.Default.Record(WordCount.Count(polishedText!), DateTime.Now);
                if (preferences.HistoryEnabled && !isSnippet) _ = SaveHistoryAsync(raw, polishedText!, wav, preferences.HistoryAudioEnabled, recordingHistoryTarget, recordingHistoryGeneration, lifetime.Token);
                recoverableText = null;
                ClearReportedProblem();
                SetCompletionStatus(firstWordTimer, formattingModel, usedFallback);
                if (noteInsertTarget != null)
                {
                    // Direct streaming into a note is not offered: a note is a document, and
                    // partial sentences appearing in it are worse than waiting a moment.
                    noteInsertTarget(polishedText!);
                    SchedulePostInsertionRest();
                    noteInsertTarget = null;
                    recoverableText = null;
                    ClearReportedProblem();
                    SetStatus("Note updated", "Saved automatically", PillState.Done);
                    return;
                }
                SchedulePostInsertionRest();
                if (preferences.ShowComparison)
                    new ComparisonWindow(raw, corrected, polishedText, TranscribeLabel() + (chunkSession!.UsedFullRecordingFallback ? " · full WAV retry" : chunkSession.ChunkCount > 0 ? " · chunked" : " · full recording"), transcriptionTimer.Elapsed, formattingTime, firstDeltaTime, formattingError, ModelLabel(formattingModel), usedFallback, preferences.Polish && !isSnippet, preferences.UsePersonalization, wav, preferences.Microphone ?? "Windows default (may change after restart)", formatterChoice.Reason, isSnippet ? expansion : null).Show();
                return;
            }
            // Never review, insert, or record a missing result. This also makes the
            // non-null invariant explicit after the early-return streaming paths.
            if (recoverableText is not string resultText)
            {
                SetStatus("Nothing to type", "There was no finished text", PillState.Problem);
                return;
            }
            // Always look up the target. This used to be skipped for "type automatically", which
            // meant a terminal was never noticed on a default install.
            // The second half of AssessTarget ("could not read the process") is deliberately not
            // used any more: it only fed the old "could not be verified" hold, and an unreadable
            // process name is not a reason to withhold text somebody dictated.
            var (riskyTarget, _) = Native.AssessTarget(target);
            string? reviewReason = InsertionGuard.ReviewReason(resultText, riskyTarget);
            if (reviewReason != null)
            {
                SetStatus("Check before typing", "Nothing typed automatically", PillState.Problem);
                if (preferences.LearnCorrections || preferences.LearnAppStyles) LearningFeedback.Finish("Learning skipped because the text was held for security review.");
                // Console output is shown for manual review/copy only; never offer automatic
                // insertion back into a shell, including for matched snippets.
                string editNote = editSummary != null ? $" Edits applied to your words: {editSummary}." : "";
                new ReviewWindow(resultText, raw, reviewReason + editNote + " Review before copying.", wav, null, preferences.EditBasedFormatting).Show();
                recoverableText = null;
                return;
            }
            // Do not inject while modifiers from the shortcut are still held.
            await WaitForShortcutReleaseAsync(sessionToken);
            // Separate consecutive prose dictations without adding trailing whitespace to code or lists.
            string insertedText = resultText + (structured ? "" : " ");
            CorrectionReader.Snapshot? learningSnapshot = null;
            LearningIssue learningIssue = LearningIssue.None;
            string? learningSkip = null;
            var learningTarget = Native.CaptureForeground();
            string? learningApp = recordingAppName is { IsCompletedSuccessfully: true } ? recordingAppName.Result : null;
            bool learnStyle = preferences.LearnAppStyles && preferences.Polish && learningApp != null && AppStyleProfiles.Eligible(corrected, preferences.FormattingMode);
            if (preferences.LearnCorrections || preferences.LearnAppStyles)
            {
                if (isSnippet) learningSkip = "Learning skipped: saved phrases are not observed.";
                else if (formattingError != null) learningSkip = "Learning skipped: formatting did not complete successfully.";
                else if (noteInsertTarget != null || settingsTargetElement != null || SettingsOpen) learningSkip = "Learning skipped: this in-app field is not observed.";
                else if (learningTarget.Window != target) learningIssue = LearningIssue.FocusChanged;
                else if (insertedText.Length > 160) learningIssue = LearningIssue.TooLong;
                else if (!preferences.LearnCorrections && !learnStyle) learningSkip = "Learning skipped: this dictation is not eligible for style learning.";
                else
                {
                    try
                    {
                        var read = await CorrectionReader.TryLearningAsync(() => CorrectionReader.Before(learningTarget.Window, learningTarget.ProcessId)).WaitAsync(TimeSpan.FromMilliseconds(150), lifetime.Token);
                        learningSnapshot = read.Value; learningIssue = read.Issue;
                    }
                    catch (TimeoutException) { learningIssue = LearningIssue.Timeout; }
                }
            }
            if (noteInsertTarget != null)
            {
                noteInsertTarget(insertedText);
                if (learningSkip != null) LearningFeedback.Finish(learningSkip);
                SchedulePostInsertionRest();
                noteInsertTarget = null;
                SetStatus("Note updated", "Saved automatically", PillState.Done);
                return;
            }
            session.Insert(insertedText, target, targetControl, polishedText != null && firstWordTimer != null ? firstWordTimer.Observe : null, ValidateSettingsTarget);
            SchedulePostInsertionRest();
            // The text is in and the target is unchanged, so this is the one insertion quick undo
            // may take back. Remember the raw words too: undo puts those back verbatim.
            undoBuffer.Remember(target, targetControl, targetProcessId, insertedText, raw);
            if (learningSnapshot != null)
            {
                LearningFeedback.Start();
                _ = ObserveCorrectionAsync(learningTarget, learningSnapshot, insertedText, learningGeneration, preferences.LearnCorrections, learnStyle ? learningApp : null, lifetime.Token);
            }
            else if (preferences.LearnCorrections || preferences.LearnAppStyles)
                LearningFeedback.Finish(learningSkip ?? LearningDiagnostics.Message(learningIssue));
            if (polishedText != null) firstWordTimer?.Complete();
            _ = UsageStatistics.Default.RecordAsync(resultText, recordingDuration, DateTime.Now);
            SproutHistory.Default.Record(WordCount.Count(resultText), DateTime.Now);
            if (preferences.HistoryEnabled && !isSnippet) _ = SaveHistoryAsync(raw, resultText, wav, preferences.HistoryAudioEnabled, recordingHistoryTarget, recordingHistoryGeneration, lifetime.Token);
            recoverableText = null;
            if (formattingError != null) SetStatus("Typed untidied", usedFallback ? $"{formattingError} · cleanup failed" : formattingError, PillState.Done);
            else if (isSnippet) SetStatus("Phrase typed", "AI formatting skipped", PillState.Done);
            else if (polishedText != null) SetCompletionStatus(firstWordTimer, formattingModel, usedFallback);
            else SetStatus("Ready", shortcutLabel, PillState.Idle);
            if (preferences.ShowComparison)
                new ComparisonWindow(raw, corrected, polishedText, TranscribeLabel() + (chunkSession!.UsedFullRecordingFallback ? " · full WAV retry" : chunkSession.ChunkCount > 0 ? " · chunked" : " · full recording"), transcriptionTimer.Elapsed, formattingTime, firstDeltaTime, formattingError, ModelLabel(formattingModel), usedFallback, preferences.Polish && !isSnippet, preferences.UsePersonalization, wav, preferences.Microphone ?? "Windows default (may change after restart)", formatterChoice.Reason, isSnippet ? expansion : null).Show();
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception ex) when (ex is TimeoutException || (ex is OperationCanceledException && sessionToken.IsCancellationRequested))
        {
            if (recoverableText != null) { SaveRecovery(recoverableText, "Processing was cancelled or timed out. Check the target before copying; text may already have been sent.", allowUnsafeCopy); recoverableText = null; }
            else SetStatus("Cancelled", "Stopped", PillState.Idle);
            if (actionsRecording) garden?.SetActionStatus("Stopped. If opening had already started, check the target app.");
        }
        catch (Exception ex)
        {
            if (actionsRecording) garden?.SetActionStatus("Couldn't complete the action. Check whether the target app opened.");
            if (recoverableText != null)
            {
                if (recordingPreferences?.LearnCorrections == true || recordingPreferences?.LearnAppStyles == true) LearningFeedback.Finish("Learning skipped because insertion did not complete.");
                SetStatus("Check this over", "Some text may not have been typed", PillState.Problem);
                SaveRecovery(recoverableText, "Text could not be fully inserted into the original window. Some text may already have been inserted.", allowUnsafeCopy);
            }
            else ShowError(ex, stage);
        }
        finally { actionPreparation = null; if (actionsRecording) actionLatency?.Complete(); actionLatency = null; localActionSpeech?.Dispose(); localActionSpeech = null; actionApprovals.Invalidate(); bool stopDeviceReleased = true; try { await StopProcessingStopAsync().WaitAsync(TimeSpan.FromSeconds(4)); } catch { stopDeviceReleased = false; } actionSessionVersion++; processingStopAvailable = false; if (actionsRecording) garden?.SetActionBusy(false); transcriptAvailable = false; TranscriptPreview.Visibility = Visibility.Collapsed; TranscriptPreview.SetPreview(""); commandRecording = false; actionsRecording = false; actionsCancelled = false; actionVoiceFinish = false; actionWindowTarget = null; commandSelection = null; listeningStartedAt = null; if (stopDeviceReleased) ResumeMicrophoneKeeper(); recordingCancellation?.Cancel(); recordingCancellation?.Dispose(); recordingCancellation = null; chunkSession = null; recordingPreferences = null; recordingPersonal = null; recordingKey = null; recordingAppName = null; recordingNearby = null; recordingHistoryTarget = null; settingsTargetElement = null; if (!currentDisposed) current.Dispose(); session.Complete(); ScheduleIdleHide(); if (stopDeviceReleased) _ = StartWakeAsync(); else SetWakeStatus("Microphone stop is delayed. Restart Ivy to retry wake listening.", false); }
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
        // A short entrance is decorative; menu commands are immediately available.
        Lively.FadeIn(PillMenu, 140);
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

    // Recovering text is the one moment the user has visibly needed a safety net. This used to
    // offer "check each dictation before it types"; safety checks are now always on, so there is
    // no mode left to offer. The recovery text itself is the safety net, and this only records
    // that the moment happened, once, so nothing later offers the same thing twice.
    private void OfferReviewModeOnce()
    {
        try
        {
            var preferences = Preferences.Load();
            if (!ReviewOffer.ShouldOffer(preferences.ReviewOfferSeen, true, pendingRecovery != null)) return;
            preferences.ReviewOfferSeen = true;
            preferences.Save();
        }
        catch { /* Recovery must never break because of bookkeeping. */ }
    }

    private Task WaitForShortcutReleaseAsync(CancellationToken token) => ShortcutReleaseWait.WaitAsync(
        () => Native.ShortcutHeld(currentShortcut, currentShortcut.Hold ? holdShortcut?.TriggerHeld : null),
        () => SetStatus("Let go of the keys…", "Let go of the shortcut, or right-click to cancel", PillState.Listening),
        TimeSpan.FromSeconds(10), token);
    // Quick undo: replace the last thing Ivy Say typed with what was actually said.
    //
    // It edits the target's own text rather than inserting the raw transcript after the tidy one,
    // because "undo" that leaves the wrong sentence in place is not an undo. The caret is assumed
    // to be at the end of the insertion, which is where typing leaves it; the text is removed from
    // the end backwards, one backspace at a time, so no clipboard and no selection is involved and
    // nothing but our own characters is touched.
    private void UndoLastDictation()
    {
        var entry = undoBuffer.Peek;
        if (!UndoBuffer.CanUndo(entry, busy, recorder != null, Native.GetForegroundWindow(), Native.FocusedControl(entry?.Window ?? IntPtr.Zero), DateTimeOffset.UtcNow))
        {
            // Say why in the user's terms. Every branch here means "nothing was removed".
            string reason = entry == null ? "Nothing to undo yet"
                : busy || recorder != null ? "Finish, then undo"
                : DateTimeOffset.UtcNow - entry.InsertedAt > UndoBuffer.Window ? "Too long ago to undo"
                : "Click back where the text went, then undo";
            ShowPill(); SetStatus("Nothing undone", reason, PillState.Problem); ScheduleIdleHide();
            return;
        }
        var undo = entry!;
        try
        {
            ShowPill(); SetStatus("Retracting…", "Removing that last dictation", PillState.Working);
            // The caret is left where typing put it, at the end. Nothing else is sent first: a
            // synthetic click or Escape could act on the other app, and undo must only ever touch
            // the text Ivy Say itself typed. Every keystroke is re-checked against the window and
            // field it is going into, exactly as insertion is.
            void ValidateTarget()
            {
                if (Native.GetForegroundWindow() != undo.Window || (undo.Control != IntPtr.Zero && Native.FocusedControl(undo.Window) != undo.Control))
                    throw new InvalidOperationException("The target or focused control changed.");
            }
            Native.SendBackspace(undo.InsertedLength, ValidateTarget);
            Native.TypeTextBatch(undo.Original, undo.Window, undo.Control);
            undoBuffer.Clear();
            SetStatus("Undone", "Your original words are back", PillState.Done);
        }
        catch (Exception)
        {
            // Partial removal cannot be retried: sending the same backspaces again would eat text
            // that was never ours. Hand the raw words over instead.
            SaveRecovery(undo.Original, "Undo could not finish. Some text may have been removed; your original words are here to copy.", false);
            undoBuffer.Clear();
        }
        ScheduleIdleHide();
    }

    // What the comparison view says it transcribed with. Turbo always, large v3 when turbo is
    // refused, so saying so is accurate for every dictation.
    private static string TranscribeLabel() => GroqClient.DefaultModel + " · falls back to large v3";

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
        // Read once, now: the recording state that holds this task is cleared as soon as the
        // dictation session ends, which can happen while this save is still waiting on disk.
        string? historyApp = recordingAppName is { IsCompletedSuccessfully: true } ? recordingAppName.Result : null;
        try
        {
            if (captured is not { IsCompletedSuccessfully: true } || captured.Result == null) return;
            var target = await HistoryFieldSafety.TryAsync(() => HistoryFieldSafety.Verify(captured.Result)).WaitAsync(TimeSpan.FromSeconds(2), token);
            if (target == null || token.IsCancellationRequested) return;
            if (!await DictationHistory.RecordAsync(raw, result, wav, includeAudio, generation, historyApp) && !token.IsCancellationRequested && recorder == null && !busy)
                SetStatus("Dictation inserted", "Could not save history", PillState.Done);
        }
        catch { if (!token.IsCancellationRequested && recorder == null && !busy) SetStatus("Dictation inserted", "Could not save history", PillState.Done); }
    }

    private void ValidateSettingsTarget()
    {
        if (settingsTargetElement != null)
            SettingsTargetGuard.Validate(settingsTargetElement, Keyboard.FocusedElement, SettingsOpen || garden?.IsPracticeTarget(settingsTargetElement) == true, garden?.IsActive == true);
    }

    private async Task ObserveCorrectionAsync((IntPtr Window, uint ProcessId) captured, CorrectionReader.Snapshot snapshot, string inserted, int generation, bool learnWords, string? app, CancellationToken token)
    {
        try
        {
            // Confirm that the exact inserted text is present before considering any later edit.
            await Task.Delay(TimeSpan.FromSeconds(1), token);
            CorrectionReader.ReadResult<string> first;
            try { first = await CorrectionReader.TryLearningAsync(() => CorrectionReader.After(captured.Window, captured.ProcessId, snapshot)).WaitAsync(TimeSpan.FromSeconds(1), token); }
            catch (TimeoutException) { if (generation == learningGeneration) LearningFeedback.Finish(LearningDiagnostics.Message(LearningIssue.Timeout)); return; }
            if (generation != learningGeneration) return;
            if (first.Value == null) { LearningFeedback.Finish(LearningDiagnostics.Message(first.Issue)); return; }
            if (first.Value != inserted) { LearningFeedback.Finish(LearningDiagnostics.Message(LearningIssue.VerificationFailed)); return; }
            await Task.Delay(TimeSpan.FromSeconds(24), token);
            CorrectionReader.ReadResult<string> last;
            try { last = await CorrectionReader.TryLearningAsync(() => CorrectionReader.After(captured.Window, captured.ProcessId, snapshot)).WaitAsync(TimeSpan.FromSeconds(1), token); }
            catch (TimeoutException) { if (generation == learningGeneration) LearningFeedback.Finish(LearningDiagnostics.Message(LearningIssue.Timeout)); return; }
            if (generation != learningGeneration) return;
            if (SettingsOpen) { LearningFeedback.Finish("Learning skipped: Settings opened during the check."); return; }
            if (last.Value == null) { LearningFeedback.Finish(LearningDiagnostics.Message(last.Issue)); return; }
            string edited = last.Value;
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
            else LearningFeedback.Finish(candidate != null ? "That word is already learned or the learned-word list is full." : LearningDiagnostics.Message(LearningIssue.UnsupportedEdit));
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
    // explicit, and the status text is free to be written for humans. The type itself lives in
    // PillState.cs, because the Garden reads it too.
    private bool transcriptAvailable;
    private void SetStatus(string title, string detail, PillState state)
    {
        if (state != PillState.Working && transcriptAvailable)
        {
            transcriptAvailable = false;
            TranscriptPreview.SetPreview("");
        }
        if (state == PillState.Problem && postInsertionRestPending)
        {
            postInsertionRestPending = false;
            idleHideTimer.Stop();
        }
        StatusTitle.Text = title; StatusTitle.Tag = detail;
        bool listening = state == PillState.Listening;
        bool processing = state == PillState.Working;
        bool problem = state == PillState.Problem;
        bool done = state == PillState.Done;
        // The Garden reads the same state, so the two surfaces cannot disagree about what is
        // happening now. This is the single assignment; nothing derives state from status text.
        CurrentPillState = state;
        lastProblemText = problem ? title + ". " + detail : null;
        string visualState = problem ? "problem" : listening ? "listening" : processing ? "processing" : done ? "done" : "idle";
        bool stateChanged = visualState != pillVisualState;
        if (stateChanged)
        {
            pillVisualState = visualState;
            if (SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast)
            {
                var motion = new DoubleAnimation(0.96, 1, TimeSpan.FromMilliseconds(180)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                PillScale.BeginAnimation(ScaleTransform.ScaleXProperty, motion);
                PillScale.BeginAnimation(ScaleTransform.ScaleYProperty, motion.Clone());
            }
        }
        // The vine grows in, never pops. A seed that becomes a tendril over 240 ms reads as growth;
        // one that swaps over a single frame reads as a different icon. Reduced motion swaps it.
        double targetGrowth = listening || processing || done || problem ? 1 : 0;
        if (SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast && Bud.IsLoaded)
            Bud.BeginAnimation(IvyBudView.GrowthProperty, new DoubleAnimation(targetGrowth, TimeSpan.FromMilliseconds(240)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        else Bud.Growth = targetGrowth;
        // The Bud shows the state as a shape; the word beside it says the same thing in text.
        // Neither is derived from the other, and neither is guessed from the status sentence.
        Bud.State = problem ? IvyBudView.BudState.Knot
            : done ? IvyBudView.BudState.Leaf
            : processing ? IvyBudView.BudState.Stem
            : listening ? IvyBudView.BudState.Grow
            : IvyBudView.BudState.Rest;
        // A state that is worth looking at gets a bigger vine: the shape says how much attention
        // it wants, so a failure is not the same size as a resting seed.
        double budScale = problem || done ? 1.0 : listening ? 0.92 : processing ? 0.7 : 0.55;
        Bud.Width = 22 * budScale; Bud.Height = 22 * budScale;
        StatusTitle.Text = listening ? "Listening" : processing ? "Working" : title;
        StatusTitle.ToolTip = title + " · " + detail;
        // The mock's listening pill is the tone chip, the amber voice wave, the timer and the
        // stop: it does not repeat "Listening" in words, because the moving wave and the stop
        // button already say it. Every other state keeps the Bud and its word, which is what
        // carries working, done and needs-you without any colour at all.
        ProcessingDots.Visibility = Visibility.Collapsed;
        InputMeter.Visibility = listening ? Visibility.Visible : Visibility.Collapsed;
        Bud.Visibility = listening ? Visibility.Collapsed : Visibility.Visible;
        bool showTranscript = processing && transcriptAvailable;
        StatusTitle.Visibility = listening || showTranscript ? Visibility.Collapsed : Visibility.Visible;
        TranscriptPreview.Visibility = showTranscript ? Visibility.Visible : Visibility.Collapsed;
        ModeChip.Visibility = listening || processing || state == PillState.Idle ? Visibility.Visible : Visibility.Collapsed;
        ModeChipText.Text = FormattingModes.Label(Preferences.Load().FormattingMode);
        TimerChip.Visibility = listening || processing ? Visibility.Visible : Visibility.Collapsed;
        StopButton.Visibility = listening && !currentShortcut.Hold ? Visibility.Visible : Visibility.Collapsed;
        RecoveryButton.Visibility = problem && pendingRecovery != null ? Visibility.Visible : Visibility.Collapsed;
        // The Bud's rim carries the state too, but only as a second cue: the shape above already
        // differs, which is what makes this readable without colour.
        UpdatePillRim();
        PillSurface.Background = Palette.Brush(Palette.BudSurface);
        // A finished dictation gets one small breath outward and back. It is the difference between
        // "the text was typed" and "the app noticed and is pleased about it".
        if (done && !problem) Breathe();
        if (listening && SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast) levelTimer.Start(); else { levelTimer.Stop(); InputMeter.Level = 0; Bud.Level = 0; }
        // The elapsed time is read from the recorder's own start, so the chip can never drift
        // from the audio it is describing.
        TimerText.Text = listening ? ElapsedLabel() : processing ? "…" : "";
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
        if (stateChanged) RefreshGardenIfOpen();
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
    // The resting mark is a 34 x 12 capsule. When the pointer comes near it, the full pill opens,
    // so the status, stop button and menu are reachable without landing on a few pixels; when the
    // pointer leaves, it goes back to the bar. Hover can only ever open the pill, never close
    // something the user needs to read, and never runs while the pill is hidden.
    // The Garden shows a live state, so it is refreshed from the same poll that drives the pill
    // rather than from its own timer. A window that still says "listening" a second after the
    // recording stopped is worse than one that says nothing.
    private void RefreshGardenIfOpen()
    {
        if (garden?.IsVisible != true) return;
        garden.CurrentState = CurrentPillState;
        garden.LastProblem = lastProblemText;
        garden.RecoverableText = pendingRecovery?.Text;
        garden.RefreshStatus();
    }

    // A preference written from the Garden applies to the running app straight away: the microphone
    // keeper is restarted with the new device, and the pill is shown again if hiding-when-idle was
    // turned off. The same path a saved Settings page takes, so the two cannot drift.
    private void ApplyLivePreferences()
    {
        var saved = Preferences.Load();
        if (saved.KeepMicrophoneReady) { microphoneKeeper.Stop(); microphoneKeeper.Start(saved.Microphone); }
        else microphoneKeeper.Stop();
        if (!saved.HidePillWhenIdle) { idleHideTimer.Stop(); ShowPill(); }
    }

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
        if (near && HoverFaceMode) HoverFace.LookAt((x - left - barWidth / 2) / Math.Max(1, barWidth / 2), (y - top - barHeight / 2) / Math.Max(1, barHeight / 2));
        if (suppressHoverUntilLeave)
        {
            if (near) return;
            suppressHoverUntilLeave = false;
        }
        if (near == hoverExpanded) return;
        hoverExpanded = near;
        UpdateIslandShape();
        if (near && HoverFaceMode)
        {
            HoverFace.Visibility = Visibility.Visible;
            HoverFace.LookAt((x - left - barWidth / 2) / Math.Max(1, barWidth / 2), (y - top - barHeight / 2) / Math.Max(1, barHeight / 2));
            HoverFace.Surprise();
            IvyVoice.Play(IvyReactions.For(IvyReaction.Approach).Mood, hover: true);
        }
        // Leaving re-arms the normal rest timer, so a hover session ends the same way a
        // dictation does: back to the bar, then hidden if the user asked for that.
        if (!near) ScheduleIdleHide();
    }
    private void PollLife()
    {
        // Read only the OS aggregate idle duration, not what was typed, viewed, or recorded.
        // Hidden, active, or covered by another Ivy window means no visible or audible reaction.
        bool available = IsLoaded && IsVisible && CurrentPillState == PillState.Idle &&
            session.State == SessionCoordinator.Phase.Idle && recorder == null && !hoverExpanded &&
            !AnyOtherIvyWindowOpen() && !MenuOpen();
        int? seconds;
        try { seconds = AutomaticUpdates.IdleSeconds(); } catch { seconds = null; }
        if (idleReactions.Observe(seconds, available) is not { } reaction) return;
        var spec = IvyReactions.For(reaction);
        if (spec.Expression is int expression) IdleEyes.React(expression);
        IvyVoice.Play(spec.Mood, idle: true);
    }
    // Speech and approvals use Groq transcription. Decisions-only prevents generative
    // planning; it does not claim local or Google-only speech transcription.
    private async Task RunAiActionAsync(string raw, string? microphone, string language, string key, CancellationToken token)
    {
        if (garden is not { IsVisible: true } panel) return;
        panel.ShowActionRoadmap(null);
        if (!Preferences.TryLoad(out var permissions) || !permissions.IvyActionsEnabled || !permissions.IvyControlConsent) return;
        bool strictAtStart = permissions.IvyDecisionsOnly;
        bool fallbackAtStart = permissions.IvyGenerativePlanningConsent;
        bool generativePlan = false;
        string request = raw.Trim();
        if (request.Length is < 1 or > 300 || request.Any(c => char.IsControl(c) && c is not ('\r' or '\n' or '\t')))
        { panel.SetActionStatus("The request is too long or invalid. Nothing was done."); return; }
        panel.SetActionStatus(strictAtStart ? "Planning with Decisions only…" : "Planning your request…");
        ActionPlan? plan = null;
        // Only a locally recognized explicit sequence can bypass the single-step router.
        // Each step has its own approval. Never continue after refusal or uncertain typing.
        if (ActionTypeThenEnter.TypingPart(request) is { } typingPart)
        {
            AccessibleControlActions.Candidate? typed = null;
            if (DecisionTypingAllowed() && DecisionKeyboardAllowed())
                await TryDecisionTypingAsync(typingPart, microphone, language, key, token, c => typed = c, focusAfterTyping: true);
            if (typed != null && !actionsCancelled && !wakeLocked && !token.IsCancellationRequested)
            {
                if (!await TryDecisionKeyboardAsync("press enter", microphone, language, key, token, typed))
                    panel.SetActionStatus("Text was entered, but Enter was not sent. Check the field and try again.");
            }
            else panel.SetActionStatus("The sequence stopped. Enter was not sent; check whether the text changed.");
            return;
        }
        // Classification errors may fall back, but execution errors must not trigger a
        // second planner after an input might already have been sent.
        if (request.Length <= 200 && ActionPlanner.SingleStepEligible(request) && DesktopPermissionAvailable() && permissions.IvyDecisionRoutingConsent && GoogleKeyStore.Exists)
        {
            string? routeKind = null;
            try
            {
                using var route = CancellationTokenSource.CreateLinkedTokenSource(token);
                route.CancelAfter(TimeSpan.FromSeconds(8));
                var routeWatch = Stopwatch.StartNew();
                try { routeKind = await GoogleDecisions.ClassifyRequestAsync(request, GoogleKeyStore.Load(), route.Token); }
                finally { actionLatencyMetrics.Add("Google routing call", routeWatch.Elapsed.TotalMilliseconds); }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch { /* No input is sent for a failed or uncertain classification. */ }
            token.ThrowIfCancellationRequested();
            if (DesktopPermissionAvailable() && Preferences.TryLoad(out var routePermissions) && routePermissions.IvyDecisionRoutingConsent && !wakeLocked && !actionsCancelled)
            {
                if (routeKind == "screen_question") plan = new ActionPlan("question", null, null, null, Array.Empty<string>());
                else if (routeKind == "app")
                {
                    if (DecisionTaskbarAllowed() && await TryDecisionTaskbarAsync(request, microphone, language, key, token)) return;
                    if (DecisionWindowAllowed() && await TryInstalledAppAsync(request, request, microphone, language, key, token, decisionMode: true)) return;
                }
                else if (routeKind == "control")
                {
                    if (DecisionControlAllowed() && await TryDecisionControlAsync(request, microphone, language, key, token)) return;
                    if (DecisionKeyboardAllowed() && await TryDecisionVisualClickAsync(request, microphone, language, key, token)) return;
                }
                else if (routeKind == "typing" && DecisionTypingAllowed() && await TryDecisionTypingAsync(request, microphone, language, key, token)) return;
                else if (routeKind == "keyboard" && DecisionKeyboardAllowed() && await TryDecisionKeyboardAsync(request, microphone, language, key, token)) return;
                else if (routeKind == "window" && DecisionWindowAllowed() && await TryDecisionWindowAsync(request, microphone, language, key, token)) return;
            }
        }
        token.ThrowIfCancellationRequested();
        if (actionsCancelled || wakeLocked || !Preferences.TryLoad(out permissions) || !permissions.IvyActionsEnabled || !permissions.IvyControlConsent) return;
        if (plan == null)
        {
            bool readable = Preferences.TryLoad(out var currentPlanning);
            if (!ActionPlanningPolicy.MayUseGenerative(strictAtStart, fallbackAtStart, readable, currentPlanning.IvyActionsEnabled, currentPlanning.IvyControlConsent, currentPlanning.IvyDecisionsOnly, currentPlanning.IvyGenerativePlanningConsent))
            {
                if (strictAtStart || (readable && currentPlanning.IvyDecisionsOnly))
                {
                    const string message = "Decisions-only could not resolve this request. Nothing was done. Check Google permissions and key, or try a supported screen question, window action, named taskbar app, named control, text replacement or spoken key.";
                    panel.SetActionStatus(message);
                    try { await WindowsSpeech.SpeakAsync("I couldn't resolve that with Decisions only. Nothing was done.", token); }
                    catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; } catch { }
                }
                else
                {
                    panel.SetActionStatus("Generative planning is off. Turn Actions off and set it up again to allow it, or try a supported Decisions request.");
                    try { await WindowsSpeech.SpeakAsync("I could not resolve that request. Generative planning is off.", token); }
                    catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; } catch { }
                }
                return;
            }
            if (string.IsNullOrWhiteSpace(key)) { panel.SetActionStatus("Add a Groq key in Settings for generative planning, or enable Decisions routing."); return; }
            try { plan = await ActionPlanner.PlanAsync(request, key, token); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch { panel.SetActionStatus("AI planning is unavailable. Nothing was done."); return; }
            token.ThrowIfCancellationRequested();
            // Mode or fallback consent may become stricter while the provider call is in flight.
            if (!GenerativeActionsAllowed(strictAtStart, fallbackAtStart)) return;
            // A malformed or partial plan cannot become a direct action. For a detected
            // sequence only, offer the consented visual loop the original request instead.
            plan ??= ActionPlanner.SequenceFallback(request);
            generativePlan = true;
        }
        token.ThrowIfCancellationRequested();
        if (actionsCancelled || wakeLocked || !Preferences.TryLoad(out permissions) || !permissions.IvyActionsEnabled || !permissions.IvyControlConsent) return;
        if (generativePlan && !GenerativeActionsAllowed(strictAtStart, fallbackAtStart)) return;
        if (plan == null) { panel.SetActionStatus("I couldn't make a safe plan. Nothing was done."); return; }
        if (plan.Kind == "question")
        {
            if (request.Length > 200) { panel.SetActionStatus("The screen question is too long."); return; }
            await InspectDesktopAsync(request, token); return;
        }
        if (plan.Kind == "launch")
        {
            await RunTaskbarAppAsync(plan.Name!, request, microphone, language, key, token);
            return;
        }
        if (plan.Kind == "window")
        {
            var action = plan.Action switch { "minimize" => IvyActionKind.MinimizeWindow, "maximize" => IvyActionKind.MaximizeWindow, "restore" => IvyActionKind.RestoreWindow, _ => throw new InvalidOperationException("Unsupported window action.") };
            await RunGenerativeWindowAsync(action, request, microphone, language, key, strictAtStart, fallbackAtStart, token);
            return;
        }
        if (plan.Kind == "control")
        {
            var kind = plan.Action switch { "press" => UiActionKind.Press, "select" => UiActionKind.Select, "check" => UiActionKind.Check, "uncheck" => UiActionKind.Uncheck, "type" => UiActionKind.Type, _ => throw new InvalidOperationException("Unsupported control action.") };
            var control = new UiActionRequest(kind, plan.Name!, plan.Text);
            var window = actionWindowTarget;
            bool found = false;
            if (window != null && window.CanInteract())
            {
                try
                {
                    using var observe = CancellationTokenSource.CreateLinkedTokenSource(token);
                    observe.CancelAfter(TimeSpan.FromSeconds(8));
                    await Task.Run(() => AccessibleControlActions.Observe(window, control, observe.Token), observe.Token).WaitAsync(observe.Token);
                    found = true;
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                catch { /* An unavailable direct target can be attempted visually, with consent. */ }
            }
            if (found) { await RunAccessibleControlAsync(control, request, microphone, language, key, token, requiresGenerative: true); return; }
            panel.ShowActionRoadmap(new[] { "Find the requested control on screen", "Review and perform the suggested action" });
            await RunVisualAssistanceAsync(request, microphone, language, key, token); return;
        }
        panel.ShowActionRoadmap(plan.Roadmap);
        string goal = VisualActionPolicy.Goal(request) ?? request;
        await RunVisualAssistanceAsync(goal, microphone, language, key, token);
    }

    private static bool GenerativeActionsAllowed(bool strictAtStart = false, bool fallbackAtStart = true)
    {
        bool readable = Preferences.TryLoad(out var p);
        return ActionPlanningPolicy.MayUseGenerative(strictAtStart, fallbackAtStart, readable, p.IvyActionsEnabled, p.IvyControlConsent, p.IvyDecisionsOnly, p.IvyGenerativePlanningConsent);
    }

    // The generative route uses the same local screenshot and UIA revalidation as
    // Decisions window actions. Planner output alone never authorizes OS input.
    private async Task RunGenerativeWindowAsync(IvyActionKind action, string request, string? microphone, string language, string key, bool strictAtStart, bool fallbackAtStart, CancellationToken token)
    {
        if (garden is not { IsVisible: true } panel) return;
        var window = actionWindowTarget;
        if (window == null || !window.CanInteract() || !window.CanExecute(action))
        { panel.SetActionStatus("Focus an eligible app, then try again."); return; }
        if (!LocalCaptureAllowed())
        { panel.SetActionStatus("Allow desktop capture in Actions setup to preview the window."); return; }
        try
        {
            var desktop = Forms.SystemInformation.VirtualScreen;
            panel.SetActionStatus("Checking the original window…");
            byte[] screenshot = await CaptureForLocalControlAsync(panel, window, token);
            HybridTargetIdentity.Element identity;
            using (var observe = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                observe.CancelAfter(TimeSpan.FromSeconds(6));
                identity = await Task.Run(() => WindowVisualIdentity.Observe(window, observe.Token), observe.Token).WaitAsync(observe.Token);
            }
            var bounds = identity.Rectangle ?? throw new InvalidOperationException("Window bounds unavailable.");
            byte[] marked = await Task.Run(() => ActionScreen.MarkAccessibleControl(screenshot, new System.Windows.Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height), desktop), token);
            panel.ShowVisualPreview(marked);
            var approval = await ConfirmIvyActionAsync(IvyActionPolicy.Label(action) + " in " + window.AppName, request, microphone, language, key, token);
            if (approval == null)
            { panel.SetActionStatus("Not confirmed. Nothing was changed."); return; }
            token.ThrowIfCancellationRequested();
            if (actionsCancelled || wakeLocked || !LocalCaptureAllowed() || !GenerativeActionsAllowed(strictAtStart, fallbackAtStart) || !window.CanInteract()) return;
            panel.ShowVisualPreview(null); panel.Hide();
            bool verified;
            try
            {
                if (!window.ActivateForAction()) throw new InvalidOperationException("The original window changed.");
                await Task.Delay(300, token);
                if (Forms.SystemInformation.VirtualScreen != desktop || Native.GetForegroundWindow() != window.Handle) throw new InvalidOperationException("Window or desktop changed.");
                byte[] current = await Task.Run(ActionScreen.CaptureDesktop, token).WaitAsync(TimeSpan.FromSeconds(5), token);
                using var check = CancellationTokenSource.CreateLinkedTokenSource(token);
                check.CancelAfter(TimeSpan.FromSeconds(6));
                var currentIdentity = await Task.Run(() => WindowVisualIdentity.Observe(window, check.Token), check.Token).WaitAsync(check.Token);
                if (!HybridTargetIdentity.Matches(identity, currentIdentity) || ActionScreen.TargetChanged(screenshot, current, desktop, ActionScreen.Center(bounds))) throw new InvalidOperationException("The window changed after approval.");
                actionLatency?.Dispatch();
                verified = await ActionExecutionGate.Shared.RunApprovedAsync(actionApprovals, approval, async ct => {
                    if (actionsCancelled || wakeLocked || !LocalCaptureAllowed() || !GenerativeActionsAllowed(strictAtStart, fallbackAtStart) || Forms.SystemInformation.VirtualScreen != desktop || Native.GetForegroundWindow() != window.Handle || !window.CanExecute(action)) throw new InvalidOperationException("Permission or window changed.");
                    return await window.ExecuteAsync(action, ct);
                }, token);
            }
            finally { RestoreGardenWithoutActivating(panel); }
            string message = verified ? "Window state verified." : "Windows received the request, but Ivy could not verify the result.";
            panel.SetActionStatus(message);
            SetStatus(verified ? "Done" : "Check the window", message, verified ? PillState.Done : PillState.Problem);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch { panel.SetActionStatus("Couldn't complete the window action. Check the window; a request already sent may have finished."); }
        finally { panel.ShowVisualPreview(null); }
    }

    private static bool DecisionWindowAllowed() => DesktopPermissionAvailable() && GoogleKeyStore.Exists &&
        Preferences.TryLoad(out var p) && p.IvyControlConsent && p.IvyDecisionRoutingConsent;

    private async Task<bool> TryDecisionWindowAsync(string goal, string? microphone, string language, string key, CancellationToken token)
    {
        if (garden is not { IsVisible: true } panel || !DecisionWindowAllowed() || ActionPlanner.HasCompoundRequest(goal) || actionWindowTarget is not { } window || !window.CanInteract()) return false;
        bool selected = false;
        try
        {
            var operations = new[] { (Name: "minimize", Kind: IvyActionKind.MinimizeWindow), (Name: "maximize", Kind: IvyActionKind.MaximizeWindow), (Name: "restore", Kind: IvyActionKind.RestoreWindow) }
                .Where(x => window.CanExecute(x.Kind)).ToArray();
            if (operations.Length == 0) return false;
            var desktop = Forms.SystemInformation.VirtualScreen;
            panel.SetActionStatus("Checking the original window…");
            byte[] screenshot = await CaptureForLocalControlAsync(panel, window, token);
            HybridTargetIdentity.Element identity;
            using (var observe = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                observe.CancelAfter(TimeSpan.FromSeconds(6));
                identity = await Task.Run(() => WindowVisualIdentity.Observe(window, observe.Token), observe.Token).WaitAsync(observe.Token);
            }
            token.ThrowIfCancellationRequested();
            if (!DecisionWindowAllowed() || actionsCancelled || wakeLocked || !window.CanInteract() || Forms.SystemInformation.VirtualScreen != desktop) return false;
            panel.SetActionStatus("Asking Google to select a window action…");
            int? index;
            using (var decide = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                decide.CancelAfter(TimeSpan.FromSeconds(6));
                index = await DecisionWindowSelection.SelectAsync(goal, screenshot, operations.Select(x => x.Name).ToArray(), GoogleKeyStore.Load(), decide.Token);
            }
            token.ThrowIfCancellationRequested();
            if (index is not int choice || !DecisionWindowAllowed() || actionsCancelled || wakeLocked || !window.CanInteract() || Forms.SystemInformation.VirtualScreen != desktop) return false;
            selected = true;
            var bounds = identity.Rectangle ?? throw new InvalidOperationException("Window bounds unavailable.");
            byte[] marked = await Task.Run(() => ActionScreen.MarkAccessibleControl(screenshot, new System.Windows.Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height), desktop), token);
            panel.ShowVisualPreview(marked);
            var action = operations[choice].Kind;
            var approval = await ConfirmIvyActionAsync(IvyActionPolicy.Label(action), goal, microphone, language, key, token);
            if (approval == null)
            { panel.SetActionStatus("Not confirmed. Nothing was changed."); return true; }
            token.ThrowIfCancellationRequested();
            if (!DecisionWindowAllowed() || actionsCancelled || wakeLocked || !window.CanInteract()) return true;
            panel.ShowVisualPreview(null); panel.Hide();
            bool verified;
            try
            {
                if (!window.ActivateForAction()) throw new InvalidOperationException("The original window changed.");
                await Task.Delay(300, token);
                if (!DecisionWindowAllowed() || actionsCancelled || wakeLocked || Forms.SystemInformation.VirtualScreen != desktop || Native.GetForegroundWindow() != window.Handle) throw new InvalidOperationException("Window or permission changed.");
                byte[] current = await Task.Run(ActionScreen.CaptureDesktop, token).WaitAsync(TimeSpan.FromSeconds(5), token);
                using var check = CancellationTokenSource.CreateLinkedTokenSource(token);
                check.CancelAfter(TimeSpan.FromSeconds(6));
                var currentIdentity = await Task.Run(() => WindowVisualIdentity.Observe(window, check.Token), check.Token).WaitAsync(check.Token);
                token.ThrowIfCancellationRequested();
                if (!HybridTargetIdentity.Matches(identity, currentIdentity) || ActionScreen.TargetChanged(screenshot, current, desktop, ActionScreen.Center(bounds))) throw new InvalidOperationException("The window changed after approval.");
                if (!DecisionWindowAllowed() || actionsCancelled || wakeLocked || Forms.SystemInformation.VirtualScreen != desktop || Native.GetForegroundWindow() != window.Handle || !window.CanExecute(action)) throw new InvalidOperationException("Window or permission changed.");
                token.ThrowIfCancellationRequested();
                actionLatency?.Dispatch();
                verified = await ActionExecutionGate.Shared.RunApprovedAsync(actionApprovals, approval, async ct => {
                    if (!DecisionWindowAllowed() || actionsCancelled || wakeLocked || Forms.SystemInformation.VirtualScreen != desktop || Native.GetForegroundWindow() != window.Handle) throw new InvalidOperationException("Window or permission changed.");
                    return await window.ExecuteAsync(action, ct);
                }, token);
            }
            finally { RestoreGardenWithoutActivating(panel); }
            string message = verified ? "Window state verified." : "Windows received the request, but Ivy could not verify the result.";
            panel.SetActionStatus(message);
            SetStatus(verified ? "Done" : "Check the window", message, verified ? PillState.Done : PillState.Problem);
            try { await WindowsSpeech.SpeakAsync(message, token); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; } catch { }
            return true;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch { if (selected) panel.SetActionStatus("Couldn't complete the window action. Check the window; a request already sent may have finished."); return selected; }
        finally { panel.ShowVisualPreview(null); }
    }

    private static bool DecisionKeyboardAllowed() => VisualPermissionAvailable() && GoogleKeyStore.Exists &&
        Preferences.TryLoad(out var p) && p.IvyDecisionRoutingConsent && p.IvyVisualInputConsent;

    private async Task<bool> TryDecisionKeyboardAsync(string goal, string? microphone, string language, string key, CancellationToken token, AccessibleControlActions.Candidate? requiredField = null)
    {
        if (garden is not { IsVisible: true } panel || !DecisionKeyboardAllowed() || !ActionPlanner.SingleStepEligible(goal) || actionWindowTarget is not { } window || !window.CanInteract()) return false;
        var candidates = SpokenKeyboardCandidates.Build(goal);
        if (candidates.Length == 0) return false;
        bool selected = false;
        try
        {
            var desktop = Forms.SystemInformation.VirtualScreen;
            panel.SetActionStatus("Checking the focused app for a key action…");
            byte[] screenshot = await CaptureForVisualAsync(panel, window, token);
            token.ThrowIfCancellationRequested();
            if (!DecisionKeyboardAllowed() || actionsCancelled || wakeLocked || !window.CanInteract() || Forms.SystemInformation.VirtualScreen != desktop) return false;
            panel.SetActionStatus("Asking Google to identify the spoken key…");
            int? index;
            using (var decision = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                decision.CancelAfter(TimeSpan.FromSeconds(6));
                index = await DecisionKeyboardSelection.SelectAsync(goal, screenshot, candidates, GoogleKeyStore.Load(), decision.Token);
            }
            token.ThrowIfCancellationRequested();
            if (index is not int choice || !DecisionKeyboardAllowed() || actionsCancelled || wakeLocked || !window.CanInteract() || Forms.SystemInformation.VirtualScreen != desktop) return false;
            selected = true;
            var candidate = candidates[choice];
            var chord = KeyboardChord.Decode(candidate.Encoded) ?? throw new InvalidOperationException("Invalid shortcut.");
            if (chord.Any(k => k.Vk == 0x0D) && !SpokenKeyboardCandidates.ExplicitEnter(goal)) throw new InvalidOperationException("Enter was not explicitly requested.");
            var action = new VisualClick(0, 0, "", "hotkey", Key: candidate.Encoded, KeyLabel: candidate.Label);
            var evidence = await ObserveVisualTargetAsync(panel, window, action, desktop, screenshot, token);
            IntPtr focus = Native.FocusedControl(window.Handle);
            if (focus == IntPtr.Zero || !DecisionKeyboardAllowed() || actionsCancelled || wakeLocked) throw new InvalidOperationException("Focus or permission changed.");
            var bounds = evidence.Primary.Rectangle ?? throw new InvalidOperationException("Focused control bounds unavailable.");
            byte[] marked = await Task.Run(() => ActionScreen.MarkAccessibleControl(screenshot, new System.Windows.Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height), desktop), token);
            panel.ShowVisualPreview(marked);
            var approval = await ConfirmIvyActionAsync($"press {candidate.Label} in the original app. This may submit or change data", goal, microphone, language, key, token);
            if (approval == null)
            { panel.SetActionStatus("Not confirmed. No key was sent."); return true; }
            token.ThrowIfCancellationRequested();
            if (!DecisionKeyboardAllowed() || actionsCancelled || wakeLocked || !window.CanInteract()) return true;
            panel.ShowVisualPreview(null); panel.Hide();
            try
            {
                if (!window.ActivateForAction()) throw new InvalidOperationException("The original window changed.");
                await Task.Delay(300, token);
                if (!DecisionKeyboardAllowed() || actionsCancelled || wakeLocked || Forms.SystemInformation.VirtualScreen != desktop || Native.GetForegroundWindow() != window.Handle || Native.FocusedControl(window.Handle) != focus) throw new InvalidOperationException("Focus or permission changed.");
                byte[] current = await Task.Run(ActionScreen.CaptureDesktop, token).WaitAsync(TimeSpan.FromSeconds(5), token);
                using var execute = CancellationTokenSource.CreateLinkedTokenSource(token);
                execute.CancelAfter(TimeSpan.FromSeconds(8));
                actionLatency?.Dispatch();
                await ActionExecutionGate.Shared.RunApprovedAsync(actionApprovals, approval, () => {
                    var now = VisualTargetEvidence.Observe(window, action, desktop, execute.Token);
                    if (!HybridTargetIdentity.Matches(evidence, now) || ActionScreen.TargetChanged(screenshot, current, desktop, ActionScreen.TargetPoints(action, desktop, now))) throw new InvalidOperationException("The focused target changed.");
                    if (!DecisionKeyboardAllowed() || actionsCancelled || wakeLocked || Forms.SystemInformation.VirtualScreen != desktop || Native.FocusedControl(window.Handle) != focus || (chord.Any(k => k.Vk == 0x0D) && !SpokenKeyboardCandidates.ExplicitEnter(goal))) throw new InvalidOperationException("Focus or permission changed.");
                    if (requiredField != null && (!DecisionTypingAllowed() || !AccessibleControlActions.IsFocusedField(window, requiredField, execute.Token))) throw new InvalidOperationException("The typed field is no longer focused.");
                    execute.Token.ThrowIfCancellationRequested();
                    VisualClickExecutor.Execute(window, action, desktop, focus, execute.Token);
                }, execute.Token).WaitAsync(execute.Token);
            }
            finally { RestoreGardenWithoutActivating(panel); }
            panel.SetActionStatus("Key input sent. The outcome is not verified.");
            SetStatus("Check the app", "Key input sent; outcome not verified", PillState.Problem);
            try { await WindowsSpeech.SpeakAsync("The key input was sent, but I cannot verify the outcome.", token); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; } catch { }
            return true;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch { if (selected) panel.SetActionStatus("Could not complete the key action. Check the app; input already sent may have finished."); return selected; }
        finally { panel.ShowVisualPreview(null); }
    }

    private static bool DecisionTypingAllowed() => DecisionControlAllowed() && Preferences.TryLoad(out var p) && p.IvyTypingConsent;

    private async Task<bool> TryDecisionTypingAsync(string goal, string? microphone, string language, string key, CancellationToken token, Action<AccessibleControlActions.Candidate>? onVerified = null, bool focusAfterTyping = false)
    {
        if (garden is not { IsVisible: true } panel || !DecisionTypingAllowed() || ActionPlanner.HasCompoundRequest(goal) || actionWindowTarget is not { } window || !window.CanInteract()) return false;
        if (SpokenTextCandidates.Build(goal).Length == 0) return false;
        bool selected = false;
        try
        {
            var desktop = Forms.SystemInformation.VirtualScreen;
            panel.SetActionStatus("Checking writable fields in the original app…");
            byte[] image = await CaptureForLocalControlAsync(panel, window, token);
            using var observe = CancellationTokenSource.CreateLinkedTokenSource(token);
            observe.CancelAfter(TimeSpan.FromSeconds(6));
            var fields = await Task.Run(() => AccessibleControlActions.EnumerateTextFields(window, observe.Token), observe.Token).WaitAsync(observe.Token);
            token.ThrowIfCancellationRequested();
            if (!DecisionTypingAllowed() || actionsCancelled || wakeLocked || !window.CanInteract() || Forms.SystemInformation.VirtualScreen != desktop || fields.Count == 0) return false;
            var options = fields.Select(f => {
                var center = ActionScreen.Center(new HybridTargetIdentity.Bounds(f.Bounds.X, f.Bounds.Y, f.Bounds.Width, f.Bounds.Height));
                return new DecisionTypingSelection.Field(f.Name, center.X, center.Y);
            }).ToArray();
            panel.SetActionStatus("Asking Google to identify the field and spoken text…");
            DecisionTypingSelection.Selection? choice;
            using (var decide = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                decide.CancelAfter(TimeSpan.FromSeconds(6));
                choice = await DecisionTypingSelection.SelectAsync(goal, image, options, GoogleKeyStore.Load(), decide.Token);
            }
            token.ThrowIfCancellationRequested();
            if (choice is not { } picked || !DecisionTypingAllowed() || actionsCancelled || wakeLocked || !window.CanInteract() || Forms.SystemInformation.VirtualScreen != desktop) return false;
            string text = picked.Text;
            var target = fields[picked.FieldIndex] with { Text = text };
            selected = true;
            await RunAccessibleControlAsync(new UiActionRequest(UiActionKind.Type, target.Name, text), goal, microphone, language, key, token, target, image, desktop, onVerified: onVerified, focusAfterTyping: focusAfterTyping);
            return true;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch { if (selected) panel.SetActionStatus("Couldn't verify the selected field. Check whether anything changed."); return selected; }
    }

    private static bool DecisionControlAllowed() => DesktopPermissionAvailable() && GoogleKeyStore.Exists &&
        Preferences.TryLoad(out var p) && p.IvyControlConsent && p.IvyDecisionRoutingConsent && p.IvyControlCandidateConsent;

    // Returns true once the user has been offered the selected action, so refusal can
    // never fall through to a different planner and execute a different action.
    private async Task<bool> TryDecisionControlAsync(string goal, string? microphone, string language, string key, CancellationToken token)
    {
        if (garden is not { IsVisible: true } panel || !DecisionControlAllowed() || ActionPlanner.HasCompoundRequest(goal) || actionWindowTarget is not { } window || !window.CanInteract()) return false;
        bool selected = false;
        try
        {
            var desktop = Forms.SystemInformation.VirtualScreen;
            panel.SetActionStatus("Checking visible app controls…");
            byte[] image = await CaptureForLocalControlAsync(panel, window, token);
            using var observe = CancellationTokenSource.CreateLinkedTokenSource(token);
            observe.CancelAfter(TimeSpan.FromSeconds(6));
            var candidates = await Task.Run(() => AccessibleControlActions.EnumerateCandidates(window, observe.Token), observe.Token).WaitAsync(observe.Token);
            token.ThrowIfCancellationRequested();
            if (!DecisionControlAllowed() || actionsCancelled || wakeLocked || !window.CanInteract() || Forms.SystemInformation.VirtualScreen != desktop || candidates.Count == 0) return false;
            var options = candidates.Select(c => {
                var center = ActionScreen.Center(new HybridTargetIdentity.Bounds(c.Bounds.X, c.Bounds.Y, c.Bounds.Width, c.Bounds.Height));
                return new DecisionControlSelection.Option(c.Name, ControlActionLabels.DecisionAction(c.Kind), center.X, center.Y);
            }).ToArray();
            panel.SetActionStatus("Asking Google to identify the control…");
            int? index;
            using (var decision = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                decision.CancelAfter(TimeSpan.FromSeconds(6));
                index = await DecisionControlSelection.SelectAcrossAsync(goal, image, options, GoogleKeyStore.Load(), decision.Token);
            }
            token.ThrowIfCancellationRequested();
            if (index is not int choice || !DecisionControlAllowed() || actionsCancelled || wakeLocked || !window.CanInteract() || Forms.SystemInformation.VirtualScreen != desktop) return false;
            var target = candidates[choice];
            selected = true;
            await RunAccessibleControlAsync(new UiActionRequest(target.Kind, target.Name), goal, microphone, language, key, token, target, image, desktop);
            return true;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch { if (selected) panel.SetActionStatus("Couldn't verify the selected control. Check whether anything changed."); return selected; }
    }

    // Strictly one visually selected left click. A region is not a target identity;
    // use the existing UIA hit-test, marked preview, approval and final rechecks.
    private async Task<bool> TryDecisionVisualClickAsync(string goal, string? microphone, string language, string key, CancellationToken token)
    {
        if (garden is not { IsVisible: true } panel || goal.Length > 150 || !DecisionKeyboardAllowed() || !ActionPlanner.SingleStepEligible(goal) || actionWindowTarget is not { } window || !window.CanInteract()) return false;
        bool offered = false;
        try
        {
            var desktop = Forms.SystemInformation.VirtualScreen;
            panel.SetActionStatus("Checking the desktop for a visual click…");
            byte[] screenshot = await CaptureForVisualAsync(panel, window, token);
            var region = VisualRegionGrid.Whole;
            using (var search = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                search.CancelAfter(TimeSpan.FromSeconds(20));
                for (int step = 0; step < VisualRegionGrid.Rounds; step++)
                {
                    search.Token.ThrowIfCancellationRequested();
                    if (!DecisionKeyboardAllowed() || actionsCancelled || wakeLocked || !window.CanInteract() || Forms.SystemInformation.VirtualScreen != desktop) return false;
                    panel.SetActionStatus($"Locating the visual target ({step + 1} of {VisualRegionGrid.Rounds})…");
                    byte[] grid = await Task.Run(() => ActionScreen.MakeRegionGrid(screenshot, region), search.Token).WaitAsync(search.Token);
                    int? choice = await DecisionVisualRegion.SelectAsync(goal, screenshot, grid, GoogleKeyStore.Load(), search.Token);
                    search.Token.ThrowIfCancellationRequested();
                    if (choice is not int cell) return false;
                    region = VisualRegionGrid.Cell(region, cell);
                }
            }
            token.ThrowIfCancellationRequested();
            if (!DecisionKeyboardAllowed() || actionsCancelled || wakeLocked || !window.CanInteract() || Forms.SystemInformation.VirtualScreen != desktop) return false;
            var point = VisualRegionGrid.Center(region);
            var action = new VisualClick(point.X, point.Y, "");
            var evidence = await ObserveVisualTargetAsync(panel, window, action, desktop, screenshot, token);
            byte[] marked = await Task.Run(() => ActionScreen.MarkClick(screenshot, action), token);
            panel.SetActionStatus("Checking the marked point with Google…");
            double? suitable = await CheckVisualDecisionAsync(marked, "Is the red cross exactly the requested click: " + goal, token);
            token.ThrowIfCancellationRequested();
            if (suitable is not double probability || probability < .95 || !DecisionKeyboardAllowed() || actionsCancelled || wakeLocked || !window.CanInteract() || Forms.SystemInformation.VirtualScreen != desktop) return false;
            var screenPoint = VisualActionPolicy.Point(action, desktop.Left, desktop.Top, desktop.Width, desktop.Height);
            offered = true;
            panel.ShowVisualPreview(marked);
            string label = $"left click at screen position {screenPoint.X}, {screenPoint.Y} in the original app. The visual target may be wrong and this may submit or change data";
            var approval = await ConfirmIvyActionAsync(label, goal, microphone, language, key, token);
            if (approval == null)
            { panel.SetActionStatus("Not confirmed. Nothing was clicked."); return true; }
            token.ThrowIfCancellationRequested();
            if (!DecisionKeyboardAllowed() || actionsCancelled || wakeLocked || !window.CanInteract() || Forms.SystemInformation.VirtualScreen != desktop) return true;
            panel.ShowVisualPreview(null);
            panel.Hide();
            try
            {
                if (!window.ActivateForAction()) throw new InvalidOperationException("The original window changed.");
                await Task.Delay(300, token);
                if (!DecisionKeyboardAllowed() || actionsCancelled || wakeLocked || Forms.SystemInformation.VirtualScreen != desktop || Native.GetForegroundWindow() != window.Handle) throw new InvalidOperationException("The target or permission changed.");
                byte[] current = await Task.Run(ActionScreen.CaptureDesktop, token).WaitAsync(TimeSpan.FromSeconds(5), token);
                using var execute = CancellationTokenSource.CreateLinkedTokenSource(token);
                execute.CancelAfter(TimeSpan.FromSeconds(8));
                actionLatency?.Dispatch();
                await ActionExecutionGate.Shared.RunApprovedAsync(actionApprovals, approval, () => {
                    var latest = VisualTargetEvidence.Observe(window, action, desktop, execute.Token);
                    if (ActionScreen.TargetChanged(screenshot, current, desktop, ActionScreen.TargetPoints(action, desktop, latest)) || !HybridTargetIdentity.Matches(evidence, latest)) throw new InvalidOperationException("The target changed after approval.");
                    if (!DecisionKeyboardAllowed() || actionsCancelled || wakeLocked || Forms.SystemInformation.VirtualScreen != desktop) throw new InvalidOperationException("Permission or desktop changed.");
                    execute.Token.ThrowIfCancellationRequested();
                    VisualClickExecutor.Execute(window, action, desktop, IntPtr.Zero, execute.Token);
                }, execute.Token).WaitAsync(execute.Token);
            }
            finally { if (panel.IsLoaded) { panel.Show(); panel.Activate(); } }
            const string message = "Click sent. The outcome is not verified.";
            panel.SetActionStatus(message);
            SetStatus("Check the app", message, PillState.Problem);
            try { await WindowsSpeech.SpeakAsync(message, token); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; } catch { }
            return true;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch { if (offered) panel.SetActionStatus("Could not verify the action. Input already sent may still finish."); return offered; }
        finally { panel.ShowVisualPreview(null); }
    }

    private static bool DecisionTaskbarAllowed() => VisualPermissionAvailable() && GoogleKeyStore.Exists &&
        Preferences.TryLoad(out var p) && p.IvyDecisionRoutingConsent && p.IvyTaskbarCandidateConsent;

    // Returns true once a proposed action has been presented; never fall through to a
    // different action after a refusal or an execution attempt.
    private async Task<bool> TryDecisionTaskbarAsync(string request, string? microphone, string language, string key, CancellationToken token)
    {
        if (garden is not { IsVisible: true } panel || !DecisionTaskbarAllowed() || !ActionPlanner.SingleStepEligible(request)) return false;
        bool proposed = false;
        var desktop = Forms.SystemInformation.VirtualScreen;
        try
        {
            panel.SetActionStatus("Checking taskbar candidates…");
            byte[] screenshot; List<TaskbarPinnedActions.Candidate> candidates;
            panel.Hide();
            try
            {
                await Task.Delay(300, token);
                using var observe = CancellationTokenSource.CreateLinkedTokenSource(token);
                observe.CancelAfter(TimeSpan.FromSeconds(6));
                (screenshot, candidates) = await Task.Run(() => {
                    observe.Token.ThrowIfCancellationRequested();
                    if (!DecisionTaskbarAllowed() || actionsCancelled || wakeLocked || Forms.SystemInformation.VirtualScreen != desktop) throw new InvalidOperationException();
                    byte[] image = ActionScreen.CaptureDesktop();
                    var items = TaskbarPinnedActions.Enumerate(observe.Token);
                    return (image, items);
                }, observe.Token).WaitAsync(observe.Token);
            }
            finally { if (panel.IsLoaded) { panel.Show(); panel.Activate(); } }
            token.ThrowIfCancellationRequested();
            if (!DecisionTaskbarAllowed() || actionsCancelled || wakeLocked || Forms.SystemInformation.VirtualScreen != desktop || candidates.Count == 0) return false;
            var options = candidates.Select(c => { var center = ActionScreen.Center(c.Bounds); return new DecisionTaskbarSelection.Option(c.Name, center.X, center.Y); }).ToArray();
            panel.SetActionStatus("Asking Google to identify a taskbar app…");
            int? index;
            using (var decision = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                decision.CancelAfter(TimeSpan.FromSeconds(6));
                index = await DecisionTaskbarSelection.SelectAsync(request, screenshot, options, GoogleKeyStore.Load(), decision.Token);
            }
            token.ThrowIfCancellationRequested();
            if (index is not int selected || !DecisionTaskbarAllowed() || actionsCancelled || wakeLocked || Forms.SystemInformation.VirtualScreen != desktop) return false;
            var candidate = candidates[selected];
            var point = ActionScreen.Center(candidate.Bounds);
            var identity = candidate with { Name = "" };
            var b = candidate.Bounds;
            var preview = await Task.Run(() => ActionScreen.MarkAccessibleControl(screenshot, new System.Windows.Rect(b.X, b.Y, b.Width, b.Height), desktop), token);
            panel.ShowVisualPreview(preview);
            proposed = true;
            var approval = await ConfirmIvyActionAsync($"select {candidate.Name} on the taskbar. This may open, switch to, or minimize the app", request, microphone, language, key, token);
            if (approval == null)
            { panel.SetActionStatus("Not confirmed. The taskbar was not clicked."); return true; }
            token.ThrowIfCancellationRequested();
            if (!DecisionTaskbarAllowed() || actionsCancelled || wakeLocked) return true;
            panel.ShowVisualPreview(null); panel.Hide();
            try
            {
                await Task.Delay(300, token);
                using var execute = CancellationTokenSource.CreateLinkedTokenSource(token);
                execute.CancelAfter(TimeSpan.FromSeconds(8));
                actionLatency?.Dispatch();
                await ActionExecutionGate.Shared.RunApprovedAsync(actionApprovals, approval, () => {
                    execute.Token.ThrowIfCancellationRequested();
                    if (!DecisionTaskbarAllowed() || actionsCancelled || wakeLocked || Forms.SystemInformation.VirtualScreen != desktop) throw new InvalidOperationException();
                    byte[] current = ActionScreen.CaptureDesktop();
                    if (ActionScreen.TargetChanged(screenshot, current, desktop, point)) throw new InvalidOperationException("The taskbar changed.");
                    TaskbarPinnedActions.ExecuteVisual(identity, point.X, point.Y, execute.Token, () => {
                        if (!DecisionTaskbarAllowed() || actionsCancelled || wakeLocked || Forms.SystemInformation.VirtualScreen != desktop) throw new InvalidOperationException();
                    });
                }, execute.Token).WaitAsync(execute.Token);
            }
            finally { RestoreGardenWithoutActivating(panel); }
            await ReportTaskbarResultAsync(panel, candidate.Name, token);
            return true;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch
        {
            if (proposed) panel.SetActionStatus("Could not complete the taskbar action. Check the app; input already sent may have finished.");
            return proposed;
        }
        finally { panel.ShowVisualPreview(null); }
    }

    private static void RestoreGardenWithoutActivating(GardenWindow panel)
    {
        if (!panel.IsLoaded || panel.IsVisible) return;
        bool previous = panel.ShowActivated;
        try { panel.ShowActivated = false; panel.Show(); }
        finally { panel.ShowActivated = previous; }
    }

    // A taskbar button is global: it can be used from the desktop or Garden without treating
    // the taskbar as an arbitrary foreground window. Do not launch model-generated paths.
    private async Task RunTaskbarAppAsync(string app, string heard, string? microphone, string language, string key, CancellationToken token)
    {
        if (garden is not { IsVisible: true } panel) return;
        if (!LocalCaptureAllowed() || !Preferences.TryLoad(out var p) || !p.IvyControlConsent)
        { panel.SetActionStatus("Allow desktop capture and app controls in Actions setup to check the taskbar."); return; }
        var desktop = Forms.SystemInformation.VirtualScreen;
        byte[] screenshot;
        TaskbarPinnedActions.Candidate candidate;
        panel.SetActionStatus("Finding the app on the taskbar…");
        panel.Hide();
        try
        {
            await Task.Delay(300, token);
            using var observe = CancellationTokenSource.CreateLinkedTokenSource(token);
            observe.CancelAfter(TimeSpan.FromSeconds(8));
            (screenshot, candidate) = await Task.Run(() => {
                if (!LocalCaptureAllowed() || wakeLocked || actionsCancelled || Forms.SystemInformation.VirtualScreen != desktop) throw new InvalidOperationException("Permission or desktop changed.");
                var picture = ActionScreen.CaptureDesktop();
                var item = TaskbarPinnedActions.Observe(app, observe.Token);
                return (picture, item);
            }, observe.Token).WaitAsync(observe.Token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch
        {
            if (panel.IsLoaded) { panel.Show(); panel.Activate(); }
            if (await TryInstalledAppAsync(app, heard, microphone, language, key, token)) return;
            if (VisualPermissionAvailable() && GoogleKeyStore.Exists && !actionsCancelled && !wakeLocked)
                await RunVisualTaskbarAppAsync(app, heard, microphone, language, key, token);
            else panel.SetActionStatus("Couldn't find one named taskbar app. Allow visual assistance to try an unlabeled icon.");
            return;
        }
        finally { if (panel.IsLoaded && !panel.IsVisible) { panel.Show(); panel.Activate(); } }
        try
        {
            var b = candidate.Bounds;
            var marked = await Task.Run(() => ActionScreen.MarkAccessibleControl(screenshot, new System.Windows.Rect(b.X, b.Y, b.Width, b.Height), desktop), token);
            panel.ShowVisualPreview(marked);
            string label = $"select {candidate.Name} on the taskbar. This may open, switch to, or minimize the app";
            var approval = await ConfirmIvyActionAsync(label, heard, microphone, language, key, token);
            if (approval == null)
            { panel.SetActionStatus("Not confirmed. The taskbar was not clicked."); return; }
            token.ThrowIfCancellationRequested();
            if (actionsCancelled || wakeLocked || !LocalCaptureAllowed() || !Preferences.TryLoad(out p) || !p.IvyControlConsent) return;
            panel.ShowVisualPreview(null); panel.Hide();
            try
            {
                await Task.Delay(300, token);
                if (Forms.SystemInformation.VirtualScreen != desktop) throw new InvalidOperationException("Desktop changed.");
                using var execute = CancellationTokenSource.CreateLinkedTokenSource(token);
                execute.CancelAfter(TimeSpan.FromSeconds(8));
                actionLatency?.Dispatch();
                await ActionExecutionGate.Shared.RunApprovedAsync(actionApprovals, approval, () => {
                    execute.Token.ThrowIfCancellationRequested();
                    byte[] now = ActionScreen.CaptureDesktop();
                    if (ActionScreen.TargetChanged(screenshot, now, desktop, ActionScreen.Center(candidate.Bounds))) throw new InvalidOperationException("The taskbar item changed visually.");
                    TaskbarPinnedActions.Execute(app, candidate, execute.Token, () => {
                        if (actionsCancelled || wakeLocked || !GenerativeActionsAllowed() || !LocalCaptureAllowed() || !Preferences.TryLoad(out var latest) || !latest.IvyControlConsent || Forms.SystemInformation.VirtualScreen != desktop) throw new InvalidOperationException("Permission or desktop changed.");
                    });
                }, execute.Token).WaitAsync(execute.Token);
            }
            finally { RestoreGardenWithoutActivating(panel); }
            await ReportTaskbarResultAsync(panel, app, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch { panel.SetActionStatus("Could not complete the taskbar action. Check the app; a click already sent may have finished."); }
        finally { panel.ShowVisualPreview(null); }
    }

    // Use Windows' locally enumerated AppsFolder items when no taskbar item matches.
    // No executable path or shell command from the model is executed.
    private async Task<bool> TryInstalledAppAsync(string app, string heard, string? microphone, string language, string key, CancellationToken token, bool decisionMode = false)
    {
        bool Allowed() => LocalCaptureAllowed() && (decisionMode ? DecisionWindowAllowed() : GenerativeActionsAllowed());
        if (garden is not { IsVisible: true } panel || !Allowed()) return false;
        bool offered = false;
        try
        {
            panel.SetActionStatus("Looking for an installed Windows app…");
            using var discovery = CancellationTokenSource.CreateLinkedTokenSource(token);
            discovery.CancelAfter(TimeSpan.FromSeconds(12));
            var candidate = await Task.Run(() => InstalledApps.Find(app, decisionMode, discovery.Token), discovery.Token).WaitAsync(discovery.Token);
            token.ThrowIfCancellationRequested();
            if (candidate == null || !Allowed() || actionsCancelled || wakeLocked) return false;
            var desktop = Forms.SystemInformation.VirtualScreen;
            panel.Hide();
            byte[] image;
            try
            {
                await Task.Delay(300, token);
                image = await Task.Run(ActionScreen.CaptureDesktop, token).WaitAsync(TimeSpan.FromSeconds(5), token);
            }
            finally { if (panel.IsLoaded) { panel.Show(); panel.Activate(); } }
            panel.ShowVisualPreview(image);
            offered = true;
            var approval = await ConfirmIvyActionAsync($"open installed app {candidate.Name} using Windows. The app may change data", heard, microphone, language, key, token);
            if (approval == null) { panel.SetActionStatus("Not confirmed. The app was not opened."); return true; }
            token.ThrowIfCancellationRequested();
            if (!Allowed() || actionsCancelled || wakeLocked || Forms.SystemInformation.VirtualScreen != desktop) return true;
            panel.ShowVisualPreview(null);
            using var execute = CancellationTokenSource.CreateLinkedTokenSource(token);
            execute.CancelAfter(TimeSpan.FromSeconds(15));
            actionLatency?.Dispatch();
            await ActionExecutionGate.Shared.RunApprovedAsync(actionApprovals, approval, () => {
                InstalledApps.Open(app, decisionMode, candidate, execute.Token, () => {
                    if (!Allowed() || actionsCancelled || wakeLocked || Forms.SystemInformation.VirtualScreen != desktop) throw new InvalidOperationException("Permission or desktop changed.");
                });
            }, execute.Token).WaitAsync(execute.Token);
            panel.SetActionStatus("Windows received the app-open request. Check whether the app opened.");
            SetStatus("Check the app", "App-open request sent; outcome not verified", PillState.Problem);
            return true;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch { if (offered) panel.SetActionStatus("Could not complete the app-open request. Check whether the app opened; a request already sent may have finished."); return offered; }
        finally { panel.ShowVisualPreview(null); }
    }

    private async Task RunVisualTaskbarAppAsync(string app, string heard, string? microphone, string language, string key, CancellationToken token)
    {
        if (garden is not { IsVisible: true } panel || !VisualPermissionAvailable() || !GoogleKeyStore.Exists || !GenerativeActionsAllowed()) return;
        var desktop = Forms.SystemInformation.VirtualScreen;
        try
        {
            panel.SetActionStatus("Looking for the taskbar icon with Google…");
            byte[] screenshot;
            panel.Hide();
            try
            {
                await Task.Delay(300, token);
                if (!GenerativeActionsAllowed() || !VisualPermissionAvailable() || wakeLocked || actionsCancelled || Forms.SystemInformation.VirtualScreen != desktop) return;
                screenshot = await Task.Run(ActionScreen.CaptureDesktop, token).WaitAsync(TimeSpan.FromSeconds(5), token);
            }
            finally { if (panel.IsLoaded) { panel.Show(); panel.Activate(); } }
            token.ThrowIfCancellationRequested();
            if (!VisualPermissionAvailable() || !GoogleKeyStore.Exists || actionsCancelled || wakeLocked) return;
            if (!GenerativeActionsAllowed()) return;
            var proposed = await GoogleVisualPlanner.ProposeAsync("Click the taskbar icon for " + app, screenshot, GoogleKeyStore.Load(), token);
            if (!GenerativeActionsAllowed()) return;
            if (proposed == null || proposed.Kind != "click") { panel.SetActionStatus("Couldn't identify a taskbar icon. Nothing was clicked."); return; }
            var point = VisualActionPolicy.Point(proposed, desktop.Left, desktop.Top, desktop.Width, desktop.Height);
            TaskbarPinnedActions.Candidate target;
            panel.Hide();
            try
            {
                await Task.Delay(300, token);
                using var check = CancellationTokenSource.CreateLinkedTokenSource(token);
                check.CancelAfter(TimeSpan.FromSeconds(8));
                target = await Task.Run(() => {
                    if (!GenerativeActionsAllowed() || !VisualPermissionAvailable() || wakeLocked || actionsCancelled || Forms.SystemInformation.VirtualScreen != desktop) throw new InvalidOperationException("Permission or desktop changed.");
                    var now = ActionScreen.CaptureDesktop();
                    if (ActionScreen.TargetChanged(screenshot, now, desktop, point)) throw new InvalidOperationException("The taskbar changed.");
                    return TaskbarPinnedActions.ObserveAt(point.X, point.Y, check.Token);
                }, check.Token).WaitAsync(check.Token);
            }
            finally { if (panel.IsLoaded) { panel.Show(); panel.Activate(); } }
            var preview = await Task.Run(() => ActionScreen.MarkClick(screenshot, proposed), token);
            panel.ShowVisualPreview(preview);
            panel.SetActionStatus("Checking the proposed icon with Google Decisions…");
            double? iconCheck = await CheckVisualDecisionAsync(preview, $"Does the marked taskbar icon look like the icon for {app}?", token);
            if (!VisualPermissionAvailable() || actionsCancelled || wakeLocked) return;
            if (iconCheck <= .15) { panel.SetActionStatus("Google estimates the marked icon does not match. Nothing was clicked."); return; }
            string label = $"click the proposed taskbar icon for {app} at {point.X}, {point.Y}. This may open, switch to, or minimize an app";
            if (iconCheck is null || iconCheck < .85) label += ". Google could not confidently check the icon";
            var approval = await ConfirmIvyActionAsync(label, heard, microphone, language, key, token);
            if (approval == null) { panel.SetActionStatus("Not confirmed. The taskbar was not clicked."); return; }
            token.ThrowIfCancellationRequested();
            if (actionsCancelled || wakeLocked || !VisualPermissionAvailable()) return;
            panel.ShowVisualPreview(null); panel.Hide();
            try
            {
                await Task.Delay(300, token);
                using var execute = CancellationTokenSource.CreateLinkedTokenSource(token);
                execute.CancelAfter(TimeSpan.FromSeconds(8));
                actionLatency?.Dispatch();
                await ActionExecutionGate.Shared.RunApprovedAsync(actionApprovals, approval, () => {
                    if (!GenerativeActionsAllowed() || !VisualPermissionAvailable() || wakeLocked || actionsCancelled || Forms.SystemInformation.VirtualScreen != desktop) throw new InvalidOperationException("Permission or desktop changed.");
                    var now = ActionScreen.CaptureDesktop();
                    if (ActionScreen.TargetChanged(screenshot, now, desktop, point)) throw new InvalidOperationException("The taskbar changed.");
                    TaskbarPinnedActions.ExecuteVisual(target, point.X, point.Y, execute.Token, () => {
                        if (!GenerativeActionsAllowed() || !VisualPermissionAvailable() || wakeLocked || actionsCancelled || Forms.SystemInformation.VirtualScreen != desktop) throw new InvalidOperationException("Permission or desktop changed.");
                    });
                }, execute.Token).WaitAsync(execute.Token);
            }
            finally { RestoreGardenWithoutActivating(panel); }
            await ReportTaskbarResultAsync(panel, app, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch { panel.SetActionStatus("Couldn't verify the taskbar icon. Check the app; a click already sent may have finished."); }
        finally { panel.ShowVisualPreview(null); }
    }

    // A visual model is advisory, never authorization and never proof of identity or completion.
    private async Task<double?> CheckVisualDecisionAsync(byte[] picture, string question, CancellationToken token)
    {
        if (!VisualPermissionAvailable() || !GoogleKeyStore.Exists || actionsCancelled || wakeLocked) return null;
        try
        {
            using var check = CancellationTokenSource.CreateLinkedTokenSource(token);
            check.CancelAfter(TimeSpan.FromSeconds(4));
            double? result = await GoogleDecisions.AskAsync(picture, question, GoogleKeyStore.Load(), check.Token);
            token.ThrowIfCancellationRequested();
            return VisualPermissionAvailable() && !actionsCancelled && !wakeLocked ? result : null;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch { return null; }
    }

    private async Task ReportTaskbarResultAsync(GardenWindow panel, string app, CancellationToken token)
    {
        const string unverified = "Taskbar click sent. Check whether the app opened or switched; the outcome is not verified.";
        panel.SetActionStatus(unverified);
        SetStatus("Check the app", unverified, PillState.Problem);
        if (!VisualPermissionAvailable() || !GoogleKeyStore.Exists || actionsCancelled || wakeLocked) return;
        try
        {
            panel.Hide();
            byte[] picture;
            try
            {
                await Task.Delay(800, token);
                if (!VisualPermissionAvailable() || actionsCancelled || wakeLocked) return;
                picture = await Task.Run(ActionScreen.CaptureDesktop, token).WaitAsync(TimeSpan.FromSeconds(5), token);
            }
            finally { RestoreGardenWithoutActivating(panel); }
            double? result = await CheckVisualDecisionAsync(picture, $"Is an application window for {app} visibly open on the desktop?", token);
            if (result is double p && VisualPermissionAvailable() && !actionsCancelled && !wakeLocked)
                panel.SetActionStatus(p >= .85 ? "Google estimates the app is visible. This is not verified." : p <= .15 ? "Google estimates the app is not visible. This is not verified." : unverified);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch { /* Input may already have been sent; retain the unverified status. */ }
    }

    private static bool VisualPermissionAvailable() => Preferences.TryLoad(out var p) && p.IvyActionsEnabled && p.IvyControlConsent && p.IvyDesktopCaptureConsent && p.IvyDesktopGoogleConsent && p.IvyVisualControlConsent;

    // Hide Ivy before capture so the proposal and recheck see the same desktop. Never activate
    // an app after a different external app has taken foreground.
    private async Task<byte[]> CaptureForVisualAsync(GardenWindow panel, WindowActionTarget window, CancellationToken token)
    {
        if (!VisualPermissionAvailable() || wakeLocked || !window.CanInteract()) throw new InvalidOperationException("The visual permission or original window changed.");
        panel.Hide();
        try
        {
            if (!window.ActivateForAction()) throw new InvalidOperationException("The original window could not be brought forward.");
            await Task.Delay(300, token);
            token.ThrowIfCancellationRequested();
            if (!VisualPermissionAvailable() || wakeLocked || Native.GetForegroundWindow() != window.Handle) throw new InvalidOperationException("The original window changed.");
            return await Task.Run(ActionScreen.CaptureDesktop, token).WaitAsync(TimeSpan.FromSeconds(5), token);
        }
        finally { if (panel.IsLoaded) { panel.Show(); panel.Activate(); } }
    }
    // Capture permission is separate from Google sharing. The local preview is not sent;
    // the separate Decisions control route may share an earlier image with explicit consent.
    private static bool LocalCaptureAllowed() => Preferences.TryLoad(out var p) && p.IvyActionsEnabled && p.IvyDesktopCaptureConsent;
    private async Task<byte[]> CaptureForLocalControlAsync(GardenWindow panel, WindowActionTarget window, CancellationToken token)
    {
        if (!LocalCaptureAllowed() || wakeLocked || !window.CanInteract()) throw new InvalidOperationException("Desktop capture permission or target changed.");
        panel.Hide();
        try
        {
            if (!window.ActivateForAction()) throw new InvalidOperationException("The original window changed.");
            await Task.Delay(300, token);
            if (!LocalCaptureAllowed() || wakeLocked || Native.GetForegroundWindow() != window.Handle) throw new InvalidOperationException("The original window changed.");
            return await Task.Run(ActionScreen.CaptureDesktop, token).WaitAsync(TimeSpan.FromSeconds(5), token);
        }
        finally { if (panel.IsLoaded) { panel.Show(); panel.Activate(); } }
    }
    private async Task<HybridTargetIdentity.Snapshot> ObserveVisualTargetAsync(GardenWindow panel, WindowActionTarget window, VisualClick action, System.Drawing.Rectangle bounds, byte[] screenshot, CancellationToken token)
    {
        panel.Hide();
        try
        {
            if (!VisualPermissionAvailable() || wakeLocked || !window.ActivateForAction()) throw new InvalidOperationException("The original window changed.");
            await Task.Delay(300, token);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            return await Task.Run(() => {
                timeout.Token.ThrowIfCancellationRequested();
                if (!VisualPermissionAvailable() || Forms.SystemInformation.VirtualScreen != bounds) throw new InvalidOperationException("Permission or desktop changed.");
                byte[] now = ActionScreen.CaptureDesktop();
                var evidence = VisualTargetEvidence.Observe(window, action, bounds, timeout.Token);
                if (ActionScreen.TargetChanged(screenshot, now, bounds, ActionScreen.TargetPoints(action, bounds, evidence))) throw new InvalidOperationException("The target appearance changed before checking it.");
                return evidence;
            }, timeout.Token).WaitAsync(timeout.Token);
        }
        finally { if (panel.IsLoaded) { panel.Show(); panel.Activate(); } }
    }
    // Observe an eligible foreground window only after an input was sent and before
    // Ivy brings its own panel forward. This is evidence, not proof of causation.
    private async Task<WindowActionTarget?> ObserveNextVisualWindowAsync(WindowActionTarget previous, bool allowedAtStart, CancellationToken token)
    {
        var tracker = foregroundActions;
        long version = tracker?.Version ?? 0;
        var started = Stopwatch.StartNew();
        WindowActionTarget? last = null;
        while (started.Elapsed < TimeSpan.FromSeconds(5))
        {
            token.ThrowIfCancellationRequested();
            bool readable = Preferences.TryLoad(out var p);
            if (actionsCancelled || wakeLocked || !GenerativeActionsAllowed() || !VisualPermissionAvailable() ||
                !VisualContinuationPolicy.CrossAppAllowed(allowedAtStart, readable, p.IvyVisualCrossAppConsent, p.IvyVisualSequenceConsent)) return null;
            last = await Task.Run(WindowActionTarget.CaptureForeground, token).WaitAsync(TimeSpan.FromSeconds(3), token);
            token.ThrowIfCancellationRequested();
            if (last != null && (last.Handle != previous.Handle || last.ProcessId != previous.ProcessId || last.ProcessStart != previous.ProcessStart)) return last;
            TimeSpan budget = (last == null ? TimeSpan.FromSeconds(5) : TimeSpan.FromMilliseconds(720)) - started.Elapsed;
            if (budget <= TimeSpan.Zero) return last;
            if (tracker == null) { await Task.Delay(budget, token); continue; }
            try { version = await tracker.WaitForChangeAsync(version, token).WaitAsync(budget, token); }
            catch (TimeoutException) { return last; }
        }
        return last;
    }

    private async Task RunVisualAssistanceAsync(string goal, string? microphone, string language, string key, CancellationToken token)
    {
        if (garden is not { IsVisible: true } panel) return;
        if (!GenerativeActionsAllowed()) { panel.SetActionStatus("Generative visual planning is off in Decisions-only mode. Nothing was done."); return; }
        if (!VisualPermissionAvailable() || !GoogleKeyStore.Exists)
        { panel.SetActionStatus("Turn Actions off and on to allow visual assistance, desktop capture and Google sharing. Add a Google key in Settings."); return; }
        var window = actionWindowTarget;
        if (window == null || !window.CanInteract())
        { panel.SetActionStatus("Focus the app, then invoke Hey Ivy or the Actions shortcut."); return; }
        try
        {
            if (!Preferences.TryLoad(out var initialVisualPreferences)) return;
            int maxSteps = VisualActionPolicy.StepLimit(initialVisualPreferences.IvyVisualSequenceConsent);
            bool crossAppAtStart = initialVisualPreferences.IvyVisualCrossAppConsent;
            var history = new List<string>();
            var bounds = Forms.SystemInformation.VirtualScreen;
            for (int step = 0; step < maxSteps; step++)
            {
                token.ThrowIfCancellationRequested();
                if (actionsCancelled || !VisualPermissionAvailable() || !GoogleKeyStore.Exists || Forms.SystemInformation.VirtualScreen != bounds || !window.CanInteract())
                { panel.SetActionStatus("The foreground app, permissions or desktop changed. No new input was sent."); return; }
                if (step > 0)
                {
                    bool readable = Preferences.TryLoad(out var currentVisualPreferences);
                    if (!readable || !currentVisualPreferences.IvyVisualSequenceConsent ||
                        (crossAppAtStart && !VisualContinuationPolicy.CrossAppAllowed(crossAppAtStart, readable, currentVisualPreferences.IvyVisualCrossAppConsent, currentVisualPreferences.IvyVisualSequenceConsent))) return;
                }
                panel.SetActionStatus($"Capturing the desktop for suggestion {step + 1}…");
                byte[] screenshot = await CaptureForVisualAsync(panel, window, token);
                token.ThrowIfCancellationRequested();
                if (!VisualPermissionAvailable() || !GoogleKeyStore.Exists || Forms.SystemInformation.VirtualScreen != bounds) return;
                panel.SetActionStatus($"Asking Google for suggestion {step + 1}…");
                if (!Preferences.TryLoad(out var visualInputPreferences)) return;
                bool allowExtended = visualInputPreferences.IvyVisualInputConsent;
                IntPtr originalFocus = Native.FocusedControl(window.Handle);
                if (!GenerativeActionsAllowed()) return;
                var click = await GoogleVisualPlanner.ProposeAsync(goal, screenshot, GoogleKeyStore.Load(), token, extended: allowExtended, history: history);
                token.ThrowIfCancellationRequested();
                if (!GenerativeActionsAllowed()) return;
                if (click == null) { panel.SetActionStatus("No further supported suggestion. Task completion is not verified."); return; }
                panel.SetActionStatus("Checking the proposed target with Windows accessibility…");
                var targetEvidence = await ObserveVisualTargetAsync(panel, window, click, bounds, screenshot, token);
                byte[] preview = await Task.Run(() => ActionScreen.MarkClick(screenshot, click), token);
                panel.ShowVisualPreview(preview);
                panel.SetActionStatus("Checking the suggestion with Google Decisions…");
                double? applicable = await CheckVisualDecisionAsync(preview, $"Is the proposed {click.Kind} action on the marked screen appropriate for the goal: " + (goal.Length > 100 ? goal[..100] : goal), token);
                if (!VisualPermissionAvailable() || actionsCancelled || wakeLocked) return;
                if (applicable <= .15) { panel.SetActionStatus("Google estimates the suggestion is not applicable. No new input was sent; earlier steps may have completed."); return; }
                var point = click.HasPoint ? VisualActionPolicy.Point(click, bounds.Left, bounds.Top, bounds.Width, bounds.Height) : default;
                var destination = click.Kind == "drag_and_drop" ? VisualActionPolicy.Point(click with { X = click.EndX, Y = click.EndY }, bounds.Left, bounds.Top, bounds.Width, bounds.Height) : default;
                string label = click.Kind switch {
                    "click" => $"click at screen position {point.X}, {point.Y}",
                    "double_click" => $"double click at screen position {point.X}, {point.Y}",
                    "triple_click" => $"triple click at screen position {point.X}, {point.Y}",
                    "move" => $"move the pointer to screen position {point.X}, {point.Y}",
                    "right_click" => $"right click at screen position {point.X}, {point.Y}",
                    "middle_click" => $"middle click at screen position {point.X}, {point.Y}",
                    "drag_and_drop" => $"drag from screen position {point.X}, {point.Y} to {destination.X}, {destination.Y}",
                    "scroll" => $"scroll {click.Direction} at screen position {point.X}, {point.Y}",
                    "type" => $"type {click.Text} into the focused field",
                    "press_key" => $"press the {click.KeyLabel} key",
                    "hotkey" => $"press {click.KeyLabel}",
                    _ => throw new InvalidOperationException("Unsupported visual action.")
                };
                bool shellPoint = targetEvidence.Primary.ControlType == "NativeShellHit" || targetEvidence.Destination?.ControlType == "NativeShellHit";
                label += shellPoint ? ". This includes the Windows desktop or taskbar and may change data" : $" in {window.AppName}. This may submit or change data";
                if (targetEvidence.Primary.ControlType is "NativeWindowHit" or "NativeShellHit" || targetEvidence.Destination?.ControlType is "NativeWindowHit" or "NativeShellHit") label += ". Windows could not identify the individual control";
                if (applicable is null || applicable < .85) label += ". Google could not confidently check this suggestion";
                string description = string.IsNullOrWhiteSpace(click.Intent) ? goal : goal + " — Google's suggestion: " + click.Intent;
                var approval = await ConfirmIvyActionAsync(label, description, microphone, language, key, token);
                if (approval == null)
                { panel.SetActionStatus("Not confirmed. This input was not sent; earlier steps may have completed."); return; }
                token.ThrowIfCancellationRequested();
                if (actionsCancelled || !VisualPermissionAvailable() || wakeLocked || !window.CanInteract() || (click.Kind != "click" && (!Preferences.TryLoad(out var inputPermissions) || !inputPermissions.IvyVisualInputConsent))) return;
                panel.ShowVisualPreview(null);
                panel.Hide();
                WindowActionTarget? nextWindow = null;
                try
                {
                    if (!window.ActivateForAction()) throw new InvalidOperationException("The original window changed.");
                    await Task.Delay(300, token);
                    if (!VisualPermissionAvailable() || wakeLocked || Native.GetForegroundWindow() != window.Handle) return;
                    byte[] current = await Task.Run(ActionScreen.CaptureDesktop, token).WaitAsync(TimeSpan.FromSeconds(5), token);
                    token.ThrowIfCancellationRequested();
                    if (actionsCancelled || !VisualPermissionAvailable() || wakeLocked || (click.Kind != "click" && (!Preferences.TryLoad(out var latestInputPermissions) || !latestInputPermissions.IvyVisualInputConsent))) return;
                    using var inputTimeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                    inputTimeout.CancelAfter(TimeSpan.FromSeconds(8));
                    actionLatency?.Dispatch();
                    await ActionExecutionGate.Shared.RunApprovedAsync(actionApprovals, approval, () => {
                        var latestEvidence = VisualTargetEvidence.Observe(window, click, bounds, inputTimeout.Token);
                        if (ActionScreen.TargetChanged(screenshot, current, bounds, ActionScreen.TargetPoints(click, bounds, latestEvidence))) throw new InvalidOperationException("The target appearance changed after approval.");
                        if (!GenerativeActionsAllowed() || !VisualPermissionAvailable() || wakeLocked || actionsCancelled || (click.Kind != "click" && (!Preferences.TryLoad(out var currentInput) || !currentInput.IvyVisualInputConsent))) throw new InvalidOperationException("Permission changed.");
                        if (!HybridTargetIdentity.Matches(targetEvidence, latestEvidence)) throw new InvalidOperationException("The accessible target changed after approval.");
                        VisualClickExecutor.Execute(window, click, bounds, originalFocus, inputTimeout.Token);
                    }, inputTimeout.Token).WaitAsync(inputTimeout.Token);
                    if (crossAppAtStart && step + 1 < maxSteps)
                        nextWindow = await ObserveNextVisualWindowAsync(window, crossAppAtStart, token);
                }
                finally { RestoreGardenWithoutActivating(panel); }
                history.Add(click.Kind);
                if (crossAppAtStart && step + 1 < maxSteps)
                {
                    if (nextWindow == null)
                    { panel.SetActionStatus("Input was sent, but the next app or permission could not be verified. The task stopped."); return; }
                    window = nextWindow;
                }
                panel.SetActionStatus("Input sent. The outcome is not verified.");
                SetStatus("Check the app", "Visual input sent; outcome not verified", PillState.Problem);
                if (step == maxSteps - 1) { panel.SetActionStatus("Step limit reached. Task completion is not verified."); return; }
                try { await WindowsSpeech.SpeakAsync("The input was sent, but I cannot verify its outcome.", token); }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; } catch { }
                if (!await WaitForActionStepAsync(microphone, language, key, token))
                { panel.SetActionStatus("Stopped. Earlier clicks may have changed the app."); return; }
                // A launched app can appear while the user is answering the boundary
                // prompt. Re-observe now instead of relying only on the short immediate
                // post-input poll; the next step still needs fresh evidence and approval.
                if (crossAppAtStart)
                {
                    bool readable = Preferences.TryLoad(out var latest);
                    bool permitted = VisualContinuationPolicy.CrossAppAllowed(crossAppAtStart, readable, latest.IvyVisualCrossAppConsent, latest.IvyVisualSequenceConsent);
                    var foreground = Native.CaptureForeground();
                    bool own = foreground.ProcessId == (uint)Environment.ProcessId;
                    var observed = own ? null : WindowActionTarget.CaptureForeground();
                    switch (VisualContinuationPolicy.ChooseForeground(own, observed != null, permitted))
                    {
                        case VisualContinuationPolicy.ForegroundChoice.AdoptObserved: window = observed!; break;
                        case VisualContinuationPolicy.ForegroundChoice.Stop:
                            panel.SetActionStatus("The foreground app or cross-app permission changed. No further input was sent."); return;
                    }
                    if (!permitted) { panel.SetActionStatus("Cross-app permission changed. No further input was sent."); return; }
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch { panel.SetActionStatus("Visual assistance stopped. Check the app; input already sent may have finished."); }
        finally { panel.ShowVisualPreview(null); }
    }

    private async Task RunAccessibleControlAsync(UiActionRequest request, string heard, string? microphone, string language, string key, CancellationToken token, AccessibleControlActions.Candidate? decisionTarget = null, byte[]? decisionImage = null, System.Drawing.Rectangle? decisionDesktop = null, bool requiresGenerative = false, Action<AccessibleControlActions.Candidate>? onVerified = null, bool focusAfterTyping = false)
    {
        if (garden is not { IsVisible: true } panel) return;
        if (!Preferences.TryLoad(out var permission) || !permission.IvyActionsEnabled || !permission.IvyControlConsent || (decisionTarget != null && !DecisionControlAllowed()) || (request.Kind == UiActionKind.Type && !permission.IvyTypingConsent))
        { panel.SetActionStatus("Turn Actions off and on to allow confirmed app controls and typing."); return; }
        var window = actionWindowTarget;
        if (window == null || !window.CanInteract())
        { panel.SetActionStatus("Focus the app first, then use Hey Ivy or the Actions shortcut."); return; }
        AccessibleControlActions.Candidate candidate;
        try
        {
            panel.SetActionStatus("Finding the requested control in the original app…");
            using var observe = CancellationTokenSource.CreateLinkedTokenSource(token);
            observe.CancelAfter(TimeSpan.FromSeconds(8));
            candidate = await Task.Run(() => AccessibleControlActions.Observe(window, request, observe.Token, decisionTarget), observe.Token).WaitAsync(observe.Token);
            if (decisionTarget != null && !AccessibleControlActions.SameCandidate(decisionTarget, candidate)) throw new InvalidOperationException("The selected control changed.");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch { panel.SetActionStatus("Couldn't find one available matching control. Nothing was changed."); return; }
        token.ThrowIfCancellationRequested();
        if (!Preferences.TryLoad(out permission) || !permission.IvyActionsEnabled || !permission.IvyControlConsent || (request.Kind == UiActionKind.Type && !permission.IvyTypingConsent) || !window.CanInteract()) return;
        if (!LocalCaptureAllowed())
        { panel.SetActionStatus("Allow desktop capture in Actions setup to visually check the control. Nothing was changed."); return; }
        var desktopBounds = Forms.SystemInformation.VirtualScreen;
        byte[] controlScreenshot;
        try
        {
            panel.SetActionStatus("Checking the control on the desktop…");
            controlScreenshot = await CaptureForLocalControlAsync(panel, window, token);
            if (Forms.SystemInformation.VirtualScreen != desktopBounds || !LocalCaptureAllowed() || (decisionTarget != null && !DecisionControlAllowed())) return;
            if (decisionTarget != null)
            {
                if (decisionImage == null || decisionDesktop != desktopBounds) throw new InvalidOperationException("The decision screenshot is unavailable.");
                var b = new HybridTargetIdentity.Bounds(candidate.Bounds.X, candidate.Bounds.Y, candidate.Bounds.Width, candidate.Bounds.Height);
                if (ActionScreen.TargetChanged(decisionImage, controlScreenshot, desktopBounds, ActionScreen.Center(b))) throw new InvalidOperationException("The control appearance changed.");
            }
            byte[] marked = await Task.Run(() => ActionScreen.MarkAccessibleControl(controlScreenshot, candidate.Bounds, desktopBounds), token);
            panel.ShowVisualPreview(marked);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch { panel.SetActionStatus("Couldn't visually check that control. Nothing was changed."); return; }
        try
        {
        string verb = ControlActionLabels.Verb(request.Kind);
        string type = ControlActionLabels.Type(request.Kind);
        string label = request.Kind == UiActionKind.Type
            ? $"{verb} the {candidate.Name} {type} with {candidate.Text} in the original app"
            : $"{verb} the {candidate.Name} {type} in the original app. This may submit or change data";
        var approval = await ConfirmIvyActionAsync(label, heard, microphone, language, key, token);
        if (approval == null)
        { panel.SetActionStatus("Not confirmed. Nothing was changed."); return; }
        token.ThrowIfCancellationRequested();
        if (actionsCancelled || wakeLocked || !Preferences.TryLoad(out permission) || !permission.IvyActionsEnabled || !permission.IvyControlConsent || (decisionTarget != null && !DecisionControlAllowed()) || (request.Kind == UiActionKind.Type && !permission.IvyTypingConsent) || !window.CanInteract())
        { panel.SetActionStatus("The app or permission changed. Nothing was sent."); return; }
        panel.SetActionStatus("Sending the confirmed control action…");
        try
        {
            panel.ShowVisualPreview(null);
            panel.Hide();
            if (!window.ActivateForAction()) throw new InvalidOperationException("The original window changed.");
            await Task.Delay(300, token);
            if (!LocalCaptureAllowed() || wakeLocked || Forms.SystemInformation.VirtualScreen != desktopBounds) throw new InvalidOperationException("Capture permission or desktop changed.");
            byte[] current = await Task.Run(ActionScreen.CaptureDesktop, token).WaitAsync(TimeSpan.FromSeconds(5), token);
            var candidateBounds = new HybridTargetIdentity.Bounds(candidate.Bounds.X, candidate.Bounds.Y, candidate.Bounds.Width, candidate.Bounds.Height);
            if (await Task.Run(() => ActionScreen.TargetChanged(controlScreenshot, current, desktopBounds, ActionScreen.Center(candidateBounds)), token).WaitAsync(TimeSpan.FromSeconds(5), token)) throw new InvalidOperationException("The target appearance changed after approval.");
            using var execute = CancellationTokenSource.CreateLinkedTokenSource(token);
            execute.CancelAfter(TimeSpan.FromSeconds(8));
            actionLatency?.Dispatch();
            var result = await ActionExecutionGate.Shared.RunApprovedAsync(actionApprovals, approval, () => {
                if (actionsCancelled || wakeLocked || (requiresGenerative && !GenerativeActionsAllowed()) || !LocalCaptureAllowed() || !Preferences.TryLoad(out var latest) || !latest.IvyControlConsent || (decisionTarget != null && !DecisionControlAllowed()) || (request.Kind == UiActionKind.Type && !latest.IvyTypingConsent)) throw new InvalidOperationException("Permission changed.");
                return AccessibleControlActions.Execute(window, candidate, execute.Token, focusAfterTyping);
            }, execute.Token).WaitAsync(execute.Token);
            if (result == AccessibleControlActions.Outcome.Verified) onVerified?.Invoke(candidate);
            if (panel.IsLoaded) { panel.Show(); panel.Activate(); }
            string message = result switch { AccessibleControlActions.Outcome.Verified => "The control state was verified.", AccessibleControlActions.Outcome.AlreadyDone => "The control was already in that state.", _ => "The app received the action, but Ivy cannot verify its outcome." };
            panel.SetActionStatus(message);
            SetStatus(result == AccessibleControlActions.Outcome.Unverified ? "Check the app" : "Done", message, result == AccessibleControlActions.Outcome.Unverified ? PillState.Problem : PillState.Done);
            try { await WindowsSpeech.SpeakAsync(message, token); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; } catch { }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch { panel.SetActionStatus("Could not verify the action. A request already sent to the app may still finish."); }
        finally { if (panel.IsLoaded && !panel.IsVisible) { panel.Show(); panel.Activate(); } }
        }
        finally { panel.ShowVisualPreview(null); }
    }

    private async Task InspectDesktopAsync(string question, CancellationToken token)
    {
        if (garden is not { IsVisible: true } panel) return;
        if (!DesktopPermissionAvailable() || !GoogleKeyStore.Exists)
        { panel.SetActionStatus("Turn Actions off and on to allow desktop capture and Google sharing. Add a Google key in Settings."); return; }
        double previousOpacity = panel.Opacity;
        byte[] png;
        try
        {
            panel.SetActionStatus("Capturing the entire desktop for Google…");
            // Do not obscure the desktop with Ivy's own Garden panel. Restore on every exit.
            panel.Opacity = 0;
            await Task.Delay(300, token);
            if (!DesktopPermissionAvailable() || wakeLocked) return;
            png = await Task.Run(ActionScreen.CaptureDesktop, token).WaitAsync(TimeSpan.FromSeconds(5), token);
        }
        finally { panel.Opacity = previousOpacity; }
        token.ThrowIfCancellationRequested();
        if (!DesktopPermissionAvailable() || wakeLocked || !GoogleKeyStore.Exists) return;
        panel.SetActionStatus("Sending the desktop and your question to Google…");
        double? probability = await GoogleDecisions.AskAsync(png, question, GoogleKeyStore.Load(), token);
        token.ThrowIfCancellationRequested();
        string result = probability is not double p ? "Google gave no usable answer." : p >= .85 ? $"Google estimates yes ({p:P0}); this can be wrong." : p <= .15 ? $"Google estimates no ({1-p:P0}); this can be wrong." : $"Google is uncertain ({p:P0} yes).";
        panel.SetActionStatus(result + " No computer action was performed.");
        try { await WindowsSpeech.SpeakAsync(probability is not double value ? "I could not get an answer." : value >= .85 ? "Google estimates yes, but it could be wrong." : value <= .15 ? "Google estimates no, but it could be wrong." : "Google is uncertain.", token); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; } catch { }
    }
    private static bool DesktopPermissionAvailable() => Preferences.TryLoad(out var p) && p.IvyActionsEnabled && p.IvyDesktopCaptureConsent && p.IvyDesktopGoogleConsent;

    private static async Task<LocalActionSpeech> StartLocalActionSpeechAsync(CancellationToken token)
    {
        var opening = Task.Run(() => new LocalActionSpeech());
        try { return await opening.WaitAsync(TimeSpan.FromSeconds(8), token); }
        catch
        {
            // If a slow recognizer returns after timeout, do not leave its worker alive.
            _ = opening.ContinueWith(t => { if (t.Status == TaskStatus.RanToCompletion) t.Result.Dispose(); }, TaskScheduler.Default);
            throw;
        }
    }
    private sealed record ActionReply(byte[] Audio, string? LocalText);
    // Exclude the chime, and stream the reply locally as it arrives when selected.
    private async Task<ActionReply?> RecordActionReplyAsync(GardenWindow panel, string? microphone, string instruction, CancellationToken token)
    {
        panel.SetActionStatus("Preparing microphone. Answer after the chime.");
        using var input = new AudioRecorder(microphone, microphoneKeeper);
        using var local = recordingPreferences?.IvyActionsLocalSpeech == true ? await StartLocalActionSpeechAsync(token) : null;
        byte[]? wav = null;
        int replyOffset = 0;
        bool finished = false;
        try
        {
            await input.StartAsync(token);
            token.ThrowIfCancellationRequested();
            if (!await StatusSounds.PlayStartAsync(true, token)) throw new InvalidOperationException("The listening cue could not be played.");
            replyOffset = input.CapturedBytes & ~1;
            local?.BeginAt(replyOffset);
            var activity = new ActionVoiceConfirmation.ReplyActivity(replyOffset);
            var timer = Stopwatch.StartNew();
            panel.SetActionStatus("Listening now: " + instruction + (local != null ? " Using the installed Windows recognizer." : " Your reply goes to Groq."));
            while (timer.Elapsed < TimeSpan.FromSeconds(15))
            {
                token.ThrowIfCancellationRequested();
                await Task.Delay(100, token);
                byte[] pcm = input.SnapshotPcm();
                local?.Feed(pcm);
                activity.Update(pcm);
                if (activity.Finished) { finished = true; break; }
                if (!activity.HasSignal && timer.Elapsed >= TimeSpan.FromSeconds(10)) break;
            }
            panel.SetActionStatus(finished ? "Checking your reply…" : "Didn't hear a complete reply. Nothing was approved.");
        }
        finally { try { wav = await input.StopAsync(); } catch { } }
        token.ThrowIfCancellationRequested();
        if (!finished || wav == null || wav.Length < 44 || replyOffset > wav.Length - 44) return null;
        int bytes = (wav.Length - 44 - replyOffset) & ~1;
        if (bytes <= 0) return null;
        byte[] pcmReply = new byte[bytes];
        Buffer.BlockCopy(wav, 44 + replyOffset, pcmReply, 0, bytes);
        byte[] reply = WavEncoder.Encode16KhzMono(pcmReply);
        if (!ActionVoiceConfirmation.HasUsableSignal(reply)) return null;
        string? localText = local == null ? null : await local.FinishAsync(wav[44..], token);
        return new ActionReply(reply, localText);
    }

    // Keep the approval/boundary deadline bounded while allowing a 429 model fallback to finish.
    // Cancellation reaches the transcriber itself, so no retry starts after a timeout or Stop.
    private async Task<string> TranscribeActionReplyAsync(byte[] recorded, string key, string language, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        return await session.TranscribeAsync(recorded, false, key, language, "", deadline.Token).WaitAsync(deadline.Token);
    }

    // Control is listened for only at safe boundaries; it does not interrupt a Windows API call.
    // A pause has a hard expiry and never implies approval of the next step.
    private async Task<bool> WaitForActionStepAsync(string? microphone, string language, string key, CancellationToken token)
    {
        await StopProcessingStopAsync().WaitAsync(TimeSpan.FromSeconds(4), token);
        try { return await WaitForActionStepCoreAsync(microphone, language, key, token); }
        finally { if (processingStopAvailable && !token.IsCancellationRequested && actionsRecording) await StartProcessingStopAsync(token); }
    }
    private async Task<bool> WaitForActionStepCoreAsync(string? microphone, string language, string key, CancellationToken token)
    {
        if (garden is not { IsVisible: true } panel) return false;
        var deadline = DateTime.UtcNow.AddSeconds(60);
        bool paused = false;
        while (DateTime.UtcNow < deadline)
        {
            token.ThrowIfCancellationRequested();
            if (actionsCancelled || !Preferences.TryLoad(out var preferences) || !preferences.IvyActionsEnabled) return false;
            try
            {
                panel.SetActionStatus(paused ? "Paused. Listen for the chime." : "Between steps. Listen for the chime.");
                await WindowsSpeech.SpeakAsync(paused ? "Paused. After the chime, say resume or stop." : "After the chime, say continue, pause, or stop.", token);
                await Task.Delay(800, token);
                ActionReply? recorded = await RecordActionReplyAsync(panel, microphone, paused ? "say resume or stop." : "say continue, pause, or stop.", token);
                token.ThrowIfCancellationRequested();
                if (recorded == null) return false;
                string response = recorded.LocalText ?? await TranscribeActionReplyAsync(recorded.Audio, key, language, token);
                token.ThrowIfCancellationRequested();
                switch (ActionVoiceConfirmation.ParseStepControl(response))
                {
                    case ActionVoiceConfirmation.StepControl.Continue: return DateTime.UtcNow < deadline;
                    case ActionVoiceConfirmation.StepControl.Pause: paused = true; break;
                    default: return false;
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch { panel.SetActionStatus("Voice control unavailable. The task stopped."); return false; }
        }
        panel.SetActionStatus("Pause timed out. The task stopped.");
        return false;
    }

    // The visual choice remains available throughout. The speech path is cancelled and its
    // recorder fully stopped before any accepted action is executed.
    private async Task<ActionApprovalCoordinator.Lease?> ConfirmIvyActionAsync(string label, string heard, string? microphone, string language, string key, CancellationToken token)
    {
        if (garden is not { IsVisible: true } panel) return null;
        actionLatency?.ProposalReady();
        var proposal = actionApprovals.Propose();
        if (proposal == null) return null;
        await StopProcessingStopAsync().WaitAsync(TimeSpan.FromSeconds(4), token);
        panel.SetActionStatus("Heard: " + heard + " — confirm " + label + ".");
        Task<bool> manual = panel.ShowActionApproval();
        using var speechCancel = CancellationTokenSource.CreateLinkedTokenSource(token);
        using var expiry = CancellationTokenSource.CreateLinkedTokenSource(token);
        expiry.CancelAfter(TimeSpan.FromSeconds(75));
        Task<bool?> spoken = ListenForIvyApprovalAsync(label, microphone, language, key, panel, speechCancel.Token);
        try
        {
            Task timeout = Task.Delay(Timeout.Infinite, expiry.Token);
            Task first = await Task.WhenAny(manual, spoken, timeout);
            token.ThrowIfCancellationRequested();
            bool approved = false;
            if (first == manual) approved = await manual;
            else if (first == spoken)
            {
                bool? response = await spoken;
                if (response.HasValue) approved = response.Value;
                else if (await Task.WhenAny(manual, timeout) == manual) approved = await manual;
            }
            token.ThrowIfCancellationRequested();
            var lease = approved && !expiry.IsCancellationRequested && !actionsCancelled ? actionApprovals.Approve(proposal) : null;
            if (lease != null) actionLatency?.Approved();
            return lease;
        }
        finally
        {
            speechCancel.Cancel();
            try { await spoken; } catch (OperationCanceledException) { } catch { }
            panel.HideActionApproval();
            if (processingStopAvailable && !token.IsCancellationRequested && actionsRecording) await StartProcessingStopAsync(token);
        }
    }
    private async Task<bool?> ListenForIvyApprovalAsync(string label, string? microphone, string language, string key, GardenWindow panel, CancellationToken token)
    {
        try
        {
            panel.SetActionStatus("Ivy is asking: " + label + "? Answer after the chime.");
            // Do not speak the affirmative phrase before capture: speaker echo is not approval.
            await WindowsSpeech.SpeakAsync("May I " + ActionVoiceConfirmation.SafePromptLabel(label) + "? Answer after the chime.", token);
            await Task.Delay(800, token); // Keep the spoken prompt and its playback tail out of capture.
            ActionReply? recorded = await RecordActionReplyAsync(panel, microphone, "say yes or no.", token);
            token.ThrowIfCancellationRequested();
            if (recorded == null) return false;
            panel.SetActionStatus("Checking your spoken confirmation…");
            string reply = recorded.LocalText ?? await TranscribeActionReplyAsync(recorded.Audio, key, language, token);
            token.ThrowIfCancellationRequested();
            return ActionVoiceConfirmation.Approves(reply);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch { panel.SetActionStatus("Voice confirmation unavailable. Use the buttons, or stop."); return null; }
    }

    private void SetWakeStatus(string message, bool listening)
    {
        wakeStatus = message;
        WakeIndicator.Visibility = listening ? Visibility.Visible : Visibility.Collapsed;
        garden?.SetWakeStatus(message);
    }
    private async Task StartWakeAsync()
    {
        if (DateTime.UtcNow < wakeCooldownUntil) { SetWakeStatus("Wake listening is paused for one minute after a long recording.", false); return; }
        if (!IsLoaded || wakeLocked || wakeListener != null || wakeStartup != null || busy || recorder != null || actionsRecording) return;
        if (!Preferences.TryLoad(out var p) || !p.IvyActionsEnabled || !p.IvyWakeEnabled) return;
        if (!KeyStore.Exists) { SetWakeStatus("Add a Groq key in Settings to start wake listening.", false); return; }
        int generation = ++wakeGeneration;
        microphoneKeeper.Stop();
        SetWakeStatus("Starting local wake listening…", false);
        async Task StartCore()
        {
            try
            {
                var listener = await Task.Run(() => new ActionWakeListener((string phrase) => Dispatcher.BeginInvoke(new Action(() => _ = OnWakePhraseAsync(phrase, generation))), "hey ivy", "ivy listen", "ivy go quiet"));
                if (generation != wakeGeneration || wakeLocked || !IsLoaded || busy || recorder != null || !Preferences.TryLoad(out var saved) || !saved.IvyWakeEnabled || !saved.IvyActionsEnabled)
                { await Task.Run(listener.Dispose); return; }
                wakeListener = listener;
                SetWakeStatus("Wake listening is active on the Windows default microphone. Say Hey Ivy.", true);
            }
            catch
            {
                if (generation == wakeGeneration) { SetWakeStatus("Wake listening unavailable. Check Windows speech recognition and microphone permissions.", false); ResumeMicrophoneKeeper(); }
            }
        }
        Task starting = StartCore(); wakeStartup = starting;
        try { await starting; } finally { if (ReferenceEquals(wakeStartup, starting)) wakeStartup = null; }
    }
    private async Task ResumeWakeAfterCooldownAsync()
    {
        try
        {
            TimeSpan delay = wakeCooldownUntil - DateTime.UtcNow;
            if (delay > TimeSpan.Zero) await Task.Delay(delay, lifetime.Token);
            await StartWakeAsync();
        }
        catch (OperationCanceledException) { }
    }
    private async Task StopWakeAsync()
    {
        wakeGeneration++;
        var starting = wakeStartup;
        if (starting != null) await starting;
        var listener = wakeListener; wakeListener = null;
        SetWakeStatus("Wake listening is off or paused during an action.", false);
        if (listener != null) await Task.Run(listener.Dispose);
    }
    private async Task OnWakePhraseAsync(string phrase, int generation)
    {
        if (generation != wakeGeneration || wakeListener == null || wakeLocked || !Preferences.TryLoad(out var preferences) || !preferences.IvyActionsEnabled || !preferences.IvyWakeEnabled) return;
        if (ActionVoiceControl.Parse(phrase) != ActionVoiceControl.Command.DisableWake) { await OnWakeAsync(); return; }
        try
        {
            preferences.IvyWakeEnabled = false; preferences.Save();
            await StopWakeAsync().WaitAsync(TimeSpan.FromSeconds(6), lifetime.Token);
            SetWakeStatus("Wake listening is off. Turn Actions off and on to enable it again.", false);
            garden?.SetActionStatus("Wake listening is off. You can still use the Actions button or shortcut.");
            try { await WindowsSpeech.SpeakAsync("Wake listening is off.", lifetime.Token); } catch { }
        }
        catch { SetWakeStatus("Could not turn off wake listening. Use the Actions control in Garden.", false); }
    }
    private async Task OnWakeAsync()
    {
        if (waking || wakeListener == null || wakeLocked || busy || recorder != null || actionsRecording) return;
        waking = true;
        var actionTarget = foregroundActions?.ForGarden() ?? WindowActionTarget.CaptureForeground();
        try
        {
            await StopWakeAsync().WaitAsync(TimeSpan.FromSeconds(6), lifetime.Token);
            if (!Preferences.TryLoad(out var p) || !p.IvyWakeEnabled || !p.IvyActionsEnabled || busy || recorder != null) return;
            if (garden?.IsVisible != true) ShowGarden();
            if (garden != null) garden.StartPage = 3;
            await ToggleIvyActionAsync(actionTarget);
        }
        catch { SetWakeStatus("Wake listening stopped. Use the Actions shortcut and check microphone permissions.", false); }
        finally { waking = false; if (!actionsRecording && recorder == null && !busy) _ = StartWakeAsync(); }
    }
    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason == SessionSwitchReason.SessionLock) { foregroundActions?.Clear(); actionApprovals.Invalidate(); wakeLocked = true; _ = StopWakeAsync(); _ = StopIvyActionAsync(); }
        else if (e.Reason == SessionSwitchReason.SessionUnlock) { wakeLocked = false; _ = StartWakeAsync(); }
    }

    private async Task<bool> StartProcessingStopAsync(CancellationToken token)
    {
        if (processingStopShutdown != null) await StopProcessingStopAsync().WaitAsync(TimeSpan.FromSeconds(4), token);
        if (processingStopListener != null || !actionsRecording || token.IsCancellationRequested) return processingStopListener != null;
        int version = actionSessionVersion;
        Task<ActionWakeListener> opening = Task.Run(() => new ActionWakeListener((string phrase) => Dispatcher.BeginInvoke(new Action(() => { if (version == actionSessionVersion) _ = HandleActionVoiceStopAsync(ActionVoiceControl.Parse(phrase)); })), "ivy stop", "stop ivy", "ivy cancel", "cancel ivy", "ivy go quiet"));
        try
        {
            var listener = await opening.WaitAsync(TimeSpan.FromSeconds(4), token);
            if (!actionsRecording || token.IsCancellationRequested) { await Task.Run(listener.Dispose); return false; }
            processingStopListener = listener;
            return true;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            processingStopShutdown = opening.ContinueWith(t => { if (t.Status == TaskStatus.RanToCompletion) t.Result.Dispose(); }, TaskScheduler.Default); throw;
        }
        catch (TimeoutException)
        {
            processingStopShutdown = opening.ContinueWith(t => { if (t.Status == TaskStatus.RanToCompletion) t.Result.Dispose(); }, TaskScheduler.Default);
            throw; // Do not open another microphone while this one might still be starting.
        }
        catch { return false; } // Device/recognizer unavailable; shortcut and Stop remain available.
    }
    private async Task StopProcessingStopAsync()
    {
        if (processingStopShutdown == null && processingStopListener != null)
        {
            var listener = processingStopListener; processingStopListener = null;
            processingStopShutdown = Task.Run(listener.Dispose);
        }
        var pending = processingStopShutdown;
        if (pending == null) return;
        await pending;
        if (ReferenceEquals(processingStopShutdown, pending)) processingStopShutdown = null;
    }
    private async Task HandleActionVoiceStopAsync(ActionVoiceControl.Command command)
    {
        if (!actionsRecording || actionsCancelled || command is not (ActionVoiceControl.Command.Cancel or ActionVoiceControl.Command.DisableWake)) return;
        bool quiet = command == ActionVoiceControl.Command.DisableWake, saved = false;
        if (quiet && Preferences.TryLoad(out var preferences))
        {
            try { preferences.IvyWakeEnabled = false; preferences.Save(); saved = true; } catch { }
        }
        await StopIvyActionAsync();
        string message = quiet ? saved ? "Stopped. Wake listening is off. Turn Actions off and on to enable it again." : "Stopped, but wake listening could not be turned off." : "Stopped. Wake listening remains on.";
        garden?.SetActionStatus(message);
        if (quiet && saved) SetWakeStatus("Wake listening is off. Turn Actions off and on to enable it again.", false);
        try { await WindowsSpeech.SpeakAsync(quiet ? saved ? "Stopped. Wake listening is off." : "Stopped, but I could not turn off wake listening." : "Stopped. Wake listening remains on.", lifetime.Token); } catch { }
    }

    private async Task MonitorActionRecordingAsync(AudioRecorder input, CancellationToken token)
    {
        int lastBytes = 0;
        try
        {
            while (!token.IsCancellationRequested)
            {
                await Task.Delay(700, token);
                if (!actionsRecording || recorder != input || busy) return;
                byte[] all = input.SnapshotPcm();
                if (all.Length < 32000 || all.Length - lastBytes < 16000) continue;
                lastBytes = all.Length;
                int start = Math.Max(0, all.Length - 4 * 32000) & ~1;
                byte[] tail = all[start..];
                // At most one recognizer task at a time. If a Windows recognizer hangs, abandon
                // monitoring instead of queueing work; the hard time limit still stops recording.
                var command = await Task.Run(() => ActionAudioControl.Recognize(tail), token).WaitAsync(TimeSpan.FromSeconds(3), token);
                token.ThrowIfCancellationRequested();
                if (!actionsRecording || recorder != input || busy) return;
                if (command == ActionVoiceControl.Command.Cancel || command == ActionVoiceControl.Command.DisableWake)
                { await HandleActionVoiceStopAsync(command); return; }
                if (command == ActionVoiceControl.Command.Finish)
                {
                    actionVoiceFinish = true;
                    garden?.SetActionStatus("Finishing your request…");
                    await ToggleAsync(); return;
                }
            }
        }
        catch (OperationCanceledException) { }
        catch
        {
            if (actionsRecording && recorder == input && !busy)
                garden?.SetActionStatus("Voice stop is unavailable. Use Stop or the Actions shortcut.", listening: true);
        }
    }

    private async Task ToggleIvyActionAsync(WindowActionTarget? windowTarget = null)
    {
        if (!Preferences.Load().IvyActionsEnabled) { garden?.SetActionStatus("Enable Ivy Actions with its Garden creature first."); return; }
        if (actionsRecording && recorder != null && !busy) { garden?.SetActionStatus("Transcribing…"); await ToggleAsync(); return; }
        if (recorder != null || busy || actionsRecording) { garden?.SetActionStatus("Finish the current recording or task first."); return; }
        if (!Preferences.TryLoad(out var actionSettings)) { garden?.SetActionStatus("Could not read Actions settings. Nothing was started."); return; }
        if (!ActionPlanningPolicy.HasPlanner(actionSettings.IvyDecisionsOnly, actionSettings.IvyGenerativePlanningConsent, actionSettings.IvyDesktopCaptureConsent, actionSettings.IvyDesktopGoogleConsent, actionSettings.IvyDecisionRoutingConsent, GoogleKeyStore.Exists))
        {
            garden?.SetActionStatus("No Actions planner is available. Turn Actions off and set it up again: allow generative planning or enable desktop capture, Google sharing and routing, and add a Google key in Settings.");
            try { await WindowsSpeech.SpeakAsync("Actions needs a planner. Please review Actions setup in the Garden.", lifetime.Token); } catch { }
            return;
        }
        actionApprovals.Start();
        actionLatency = new ActionLatencySession(actionLatencyMetrics);
        actionsRecording = true; actionsCancelled = false; actionSessionVersion++;
        actionWindowTarget = windowTarget;
        garden?.SetActionBusy(true);
        garden?.SetActionStatus("Listening. Say Ivy done to finish, Ivy stop to cancel, or Ivy go quiet to turn wake off.", listening: true);
        await ToggleAsync();
        if (!actionsRecording) { actionLatency = null; actionApprovals.Invalidate(); actionWindowTarget = null; garden?.SetActionBusy(false); }
        if (!actionsRecording && recorder == null && !busy && garden != null && !KeyStore.Exists && !Preferences.Load().IvyActionsLocalSpeech) garden.SetActionStatus("Add a Groq key or choose local Actions speech.");
    }
    private async Task StopIvyActionAsync()
    {
        if (!actionsRecording) return;
        actionApprovals.Invalidate();
        actionsCancelled = true; recordingCancellation?.Cancel();
        garden?.SetActionStatus("Stopping. An action already sent may still finish.");
        if (recorder != null && !busy) await ToggleAsync();
    }

    // Called immediately after confirmed insertion, even while the session is still busy.
    // Later status/cleanup calls must not replace this with the five-second idle timer.
    private void SchedulePostInsertionRest()
    {
        postInsertionRestPending = true;
        idleHideTimer.Stop();
        idleHideTimer.Interval = IslandGeometry.RestAfterInsertion;
        idleHideTimer.Start();
    }
    private void ScheduleIdleHide(TimeSpan? after = null)
    {
        if (postInsertionRestPending) return;
        idleHideTimer.Stop();
        // Resting applies even when the bar is never hidden; "hide when not in use" only
        // decides whether the bar disappears entirely instead of shrinking.
        if (recorder == null && !busy && !SettingsOpen && notificationArea != null)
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
    // m:ss, capped the way the recorder is capped. The chip is monospaced so a 9 -> 10 change
    // does not shift everything beside it.
    private string ElapsedLabel()
    {
        var elapsed = listeningStartedAt?.Elapsed ?? TimeSpan.Zero;
        if (elapsed > TimeSpan.FromMinutes(2)) elapsed = TimeSpan.FromMinutes(2);
        return $"{(int)elapsed.TotalMinutes}:{elapsed.Seconds:00}";
    }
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
    private void OpenGarden(object sender, RoutedEventArgs e) => ShowGarden();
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
    // Settings is a page of the Garden, so this opens the Garden and puts that page in it.
    // There is no second window any more: the tray, the pill's menu and the Garden's own links all
    // land in the same frame, which is why the palette, the vine and the Bud state cannot drift
    // apart between "the app" and "the options".
    private void ShowSettings(string page = "start")
    {
        if (recorder != null || busy) { ShowPill(); SetStatus("One at a time", "Press shortcut to stop recording", PillState.Problem); return; }
        // Recover the pill first so a broken window cannot hide the only route to Settings.
        EnsurePillReachable();
        LearningFeedback.Cancel("Learning check stopped because Settings opened before the 25-second check.");
        learningGeneration++;
        idleHideTimer.Stop();
        ShowGarden();
        garden?.OpenSettings(page);
    }

    private void ShowSettingsFromMenu() => ShowSettings("start");

    // Everything Settings cannot do by itself: shortcuts that live in the running app, the
    // windows it opens, the microphone keeper, and quitting.
    private void AttachSettings(SettingsView page)
    {
        settings = page;
        page.GroqKeyChanged += async (_, _) => { await StopWakeAsync(); await StartWakeAsync(); };
        page.CanCaptureShortcut = () => !busy && recorder == null && !holdSession;
        page.ShortcutCaptureChanged = CaptureChanged;
        page.ApplyShortcut = binding => ConfigureShortcut(binding);
        page.ApplyUndoShortcut = ConfigureUndoShortcut;
        page.ApplyCommandShortcut = ConfigureCommandShortcut;
        page.ApplyActionsShortcut = ConfigureActionsShortcut;
        page.PreferencesSaved += (_, _) =>
        {
            var saved = Preferences.Load();
            // Apply the microphone choice now: the user just changed it, and the next press
            // should use it without a restart.
            if (wakeListener == null && wakeStartup == null)
            {
                if (saved.KeepMicrophoneReady) { microphoneKeeper.Stop(); microphoneKeeper.Start(saved.Microphone); }
                else microphoneKeeper.Stop();
            }
            if (!saved.HidePillWhenIdle) { idleHideTimer.Stop(); ShowPill(); }
            // The key just saved is the one the app now has to register. Reporting the result here
            // is what keeps the pill's "is taken" line and the page's line about the same fact.
            var proposed = ShortcutBinding.From(Preferences.Load());
            if (proposed.Valid)
            {
                if (ConfigureShortcut(proposed) is { } problem) ShortcutFailure(problem);
                else ClearShortcutProblem();
            }
            RefreshGarden();
        };
        page.OpenHistoryRequested = ShowHistory;
        page.Exit = () => Application.Current.Shutdown();
        // Settings shows the same fact the pill does: the key on the button, and one line
        // underneath saying whether Windows actually accepted it.
        page.ReportShortcutProblem(shortcutProblem);
        WakeUpdateCheck();
        page.CheckForUpdates = () => CheckForUpdatesFromSettingsAsync();
        page.DownloadLatestUpdate = () => DownloadUpdateFromSettingsAsync();
        page.LastUpdateProblem = () => LastUpdateProblem;
        page.LastInstallProblem = () => LastInstallProblem;
        page.OpenNotes = ToggleNotes;
        page.OpenNotesForSnippetsRequested = () =>
        {
            ToggleNotes();
            // The notes window is created on the first call, so this runs after Show.
            notesWindow?.PromptSnippets();
        };
    }
    // Called by onboarding's hand-off and by anything outside this class that needs the page.
    internal void ShowSettingsPage() => ShowSettings("start");

    // The Garden is the app's home. It is a view over the same state the pill shows, so the two
    // can never disagree: every refresh reads pillVisualState, pendingRecovery and the recorder,
    // exactly as the pill does, rather than keeping its own copy.
    private void ShowHistory()
    {
        try
        {
            var history = new HistoryWindow { Owner = garden?.IsVisible == true ? garden : this };
            history.Show();
        }
        catch (Exception exception) { CrashGuard.Report(exception, "opening saved dictations"); }
    }

    private void ShowGarden()
    {
        try
        {
            EnsurePillReachable();
            if (garden?.IsVisible == true) { RefreshGarden(); garden.Activate(); return; }
            if (garden == null)
            {
                garden = new GardenWindow();
                garden.WakeSettingsChanged += async (_, _) => { await StopWakeAsync(); await StartWakeAsync(); };
                garden.ActionRequested += async (_, _) => await ToggleIvyActionAsync(foregroundActions?.ForGarden());
                garden.ActionLatencyRequested += (_, _) => IvyDialog.Show(actionLatencyMetrics.Report(), "Actions latency");
                garden.ActionStopRequested += async (_, _) => await StopIvyActionAsync();
                garden.DictationRequested += async (_, action) =>
                {
                    // The Garden started it, so the Bud has to be visible while it listens: a
                    // recording with no visible state is a recording the user cannot stop.
                    ShowPill();
                    idleHideTimer.Stop();
                    if (action == "stop") { if (recorder != null && !busy) await ToggleAsync(); }
                    else if (recorder == null && !busy) await ToggleAsync(Native.CaptureForeground());
                    RefreshGarden();
                };
                garden.RecoveryRequested += (_, _) => RecoverLast();
                // A preference written from the Garden (a tone, a language, a retention window) has
                // to reach the running app, not just the file: the hotkey and the pill both read
                // the same settings, so both are re-read the moment one changes.
                garden.OptionsChanged += (_, _) => { ApplyLivePreferences(); RefreshGarden(); };
                // The Settings page is created by the Garden when it is first opened, and asks the
                // host for its capabilities here. Every callback below used to be attached to a
                // SettingsWindow in ShowSettings; the page is the same page, one frame over.
                garden.SettingsOpened += (_, page) => AttachSettings(page);
                garden.SettingsClosed += (_, _) => settings = null;
                garden.Closed += (_, _) =>
                {
                    _ = StopIvyActionAsync();
                    // The Settings page died with the window, so the host must not keep pointing at
                    // it: a stale page would answer "is Settings open?" after it has gone.
                    garden = null;
                    settings = null;
                    Dispatcher.BeginInvoke(new Action(() => ScheduleIdleHide()));
                };
            }
            RefreshGarden();
            garden.SetWakeStatus(wakeStatus);
            garden.SetActionBusy(actionsRecording);
            garden.Show();
            garden.Activate();
        }
        catch (Exception exception) { CrashGuard.Report(exception, "opening the Garden"); }
    }

    private void RefreshGarden()
    {
        if (garden == null) return;
        garden.ShortcutProblem = shortcutProblem;
        garden.CurrentState = CurrentPillState;
        garden.LastProblem = lastProblemText;
        garden.RecoverableText = pendingRecovery?.Text;
        garden.RefreshGarden();
    }
    private async void StopPillRecording(object sender, RoutedEventArgs e)
    {
        if (recorder != null && !busy && !currentShortcut.Hold) await ToggleAsync();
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
    // Convert the selected monitor's work area into this window's WPF coordinates.
    private System.Windows.Rect WorkAreaFor(Forms.Screen screen)
    {
        var r = screen.WorkingArea;
        var transform = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
        var topLeft = transform.Transform(new Point(r.Left, r.Top));
        var bottomRight = transform.Transform(new Point(r.Right, r.Bottom));
        return new System.Windows.Rect(topLeft, bottomRight);
    }
    private System.Windows.Rect CurrentWorkArea()
    {
        var screen = CurrentScreen();
        return screen == null ? SystemParameters.WorkArea : WorkAreaFor(screen);
    }
    private double islandAnchorX = double.NaN;
    private double islandAnchorY = double.NaN;
    private void PositionPill(double x, double bottom, bool remember = true)
    {
        islandAnchorX = x; islandAnchorY = bottom;
        Left = x - Width / 2;
        Top = bottom - (IslandGeometry.WindowHeight - IslandGeometry.WindowPadding);
        if (remember) RememberPlacement();
    }
    private void PositionPillWithin(double x, double bottom, System.Windows.Rect area)
    {
        // Clamp the visible capsule, not the much wider transparent expanded-state window.
        var anchor = IslandGeometry.ClampVisibleAnchor(x, bottom, area.Left, area.Top, area.Right, area.Bottom);
        PositionPill(anchor.X, anchor.Bottom);
    }
    private void FitExpandedOnScreen(double visibleWidth)
    {
        if (!IsLoaded || !double.IsFinite(islandAnchorX) || !double.IsFinite(islandAnchorY)) return;
        // Use the monitor containing Ivy, not whichever monitor the mouse is currently over.
        var toDevice = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice ?? Matrix.Identity;
        var device = toDevice.Transform(new Point(islandAnchorX, islandAnchorY));
        var screen = Forms.Screen.FromPoint(new System.Drawing.Point((int)Math.Round(device.X), (int)Math.Round(device.Y)));
        var area = WorkAreaFor(screen);
        double half = Math.Min(visibleWidth / 2, area.Width / 2);
        double x = Math.Clamp(islandAnchorX, area.Left + half, area.Right - half);
        if (Math.Abs(x - islandAnchorX) > 0.1) PositionPill(x, islandAnchorY, remember: false);
    }
    private void EnsurePillReachable()
    {
        if (!IsLoaded || !double.IsFinite(islandAnchorX) || !double.IsFinite(islandAnchorY)) return;
        // Test the actual visible anchor across all monitors, not the large invisible window.
        foreach (var screen in Forms.Screen.AllScreens)
        {
            var area = WorkAreaFor(screen);
            if (area.Contains(new Point(islandAnchorX, islandAnchorY - IslandGeometry.CollapsedHeight / 2))) return;
        }
        var fallback = CurrentWorkArea();
        PositionPillWithin(fallback.Left + fallback.Width / 2, fallback.Bottom - IslandGeometry.BottomGap, fallback);
        SetStatus("Centred", $"Moved back on screen. Press {RecoveryAccess.MenuShortcutLabel} for the menu", PillState.Done);
    }
    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        if (!IsLoaded) return;
        EnsurePillReachable();
        ApplyIslandShape(islandExpanded, animate: false);
    }
    private void RememberPlacement()
    {
        try
        {
            if (!Preferences.TryLoad(out var preferences)) return;
            if (preferences.PillAnchorX is double x && preferences.PillAnchorY is double y && Math.Abs(x - islandAnchorX) < 1 && Math.Abs(y - islandAnchorY) < 1) return;
            preferences.PillAnchorX = islandAnchorX; preferences.PillAnchorY = islandAnchorY;
            preferences.Save();
        }
        catch { /* Placement is a convenience, never a requirement. */ }
    }
    private void DragPill(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed) return;
        if (e.ClickCount == 2)
        {
            var area = CurrentWorkArea();
            PositionPillWithin(area.Left + area.Width / 2, area.Bottom - IslandGeometry.BottomGap, area);
            return;
        }
        double oldLeft = Left, oldTop = Top;
        try { DragMove(); }
        catch (InvalidOperationException) { return; }
        if (HoverFaceMode && session.State == SessionCoordinator.Phase.Idle && recorder == null)
        {
            var reaction = Math.Abs(Left - oldLeft) < 2 && Math.Abs(Top - oldTop) < 2 ? IvyReaction.Click : IvyReaction.Moved;
            var spec = IvyReactions.For(reaction);
            if (spec.Expression is int expression) HoverFace.React(expression, restoreSurprise: true);
            IvyVoice.Play(spec.Mood);
        }
        var target = CurrentWorkArea();
        PositionPillWithin(Left + Width / 2, Top + IslandGeometry.WindowHeight - IslandGeometry.WindowPadding, target);
    }

    // Dynamic Island style morph. The surface's bounds are the real animated property, so
    // the shape itself grows rather than a scaled copy of it. Content cross-fades, and when
    // the island opens it arrives just after the shape, the way content is revealed once the
    // island has opened. Everything is skipped for reduced motion or high contrast.
    private bool islandExpanded;
    private static bool IslandMotionAllowed => SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;
    private bool HoverFaceMode => hoverExpanded && CurrentPillState == PillState.Idle && pillVisualState == "idle";
    private double IslandContentWidth()
    {
        if (HoverFaceMode) return 176;
        // Measure even while collapsed, so the island opens to the right size in one motion
        // instead of opening narrow and then widening.
        PillContent.Measure(new Size(double.PositiveInfinity, IslandGeometry.ExpandedHeight));
        return IslandGeometry.ContentWidth(PillContent.DesiredSize.Width);
    }
    // The open pill's height depends on the state: the mock's working pill is 44 px, and its
    // sent confirmation is the shorter 36 px one. Both rest on the same bottom line.
    private double PillHeight() => pillVisualState == "done" ? IslandGeometry.SentHeight : IslandGeometry.ExpandedHeight;
    // One place decides what the surface looks like. "Settle" is the state the island must
    // converge to for the current pillVisualState; the animated path is only a transition
    // towards it, and every animation ends by re-applying it. That makes a stuck or
    // half-faded pill impossible: whatever interrupts a morph, the next layout pass or
    // state change lands back on a fully consistent shape, opacity and visibility.
    private void ApplyIslandShape(bool expanded, bool animate)
    {
        islandExpanded = expanded;
        if (expanded) SetContainerWidth(IslandGeometry.ContainerWidth(true));
        UpdatePillRim();
        if (animate && IslandMotionAllowed && IsVisible && PillSurface.IsLoaded)
        {
            double width = expanded ? IslandGeometry.ExpandedWidth(IslandContentWidth()) : IslandGeometry.CollapsedWidth;
            if (expanded) FitExpandedOnScreen(width);
            StartMorph(expanded ? IslandShape.Expanded(width, PillHeight()) : IslandShape.Collapsed,
                expanded ? IslandGeometry.ExpandDuration : IslandGeometry.CollapseDuration);
            return; // The morph owns the shape until it completes and settles.
        }
        StopMorph();
        SettleIsland();
    }
    private void UpdatePillRim()
    {
        PillSurface.BorderBrush = !islandExpanded || HoverFaceMode ? Brushes.White : Palette.Brush(
            CurrentPillState == PillState.Problem ? Palette.BudDanger :
            CurrentPillState == PillState.Listening || CurrentPillState == PillState.Done ? Palette.BudAccent : Palette.BudBorder);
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
        IdleEyes.IsHitTestVisible = false;
        // Opening stops the resting pulse: two independent motions over one surface read as noise.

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
        SurfaceShift.X + (IslandGeometry.WindowWidth - Width) / 2,
        Math.Max(PillContent.Opacity, HoverFace.Opacity),
        IdleEyes.Opacity);
    private void ApplyShape(IslandShape shape, bool final)
    {
        // Setting these directly wins over any property animation; a leftover animation holding
        // the radius is exactly what produced the boxed pill.
        PillSurface.Width = shape.Width;
        PillSurface.Height = shape.Height;
        PillSurface.CornerRadius = new CornerRadius(shape.Radius);
        SurfaceShift.X = IslandGeometry.LocalLeft(shape.Left, Width);
        // Bottom-align the surface in the fixed window as it changes height, so the resting
        // capsule and the open pill both sit on the same line above the taskbar, and the pill
        // grows upward from where the capsule was rather than drifting away from it.
        Canvas.SetTop(PillSurface, IslandGeometry.WindowHeight - IslandGeometry.WindowPadding - shape.Height);
        PillContent.Opacity = shape.TextOpacity;
        HoverFace.Opacity = shape.TextOpacity;
        IdleEyes.Opacity = shape.DotsOpacity;
        // The resting bar only ever shows its dots; the open pill only ever its content. During
        // a morph both are visible and cross-fading, and neither is clickable until it settles.
        PillContent.Visibility = shape.TextOpacity > 0.01 && !HoverFaceMode ? Visibility.Visible : Visibility.Collapsed;
        HoverFace.Visibility = HoverFaceMode && islandExpanded ? Visibility.Visible : Visibility.Collapsed;
        IdleEyes.Visibility = shape.DotsOpacity > 0.01 ? Visibility.Visible : Visibility.Collapsed;
        PillContent.IsHitTestVisible = final && islandExpanded && !HoverFaceMode;
        // A small, subtle scale as the content arrives. It is driven from the same interpolated
        // opacity as the content itself rather than by its own animation, so it cannot outlive
        // the morph and leave the label permanently shrunk.
        double scale = 0.92 + 0.08 * Math.Clamp(shape.TextOpacity, 0, 1);
        PillScale.ScaleX = scale; PillScale.ScaleY = scale;
    }
    private void SetContainerWidth(double width)
    {
        if (Math.Abs(Width - width) < 0.1) return;
        double centre = Left + Width / 2;
        Width = width;
        Left = centre - width / 2;
        SurfaceShift.X = (width - PillSurface.Width) / 2;
    }
    // The single source of truth for the resting appearance. Safe to call at any time,
    // including in the middle of a morph, and it is what every finished morph ends with.
    private void SettleIsland()
    {
        StopMorph();
        bool expanded = islandExpanded;
        double width = expanded ? IslandGeometry.ExpandedWidth(IslandContentWidth()) : IslandGeometry.CollapsedWidth;
        if (expanded) { SetContainerWidth(IslandGeometry.ContainerWidth(true)); FitExpandedOnScreen(width); }
        var shape = expanded ? IslandShape.Expanded(width, PillHeight()) : IslandShape.Collapsed;
        if (!expanded) SetContainerWidth(IslandGeometry.ContainerWidth(false));
        ApplyShape(shape, final: true);
        PillSurface.Cursor = AppCursors.Hand;
        IdleEyes.IsHitTestVisible = false;
        PillScale.ScaleX = 1; PillScale.ScaleY = 1;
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
            else if (morphState is not { Running: true }) ApplyShape(CurrentShape(), final: true);
            return;
        }
        ApplyIslandShape(shouldExpand, animate);
    }
    // A longer status text widens the open island, and a state change can shorten it (the sent
    // confirmation is 36 px), without re-running the entrance.
    private void RefreshIslandWidth()
    {
        if (!islandExpanded) return;
        double width = IslandGeometry.ExpandedWidth(IslandContentWidth());
        FitExpandedOnScreen(width);
        double height = PillHeight();
        if (Math.Abs(width - PillSurface.Width) < 1 && Math.Abs(height - PillSurface.Height) < 0.5)
        {
            // Same bounds, but the corner radius is still derived from the current height: a
            // status change must never be able to leave the surface boxed.
            PillSurface.CornerRadius = new CornerRadius(IslandGeometry.RadiusFor(true, PillSurface.Width, PillSurface.Height));
            return;
        }
        if (!IslandMotionAllowed || !PillSurface.IsLoaded) { SettleIsland(); return; }
        // A status swap inside the open island only changes its bounds; it runs through the same
        // interpolator as a full morph so the outline stays a capsule while it resizes.
        StartMorph(IslandShape.Expanded(width, height), IslandGeometry.WidenDuration);
    }
}