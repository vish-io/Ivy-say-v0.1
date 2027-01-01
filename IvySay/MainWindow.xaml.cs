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
using System.Globalization;

namespace IvySay;
public partial class MainWindow : Window
{
    private readonly GroqDictationProvider provider;
    private readonly SessionCoordinator session;
    private readonly CancellationTokenSource lifetime = new();
    private AudioRecorder? recorder;
    private bool recordingPaused, memorySafetyStop;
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
    private bool practiceInsert;
    // 30 Hz is enough for a real microphone level and leaves the compositor free to paint the
    // meter between samples. The meter interpolates the value at the display's own rate, so the
    // visible waveform is smooth even though the level itself is sampled coarsely.
    private readonly DispatcherTimer levelTimer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly DispatcherTimer chunkTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private IntPtr target;
    private IntPtr targetControl;
    private uint targetProcessId;
    private string? pillVisualState;
    private string shortcutLabel = "Ctrl + Win + Space";
    private bool busy => session.Busy;
    private bool hotkeyRegistered;
    private bool startupRegistrationFailed;
    private bool menuHotkeyRegistered, undoHotkeyRegistered, commandHotkeyRegistered;
    private const int commandHotkeyId = 9197;
    private ShortcutBinding commandShortcut = ShortcutBinding.CommandDefault;
    private bool commandRecording;
    private CommandSelection.Snapshot? commandSelection;
    // The bubble is a non-activating probe of the foreground field, not a background collector.
    // It is re-evaluated while the app is idle and disappears when the selection or target does.
    private SelectionBubble? selectionBubble;
    private (IntPtr Window, uint ProcessId) selectionBubbleTarget;
    private string? selectionBubbleKey, dismissedBubbleKey, pendingBubbleKey;
    private bool selectionBubbleEnabled = true;
    private bool selectionProbeRunning;
    private readonly DispatcherTimer selectionBubbleTimer = new() { Interval = TimeSpan.FromMilliseconds(450) };
    private CommandPreviewWindow? commandPreview;
    private const int menuHotkeyId = 9196, undoHotkeyId = 9198;
    // Quick undo: the last insertion this app made, so "that came out wrong" has an answer.
    private readonly UndoBuffer undoBuffer = new();
    private ShortcutBinding undoShortcut = ShortcutBinding.Default;
    // A2: the one failed recording that may still be retried. Memory only — there is no file, no
    // history entry, no diagnostic record and no crash-report attachment for this audio anywhere.
    private readonly FailedAudioStore failedAudio = new();
    // Checked often enough that expired audio is released on time, and cheap enough to run while
    // the app is idle: one field read until the ten minutes are up.
    private readonly DispatcherTimer retryExpiryTimer = new() { Interval = TimeSpan.FromSeconds(20) };
    // Set when this attempt put a recording back into the store, so cleanup cannot throw away the
    // retry it just offered.
    private bool retryOffered;
    // Set when the user stopped a retry, which keeps the audio rather than discarding it.
    private bool retryCancelled;
    // True while the pipeline is running a retry: its copy and its cleanup differ from a fresh
    // dictation.
    private bool retryAttempt;
    // Set by Discard. A retry that is still running must not hand the recording back when it
    // fails, because the user has already let it go.
    private bool retryDiscarded;
    // The vocabulary and spelling hints captured when the recording started, kept for the snapshot
    // a retry reuses.
    private string recordingHints = "";
    // What a failure offered. None is the only value that asks the caller to explain itself;
    // the others have already put their own sentence on the pill.
    private enum RetryOffer { None, Offered, TooLarge, Released }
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
    private (string Text, string Explanation, bool AllowUnsafeCopy, bool MayHaveTyped)? pendingRecovery;
    private HwndSource? source;
    private readonly DispatcherTimer idleHideTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly DispatcherTimer undoVisibilityTimer = new() { Interval = TimeSpan.FromSeconds(10) };
    // One undo at a time: a second press while the shortcut is still down must not start a
    // second backspace run against the same insertion.
    private bool undoRunning;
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
    private string? updateCheckProblem;
    internal string? LastUpdateProblem => !updater.Enabled ? updater.DisabledReason : updateCheckProblem ?? updater.LastProblem;
    private AutomaticUpdates.Staged? stagedUpdate;
    private bool updateCheckRunning, updateApplying;
    private readonly UpdateCheckSingleFlight updateChecks = new();
    private TaskCompletionSource? updatePreparation;
    private DateTime nextInstallAttemptUtc = DateTime.MinValue;
    // A check that missed because macOS/user activity changed under it is retried at once rather
    // than waiting for the next three-minute tick.
    private bool updateCheckAgain;
    private readonly DispatcherTimer updateCheckTimer = new() { Interval = TimeSpan.FromMinutes(3) };
    // Polled more often than the idle threshold, so a pause of just over fifteen seconds is enough
    // to be noticed; a 15 s poll against a 15 s gate would need thirty seconds of quiet in the
    // worst case and would read as "it still never installs".
    private readonly DispatcherTimer updateInstallTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    // Stop just before the bounded 32-minute in-memory safety ceiling.
    private const double CaptureSafetySeconds = 32 * 60 - 5;
    private readonly DispatcherTimer recordingTimer = new() { Interval = TimeSpan.FromSeconds(CaptureSafetySeconds) };
    private bool onboarding;
    public MainWindow(bool startupLaunch = false) : this(startupLaunch, false, null, null, null) { }
    internal MainWindow(bool startupLaunch, bool onboarding) : this(startupLaunch, onboarding, null, null, null) { }
    internal MainWindow(bool startupLaunch, ITranscriber? transcriber, IFormatter? formatter, ITextInserter? inserter) : this(startupLaunch, false, transcriber, formatter, inserter) { }
    private MainWindow(bool startupLaunch, bool onboarding, ITranscriber? transcriber, IFormatter? formatter, ITextInserter? inserter)
    {
        this.onboarding = onboarding;
        provider = new GroqDictationProvider();
        var router = new TranscriptionRouter(provider, new WindowsSpeechTranscriber(), LocalSpeechModels.CanHandle);
        session = new SessionCoordinator(transcriber ?? router, formatter ?? provider, inserter ?? new WindowsTextInserter());
        InitializeComponent();
        // The window and the text limits are geometry, not decoration: keeping them in
        // IslandGeometry means the XAML cannot silently disagree with the shape or the tests.
        Width = IslandGeometry.WindowWidth;
        Height = IslandGeometry.WindowHeight;
        StatusTitle.MaxWidth = IslandGeometry.StatusTitleMaxWidth;
        ProcessingDetail.MaxWidth = IslandGeometry.DetailMaxWidth;
        // The tray icon must exist before anything that can be slow or throw, and the pill
        // fallback is wired into it so a broken pill never strands the user.
        try { notificationArea = new NotificationArea(ShowSettingsFromMenu, () => Application.Current.Shutdown(), RecoverLast, ChangeMode, () => pendingRecovery != null, () => FormattingModes.Label(Preferences.Load().FormattingMode), ShowRecoveryMenu, ToggleNotes, ShowGarden, () => UndoOrCopyLast(restoreTarget: true), HasUndoOrCopy, UndoActionLabel, RetryFailedDictation, DiscardFailedDictation, HasFailedAudio); }
        catch { notificationArea = null; } // Do not hide the only UI if the tray icon cannot be created.
        double startAnchor = SystemParameters.WorkArea.Left + SystemParameters.WorkArea.Width / 2;
        try
        {
            var savedPreferences = Preferences.Load();
            // A saved anchor from a monitor that no longer exists is clamped, not honoured.
            if (savedPreferences.PillAnchorX is double saved && !double.IsNaN(saved)) startAnchor = saved;
        }
        catch { }
        PinToBottomEdge(startAnchor, SystemParameters.WorkArea);
        levelTimer.Tick += (_, _) =>
        {
            if (recorder == null || !InputMeter.IsVisible) return;
            InputMeter.Level = recorder.Level;
            // The vine grows with the real level, so a quiet room keeps a short stem.
            Bud.Level = recorder.Level;
            // The elapsed chip rides on the level tick instead of starting a second timer that
            // would eventually disagree with the audio. The meter and the Bud do their own
            // frame-rate interpolation from this value; the tick only supplies the measurement.
            string clock = ElapsedLabel();
            if (TimerText.Text != clock) TimerText.Text = clock;
            // While the room is quiet the bars still move gently: a dead meter reads as a dead app.
            if (Lively.MotionAllowed) InputMeter.Repaint();
        };
        chunkTimer.Tick += (_, _) =>
        {
            if (recorder == null || chunkSession == null || recordingPaused) return;
            if (recorder.CapturedBytes >= 100 * 32000)
            {
                chunkSession.EnableLongMode();
                int start = chunkSession.WindowStart;
                chunkSession.UpdateWindow(recorder.SnapshotFrom(start), start);
                TimerChip.ToolTip = $"Long recording · {recorder.CapturedBytes / (1024 * 1024)} MiB in memory · no audio on disk. Stops before 32 minutes for safety.";
            }
            else chunkSession.Update(recorder.SnapshotPcm());
        };
        undoVisibilityTimer.Tick += (_, _) => { undoVisibilityTimer.Stop(); UndoButton.Visibility = Visibility.Collapsed; RefreshIslandWidth(); };
        retryExpiryTimer.Tick += (_, _) => PruneFailedAudio();
        recordingTimer.Tick += async (_, _) => { recordingTimer.Stop(); if (recorder != null) { memorySafetyStop = true; await ToggleAsync(); } };
        historyCleanupTimer.Tick += (_, _) => _ = CleanupHistoryAsync();
        historyCleanupTimer.Start();
        _ = CleanupHistoryAsync();
        // Deleted notes are kept for a week, then removed, so Trash does not grow forever.
        try { Task.Run(() => NotesStore.CleanTrash(null, TimeSpan.FromDays(7))); } catch { }
        SourceInitialized += OnSourceInitialized;
        hoverTimer.Tick += (_, _) => { notificationArea?.SetPreRollActive(microphoneKeeper.PreRollActive); PollPillHover(); };
        selectionBubbleTimer.Tick += async (_, _) =>
        {
            try { await PollSelectionBubbleAsync(); }
            catch { HideSelectionBubble(); }
        };
        idleHideTimer.Tick += (_, _) =>
        {
            idleHideTimer.Stop();
            if (recorder != null || busy || MenuOpen()) return; // The menu closed/status path reschedules.
            // A pointer resting near the bar is the user looking at it. Do not pull it back down
            // from under them; the hover poll re-arms this when the pointer leaves.
            if (hoverExpanded) return;
            // Resting comes first: a finished dictation shrinks back to the bar, and only a
            // user who asked for "hide when idle" never sees it happen.
            if (islandExpanded) { HideUndoButton(); ApplyIslandShape(false, animate: true); }
            if (PillVisibilityPolicy.ShouldHide(Preferences.Load().HidePillWhenIdle, hotkeyRegistered, recorder != null, busy, SettingsOpen, notificationArea != null)) Hide();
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
            selectionBubbleTimer.Start();
            var loaded = Preferences.Load();
            selectionBubbleEnabled = loaded.ShowSelectionBubble;
            microphoneKeeper.SetPreRollEnabled(loaded.PreRollEnabled && loaded.KeepMicrophoneReady);
            if (loaded.KeepMicrophoneReady) microphoneKeeper.Start(loaded.Microphone);
            keeperTimer.Start();
            // Ten-minute retention is the only thing this timer does, and it does nothing at all
            // until a recording has failed.
            retryExpiryTimer.Start();
            PillSurface.UpdateLayout();
            // Always appear expanded for a moment on every launch, so the version and build
            // are readable. Then rest in the natural shape. Settling through the idle timer
            // instead of UpdateIslandShape matters: the latter sees an idle pill and collapses
            // on the next dispatcher turn, which is how a launch used to end up as a 48 px bud
            // before the user could read anything.
            ApplyIslandShape(true, animate: false);
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!IsVisible) return;
                // Shortcut registration happens in OnSourceInitialized; measure the settled content.
                RefreshIslandWidth();
                if (!onboarding) ScheduleIdleHide();
            }), DispatcherPriority.Loaded);
            if (updater.Enabled) { updateCheckTimer.Start(); updateInstallTimer.Start(); _ = CheckForUpdatesAsync(); }
            if (onboarding)
            {
                // First run is a conversation, not a shrinking pill. Keep the greeting readable
                // until setup finishes, and bring the Garden forward after the launch settles.
                idleHideTimer.Stop();
                Dispatcher.BeginInvoke(new Action(ShowGarden), DispatcherPriority.Background);
            }
            else if (!EngineReady()) ShowGarden();
            else if (startupRegistrationFailed) ShowPill();
            // A sign-in launch used to hide the bar, on the theory that nobody wants a new
            // window after logging in. Hiding it was removed as an option, so leaving it hidden
            // here would be the same behaviour by a different door. The bar rests collapsed at
            // the bottom of the screen instead, and StartsExpanded (above) still shows the version first.
            else ScheduleIdleHide();
        };
        Closed += (_, _) => { selectionBubbleTimer.Stop(); try { selectionBubble?.Close(); } catch (InvalidOperationException) { } commandPreview?.ForceClose(); updateCheckTimer.Stop(); updateInstallTimer.Stop(); if (stagedUpdate != null) AutomaticUpdates.DeleteStage(stagedUpdate.Directory); updater.Dispose(); levelTimer.Stop(); keeperTimer.Stop(); retryExpiryTimer.Stop(); failedAudio.Clear(); microphoneKeeper.Dispose(); notificationArea?.Dispose(); holdShortcut?.Dispose(); idleHideTimer.Stop(); undoVisibilityTimer.Stop(); StopMorph(); hoverTimer.Stop(); recordingTimer.Stop(); chunkTimer.Stop(); historyCleanupTimer.Stop(); DictationHistory.Invalidate(); lifetime.Cancel(); recordingCancellation?.Cancel(); recorder?.Dispose(); if (hotkeyRegistered && source != null) Native.UnregisterHotKey(source.Handle, hotkeyId); if (undoHotkeyRegistered && source != null) Native.UnregisterHotKey(source.Handle, undoHotkeyId); if (menuHotkeyRegistered && source != null) Native.UnregisterHotKey(source.Handle, menuHotkeyId); if (commandHotkeyRegistered && source != null) Native.UnregisterHotKey(source.Handle, commandHotkeyId); SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged; source?.RemoveHook(Hook); provider.Dispose(); lifetime.Dispose(); };
    }
    // See UpdateSchedule: the interval widens while nothing changes and retries quickly after a
    // transient failure.
    private DateTime lastUpdateCheckUtc = DateTime.UtcNow;
    private bool hasCompletedUpdateCheck;
    private int quietUpdateChecks;
    private async Task TickUpdateCheckAsync()
    {
        if (updateCheckRunning || updateApplying) return;
        var interval = UpdateSchedule.Interval(quietUpdateChecks, updateCheckAgain);
        if (!UpdateSchedule.Due(lastUpdateCheckUtc, DateTime.UtcNow, interval)) return;
        await CheckForUpdatesAsync();
    }
    // User activity resets the quiet polling backoff, not the check already underway.
    private void WakeUpdateCheck() => quietUpdateChecks = 0;
    private async Task CheckForUpdatesAsync(bool manual = false)
    {
        if (!updater.Enabled) return;
        // Never replace/delete a stage while a helper is preparing to use it.
        if (updatePreparation is { } preparing) await preparing.Task;
        if (lifetime.IsCancellationRequested) return;
        if (manual)
        {
            AutomaticUpdates.ClearFailure();
            nextInstallAttemptUtc = DateTime.MinValue;
            lastInstallProblem = null;
        }
        // A manual check shares the existing in-flight work, rather than reporting
        // "up to date" before that work has finished.
        await updateChecks.Run(CheckForUpdatesCoreAsync);
        // A background check may already have observed the pause before the
        // manual request cleared it. Retry once rather than showing stale status.
        if (manual && updater.LastProblem == AutomaticUpdates.RetryPausedProblem && !lifetime.IsCancellationRequested)
            await updateChecks.Run(CheckForUpdatesCoreAsync);
    }
    private async Task CheckForUpdatesCoreAsync()
    {
        updateCheckRunning = true;
        updateCheckAgain = false;
        updateCheckProblem = null;
        Version? previous = stagedUpdate?.Version;
        bool foundNew = false;
        try
        {
            var staged = await Task.Run(() => updater.CheckAsync(lifetime.Token, previous), lifetime.Token);
            if (lifetime.IsCancellationRequested) { if (staged != null) AutomaticUpdates.DeleteStage(staged.Directory); return; }
            if (staged != null)
            {
                // Install is gated while checking. Retain the old valid file until a
                // newer one has been fully downloaded and verified.
                var old = stagedUpdate;
                stagedUpdate = staged;
                foundNew = true;
                if (old != null && old.Directory != staged.Directory) AutomaticUpdates.DeleteStage(old.Directory);
            }
            updateCheckAgain = !updater.LastCheckSucceeded;
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            updateCheckProblem = "The update check did not complete. Try again or use the official release.";
            updateCheckAgain = true;
        }
        finally
        {
            lastUpdateCheckUtc = DateTime.UtcNow;
            hasCompletedUpdateCheck = true;
            Diagnostics.Record(updateCheckProblem == null && updater.LastCheckSucceeded ? DiagnosticKind.UpdateSucceeded : DiagnosticKind.UpdateFailed, DiagnosticStage.Update);
            quietUpdateChecks = UpdateSchedule.NextQuietCount(quietUpdateChecks, foundNew);
            updateCheckRunning = false;
        }
    }
    private async Task<bool> CheckForUpdatesFromSettingsAsync()
    {
        await CheckForUpdatesAsync(manual: true);
        return stagedUpdate != null;
    }
    private async Task<bool> DownloadUpdateFromSettingsAsync()
    {
        await CheckForUpdatesAsync(manual: true);
        return stagedUpdate != null;
    }
    private bool AnyOtherIvyWindowOpen(Window? except = null) => Application.Current.Windows.OfType<Window>().Any(w => w != this && w != except && w != selectionBubble && w.IsVisible);
    private bool CanApplyUpdate() => CanApplyUpdate(AutomaticUpdates.UserIdle());
    private bool CanApplyUpdate(bool idle) => UpdatePolicy.CanInstall(stagedUpdate != null && !updateApplying && !updateCheckRunning && DateTime.UtcNow >= nextInstallAttemptUtc && !AutomaticUpdates.HasRecentFailure(), busy, recorder != null, holdSession, shortcutCapture, pendingRecovery != null,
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
        var preparing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        updatePreparation = preparing;
        AutomaticUpdates.Helper? helper = null;
        try
        {
            helper = await updater.PrepareApplyAsync(stagedUpdate!, lifetime.Token);
            updateApplying = false;
            // A recording, window or in-app activity may have started during helper startup.
            if (!CanApplyUpdate()) { helper.Cancel(); return; }
            helper.Commit();
            stagedUpdate = null; // The updater owns this staged file after commit.
            Application.Current.Shutdown();
        }
        catch (Exception ex)
        {
            lastInstallProblem = ex is OperationCanceledException ? null : DescribeInstallProblem(ex);
            if (ex is not OperationCanceledException)
            {
                nextInstallAttemptUtc = DateTime.UtcNow.AddHours(24);
                AutomaticUpdates.RecordFailure();
            }
            helper?.Cancel(); // Keep the app and staged file; do not retry every five seconds.
        }
        finally
        {
            updateApplying = false;
            if (ReferenceEquals(updatePreparation, preparing)) updatePreparation = null;
            preparing.TrySetResult();
        }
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
        // Only a small, deliberate set is pre-assigned: the way back in when the pill is
        // unreachable (the very last resort, so it cannot be the user's to configure away), quick
        // undo, and Ask Ivy. Everything else -- dictation, notes, quick notes, tone, adding a word
        // -- is either the user's own combination or a button, because a key nobody chose is a key
        // that may collide.
        menuHotkeyRegistered = Native.RegisterHotKey(source.Handle, menuHotkeyId, RecoveryAccess.MenuModifiers, RecoveryAccess.MenuKey);
        bool preferencesReadable = Preferences.TryLoad(out var preferences);
        // Respect the saved choice on every launch, including deliberate launches after opting out.
        if (preferencesReadable) { try { StartupRegistration.Set(preferences.StartOnLogin); } catch { startupRegistrationFailed = true; } }
        else startupRegistrationFailed = true;
        undoShortcut = new ShortcutBinding(preferences.UndoShortcutKey, preferences.UndoShortcutModifiers, false);
        undoHotkeyRegistered = undoShortcut.Valid && Native.RegisterHotKey(source.Handle, undoHotkeyId, undoShortcut.Modifiers | Native.MOD_NOREPEAT, (uint)undoShortcut.Key);
        commandShortcut = new ShortcutBinding(preferences.CommandShortcutKey, preferences.CommandShortcutModifiers, false);
        commandHotkeyRegistered = commandShortcut.Valid && Native.RegisterHotKey(source.Handle, commandHotkeyId, commandShortcut.Modifiers | Native.MOD_NOREPEAT, (uint)commandShortcut.Key);
        currentShortcut = ShortcutBinding.From(preferences);
        string? error = ConfigureShortcut(currentShortcut, true);
        if (!currentShortcut.Valid)
            SetStatus("Set your shortcut", "Choose your dictation key in Settings", PillState.Problem);
        else if (error != null) SetStatus($"{SettingsView.ShortcutLabel(currentShortcut)} is taken", "Choose a different key in Settings", PillState.Problem);
        else if (startupRegistrationFailed) SetStatus("Startup blocked", "Windows blocked starting with Windows; see Settings", PillState.Problem);
        else SetStatus("Ready", shortcutLabel, PillState.Idle);
        EnsurePillReachable();
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
    }
    // The undo shortcut is registered on its own id and its own key, so the two can never
    // shadow each other. A failure here leaves the previous one working, like the dictation key.
    private string? ConfigureCommandShortcut(ShortcutBinding next)
    {
        if (source == null) return "Shortcut registration is not ready.";
        if (next == commandShortcut && commandHotkeyRegistered)
        {
            settings?.ReportRegistration(hotkeyRegistered, undoHotkeyRegistered, commandHotkeyRegistered);
            return null;
        }
        if (next.Valid && ((next.Key == currentShortcut.Key && next.Modifiers == currentShortcut.Modifiers) || next == undoShortcut)) return "Choose a different shortcut; this one is already in use.";
        if (commandHotkeyRegistered) Native.UnregisterHotKey(source.Handle, commandHotkeyId);
        if (next.Valid && !Native.RegisterHotKey(source.Handle, commandHotkeyId, next.Modifiers | Native.MOD_NOREPEAT, (uint)next.Key))
        {
            commandHotkeyRegistered = commandShortcut.Valid && Native.RegisterHotKey(source.Handle, commandHotkeyId, commandShortcut.Modifiers | Native.MOD_NOREPEAT, (uint)commandShortcut.Key);
            settings?.ReportRegistration(hotkeyRegistered, undoHotkeyRegistered, commandHotkeyRegistered);
            return "Windows could not register that shortcut. Choose another.";
        }
        commandShortcut = next; commandHotkeyRegistered = next.Valid;
        settings?.ReportRegistration(hotkeyRegistered, undoHotkeyRegistered, commandHotkeyRegistered);
        return null;
    }

    private string? ConfigureUndoShortcut(ShortcutBinding next)
    {
        if (source == null || !next.Valid) return "Choose a valid key along with any desired modifiers.";
        if (next == undoShortcut && undoHotkeyRegistered)
        {
            settings?.ReportRegistration(hotkeyRegistered, undoHotkeyRegistered, commandHotkeyRegistered);
            return null;
        }
        if (next == commandShortcut) return "This key is used by Ask Ivy. Choose another shortcut.";
        // The id is fixed, so the old registration has to go before the new one can be made under
        // it. If the new one is then refused, the old is put back rather than leaving no undo.
        if (undoHotkeyRegistered) Native.UnregisterHotKey(source.Handle, undoHotkeyId);
        if (!Native.RegisterHotKey(source.Handle, undoHotkeyId, next.Modifiers | Native.MOD_NOREPEAT, (uint)next.Key))
        {
            var previous = undoShortcut;
            undoHotkeyRegistered = previous.Valid && Native.RegisterHotKey(source.Handle, undoHotkeyId, previous.Modifiers | Native.MOD_NOREPEAT, (uint)previous.Key);
            settings?.ReportRegistration(hotkeyRegistered, undoHotkeyRegistered, commandHotkeyRegistered);
            return "Windows could not register the undo shortcut. It may already be in use; choose another.";
        }
        undoHotkeyRegistered = true;
        undoShortcut = next;
        settings?.ReportRegistration(hotkeyRegistered, undoHotkeyRegistered, commandHotkeyRegistered);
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
        if (commandShortcut.Valid && next.Key == commandShortcut.Key && next.Modifiers == commandShortcut.Modifiers) return ShortcutFailure("This key is used by Ask Ivy. Choose another shortcut.");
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
        ClearShortcutProblem();
        settings?.ReportRegistration(hotkeyRegistered, undoHotkeyRegistered, commandHotkeyRegistered);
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
            settings?.ReportRegistration(hotkeyRegistered, undoHotkeyRegistered, commandHotkeyRegistered);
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
        if (AppLaunchSignal.IsShowGarden(msg))
        {
            // A second launch of IvySay.exe is a request to bring the app back, not an error.
            handled = true;
            Dispatcher.BeginInvoke(new Action(ShowFromSecondLaunch));
            return IntPtr.Zero;
        }
        if (msg == Native.WM_HOTKEY && wParam.ToInt32() == undoHotkeyId && undoHotkeyRegistered && !shortcutCapture)
        {
            handled = true;
            UndoOrCopyLast();
            return IntPtr.Zero;
        }
        if (msg == Native.WM_HOTKEY && wParam.ToInt32() == commandHotkeyId && commandHotkeyRegistered && !shortcutCapture)
        {
            handled = true;
            if (!onboarding && !busy && (recorder == null || commandRecording))
            {
                bool starting = recorder == null;
                if (starting) commandRecording = true;
                HideSelectionBubble();
                _ = ToggleAsync(starting ? Native.CaptureForeground() : default);
            }
            return IntPtr.Zero;
        }
        if (msg == Native.WM_HOTKEY && wParam.ToInt32() == hotkeyId && !currentShortcut.Hold && !shortcutCapture && !commandRecording && onboarding && garden is { IsVisible: true } onboardingGarden)
        {
            // During the one-step first run the same shortcut is the test and the first dictation.
            // With no key yet, it points at the key field instead of raising a generic failure.
            handled = true;
            if (!EngineReady()) { onboardingGarden.Activate(); onboardingGarden.FocusKey(); }
            else if (onboardingGarden.AwaitingPractice) onboardingGarden.RequestPracticeDictation();
            return IntPtr.Zero;
        }
        if (msg == Native.WM_HOTKEY && wParam.ToInt32() == hotkeyId && !currentShortcut.Hold && !shortcutCapture && !commandRecording) { handled = true; var captured = recorder == null && !busy ? Native.CaptureForeground() : default; _ = ToggleAsync(captured); }
        return IntPtr.Zero;
    }
    private async void HoldPressed((IntPtr Window, uint ProcessId) captured)
    {
        if (shortcutCapture || busy || recorder != null || holdSession || commandRecording) return;
        if (onboarding && garden is { IsVisible: true } onboardingGarden)
        {
            // The shortcut test is the first real dictation. Bring the receiver forward, then let
            // the normal hold path start and stop the recording into it.
            if (!EngineReady()) { onboardingGarden.Activate(); onboardingGarden.FocusKey(); return; }
            if (!onboardingGarden.AwaitingPractice) return;
            onboardingGarden.Activate();
            onboardingGarden.FocusPractice();
            noteInsertTarget = onboardingGarden.InsertPracticeText;
            practiceInsert = true;
        }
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
        // A new dictation clears the undo buffer and can take focus while the previous undo is
        // still checking or removing text. The older undo branch blocked that race; keep it here
        // so the two operations can never edit the same field at once.
        if (undoRunning || busy) return;
        idleHideTimer.Stop();
        if (recorder == null)
        {
            HideUndoButton();
            undoBuffer.Clear();
            LearningFeedback.Cancel("Learning check stopped because a new dictation started.");
            learningGeneration++; // A new dictation invalidates any pending edit observation.
            if (!EngineReady()) { Diagnostics.Record(DiagnosticKind.DictationFailed, DiagnosticStage.Setup, categoryOverride: DiagnosticError.MissingKey); commandRecording = false; noteInsertTarget = null; practiceInsert = false; ShowPill(); ShowGarden(); garden?.FocusKey(); return; }
            if (!session.TryBegin()) { commandRecording = false; noteInsertTarget = null; practiceInsert = false; return; }
            // RT-05/RT-06: a new recording replaces whatever was waiting to be retried, and it is
            // released only once this dictation is really starting. A press that only opens the
            // key prompt, or one that arrives while another session runs, must not throw the
            // recording away: no recording started, so nothing replaced it.
            failedAudio.Clear();
            retryDiscarded = false;
            RefreshRetryAffordances();
            diagnosticDictationTimer = Stopwatch.StartNew();
            string startStage = "Setup";
            try
            {
                var settingsSnapshot = Preferences.Load();
                if (settingsSnapshot.LearnCorrections || settingsSnapshot.LearnAppStyles) LearningFeedback.Finish("No learning check has completed for the current dictation yet.");
                target = captured.Window;
                targetProcessId = captured.ProcessId;
                if (target == IntPtr.Zero || target == source?.Handle) throw new InvalidOperationException("Focus the app where you want to type first.");
                targetControl = Native.FocusedControl(target);
                if (commandRecording)
                {
                    if (Native.AssessTarget(target).risky) throw new InvalidOperationException("Ask Ivy is not available in terminals or consoles.");
                    // The bubble probe uses the same single-flight UIA gate. Let it finish rather
                    // than turning a harmless timing overlap into "can't read this field".
                    await WaitForSelectionProbeAsync();
                    commandSelection = await CorrectionReader.TryAsync(() => CommandSelection.Capture(target, targetProcessId)).WaitAsync(TimeSpan.FromSeconds(2), lifetime.Token);
                    if (commandSelection == null) throw new InvalidOperationException("Can't read this field's selection. Select text in a supported non-password field.");
                    if (Native.GetForegroundWindow() != target || Native.FocusedControl(target) != targetControl) throw new InvalidOperationException("Focus changed before Ask Ivy started.");
                }
                // Record the user's target before showing the non-activating pill.
                ShowPill();
                settingsTargetElement = null;
                // Settings is a page of the Garden now, so the window to compare against is the
                // Garden's. The rule is unchanged: inside Settings, only a real editable field
                // takes dictation, and the API-key field never does.
                if (garden is { IsShowingSettings: true } && settings is { } settingsPage && new WindowInteropHelper(garden).Handle == target)
                {
                    // Win32 exposes only WPF's top-level HWND, not which WPF control has focus.
                    // Do not dictate into buttons or secret-key fields, and remember the exact editor.
                    if (Keyboard.FocusedElement is not TextBoxBase editor || !editor.IsEnabled || editor.IsReadOnly || settingsPage.IsSecretEditor(editor))
                        throw new InvalidOperationException("Click an editable text box before starting dictation. The API key field cannot be used for dictation.");
                    settingsTargetElement = editor;
                }
                if (garden is { IsActive: true } && new WindowInteropHelper(garden).Handle == target && Keyboard.FocusedElement is PasswordBox)
                    throw new InvalidOperationException("The API key field cannot be used for dictation. Click the practice box first.");
                if (!commandRecording && noteInsertTarget == null && garden is { IsPracticeFocused: true } practiceGarden && new WindowInteropHelper(practiceGarden).Handle == target)
                {
                    noteInsertTarget = practiceGarden.InsertPracticeText;
                    practiceInsert = true;
                }
                if (!commandRecording && notesWindow is { IsVisible: true } && noteInsertTarget == null)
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
                if (commandRecording && !KeyStore.Exists)
                    throw new InvalidOperationException("Ask Ivy needs a Groq key. Add one in Settings.");
                if (commandRecording && !TranscriptionModes.AllowsCloud(settingsSnapshot.TranscriptionMode))
                    throw new InvalidOperationException("Ask Ivy needs the cloud. Choose Auto or Cloud in Settings.");
                string keySnapshot = KeyStore.Exists ? KeyStore.Load() : "";
                recordingKey = keySnapshot;
                var personal = ((settingsSnapshot.UsePersonalization || settingsSnapshot.UseSnippets || settingsSnapshot.LearnCorrections || settingsSnapshot.LearnAppStyles)) ? PersonalizationStore.Load() : new PersonalizationData();
                string vocabulary = string.Join("\n", new[] { settingsSnapshot.UsePersonalization ? personal.Vocabulary : "", settingsSnapshot.LearnCorrections ? personal.LearnedWords : "" }.Where(x => x.Length > 0));
                string hints = vocabulary.Length > 0 ? PersonalizationRules.BuildPrompt(vocabulary, settingsSnapshot.SpellingHints) : settingsSnapshot.SpellingHints;
                recordingPreferences = settingsSnapshot;
                // The hints are part of the snapshot a retry reuses, so they are captured now,
                // while the recording exists, rather than re-derived from later settings.
                recordingHints = hints;
                // History shows which app the text went into, so resolve the name whenever any of
                // the three features that can read it is on.
                // Ask Ivy's per-app style does not depend on the dictation formatter being on, so
                // this lookup is now driven by each feature that actually consumes the name.
                bool needsAppName = settingsSnapshot.LearnAppStyles || settingsSnapshot.HistoryEnabled
                    || settingsSnapshot.UseAppContext;
                recordingAppName = needsAppName && captured.ProcessId != 0
                    ? Task.Run(() => Native.ResolveProcessName(captured)) : null;
                recordingPersonal = personal;
                IntPtr contextControl = targetControl;
                recordingNearby = settingsSnapshot.UseNearbyText && settingsTargetElement == null && captured.ProcessId != 0 && targetControl != IntPtr.Zero
                    ? CorrectionReader.TryAsync(() => NearbyContextReader.Read(captured, contextControl)) : null;
                recordingHistoryGeneration = DictationHistory.Generation;
                recordingHistoryTarget = settingsSnapshot.HistoryEnabled && settingsTargetElement == null && captured.ProcessId != 0 && contextControl != IntPtr.Zero
                    ? HistoryFieldSafety.TryAsync(() => HistoryFieldSafety.Capture(captured, contextControl)) : null;
                recordingCancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                chunkSession = new ChunkedTranscription(Preferences.TranscribeAfterSeconds, TranscriptionSetup.CompressionFor(settingsSnapshot, settingsSnapshot.CompressionKbps), hints,
                    (audio, opus, prompt, token) => session.TranscribeAsync(audio, opus, keySnapshot, settingsSnapshot.Language, prompt, token), recordingCancellation.Token);
                startStage = "Microphone";
                // Borrow the handle the keeper already holds. Opening a second handle on the
                // same input is what made the first press fail every time: WinMM does not
                // release a stopped device synchronously, so the new open raced the old one.
                recorder = new AudioRecorder(settingsSnapshot.Microphone, settingsSnapshot.KeepMicrophoneReady ? microphoneKeeper : null);
                SetStatus("Getting your mic…", "Wait for Listening before speaking", PillState.Working);
                await recorder.StartAsync(lifetime.Token);
                Diagnostics.Record(recorder.SelectionFellBack ? DiagnosticKind.MicrophoneFallback : DiagnosticKind.MicrophoneOpened, DiagnosticStage.Microphone);
                recordingPaused = false;
                memorySafetyStop = false;
                PauseGlyph.Text = "Ⅱ";
                PauseButton.ToolTip = "Pause recording";
                System.Windows.Automation.AutomationProperties.SetName(PauseButton, "Pause recording");
                recordingTimer.Interval = TimeSpan.FromSeconds(CaptureSafetySeconds);
                TimerChip.ToolTip = "Up to 32 minutes in memory; audio is not saved to disk.";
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
                string listeningDetail = commandRecording ? "Say what you want; press the Ask Ivy shortcut again to finish" : currentShortcut.Hold ? "Release your shortcut to finish" : "Press shortcut again to finish";
                if (recorder?.SelectionFellBack == true) listeningDetail = recorder.SelectionDetail;
                SetStatus("Listening…",
                    !commandRecording && notesWindow is { IsVisible: true } ? "Goes into your open note" : listeningDetail,
                    PillState.Listening);
                // The chime is played through the speakers while the microphone is open, so a
                // user who stops on the chime records the chime. Mark the window and let the
                // stop path explain it instead of pretending the microphone failed.
                listeningStartedAt = Stopwatch.StartNew();
                StatusSounds.PlayStart(settingsSnapshot.StatusSounds);
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
            catch (Exception ex) { if (startStage == "Microphone") Diagnostics.Record(DiagnosticKind.MicrophoneFailed, DiagnosticStage.Microphone, ex); Diagnostics.Record(DiagnosticKind.DictationFailed, startStage == "Microphone" ? DiagnosticStage.Microphone : DiagnosticStage.Setup, ex); recordingCancellation?.Cancel(); recordingCancellation?.Dispose(); recordingCancellation = null; chunkSession = null; recordingPreferences = null; recordingPersonal = null; recordingKey = null; recordingAppName = null; recordingNearby = null; recordingHistoryTarget = null; settingsTargetElement = null; recorder?.Dispose(); recorder = null; ShowPill(); ShowError(ex, startStage); }
            finally { session.Prepared(recorder != null); if (recorder == null) { noteInsertTarget = null; practiceInsert = false; commandRecording = false; commandSelection = null; ScheduleIdleHide(); ResumeMicrophoneKeeper(); } }
            return;
        }
        recordingTimer.Stop();
        chunkTimer.Stop();
        recordingPaused = false;
        session.BeginProcessing();
        var current = recorder;
        recorder = null;
        // The stop-and-process half is a method of its own so a retry runs exactly the same
        // pipeline over audio that was captured earlier, with the settings captured with it.
        await ProcessDictationAsync(current, null, retried: false);
    }

    // The preview owns the decision; this method only keeps the window and the session in step.
    // The same selection snapshot is used for retries and for the final insertion check, so a
    // "try again" cannot quietly drift onto a different piece of text.
    private async Task<CommandAcceptResult> ReviewCommandAsync(CommandSelection.Snapshot selection, string initial,
        string instruction, string? appName, bool pressEnter, string key, string? appStyle, CancellationToken token)
    {
        var preview = new CommandPreviewWindow(
            selection.Text,
            initial,
            instruction,
            appName,
            pressEnter,
            async next =>
            {
                bool needsSearch = CommandInstruction.NeedsWebSearch(next, selection.Text.Length > 0);
                return await provider.RunCommandAsync(next, selection.Text, needsSearch, key, token, appName, appStyle);
            },
            text => InsertCommandResultAsync(selection, text, pressEnter, token), PillSurface);
        commandPreview = preview;
        preview.Closed += (_, _) => { if (ReferenceEquals(commandPreview, preview)) commandPreview = null; };
        try
        {
            preview.Show();
            using var registration = token.Register(() =>
            {
                try { Dispatcher.BeginInvoke(new Action(preview.ForceClose)); }
                catch (InvalidOperationException) { /* The dispatcher is already shutting down. */ }
            });
            await preview.Completion;
            return new CommandAcceptResult(preview.Accepted, preview.AcceptanceMessage,
                preview.KeepForRecovery && !preview.Discarded);
        }
        finally
        {
            if (ReferenceEquals(commandPreview, preview)) commandPreview = null;
            if (preview.IsVisible) preview.ForceClose();
        }
    }

    // Accept is the only place that types an Ask Ivy result. It restores the original target,
    // re-reads the exact selection, and then uses the same inserter and safety checks as dictation.
    private async Task<CommandAcceptResult> InsertCommandResultAsync(CommandSelection.Snapshot selection, string text,
        bool pressEnter, CancellationToken token)
    {
        if (InsertionGuard.HasUnsafeCharacters(text))
            return new(false, "That result contains characters Ivy Say will not type. Try another version.", true);
        if (target == IntPtr.Zero)
            return new(false, "The original text field is no longer available. Discard and start again.", true);
        if (settingsTargetElement != null)
            return new(false, "Ivy Say does not rewrite text inside its own Settings. Edit the field directly.", true);
        Native.ActivateWindow(target, targetControl);
        for (int attempt = 0; attempt < 12 && Native.GetForegroundWindow() != target; attempt++)
            await Task.Delay(40, token);
        if (Native.GetForegroundWindow() != target)
            return new(false, "Click the original text field, then press Accept again.", true);
        // Hide() hands the foreground back asynchronously. Now that the window is really in front,
        // run the attach-and-focus path once more so SetFocus lands on the original field rather
        // than succeeding only against the browser frame.
        Native.ActivateWindow(target, targetControl);
        try { await Task.Delay(80, token); } catch (OperationCanceledException) { return new(false, "Accept was cancelled.", true); }
        // Browsers can take a moment to put focus back on the editable element after the preview
        // hides. Give the focused control time to settle before asking UIA to verify the selection.
        for (int attempt = 0; attempt < 10 && Native.FocusedControl(target) != targetControl; attempt++)
            await Task.Delay(30, token);
        if (Native.FocusedControl(target) != targetControl)
        {
            CommandSelection.Focus(selection);
            await Task.Delay(40, token);
        }
        // Verify the UIA element, text and range, not the Win32 focus handle alone. Chromium
        // exposes the editable element through UIA while the focused HWND can be its renderer
        // frame or even a different child handle; requiring the old handle made every Accept fail
        // in the browser even though the same selection was still there.
        bool verified = false;
        for (int attempt = 0; attempt < 8 && !verified; attempt++)
        {
            verified = await CorrectionReader.TryAsync(() =>
                CommandSelection.Verify(target, targetProcessId, selection) ? new object() : null)
                .WaitAsync(TimeSpan.FromSeconds(1), token) != null;
            if (!verified) await Task.Delay(50, token);
        }
        if (!verified || Native.AssessTarget(target).risky)
            return new(false, "The original field or selection changed. Nothing was inserted; try again or discard.", true);
        // Use the handle focus is actually on for the insertion-time guard. The UIA check above
        // proves the same editable element and the same selection are still there; the old HWND
        // may legitimately differ in a browser.
        IntPtr insertionControl = Native.FocusedControl(target);
        try
        {
            session.Insert(text, target, insertionControl, validate: ValidateSettingsTarget);
        }
        catch (Exception)
        {
            // Input may have reached the target before a focus check failed. Closing the preview
            // is safer than offering a second Accept that could type the result twice.
            return new(true, "Insertion could not be confirmed. Check the target; some text may already be present.");
        }
        if (!pressEnter) return new(true, null);
        try
        {
            if (Native.GetForegroundWindow() != target || Native.AssessTarget(target).risky ||
                (insertionControl != IntPtr.Zero && Native.FocusedControl(target) != insertionControl))
                return new(true, "The text was inserted, but focus changed before Enter; Enter was not sent.");
            ValidateSettingsTarget();
            Native.SendKey(0x0D);
            return new(true, null);
        }
        catch
        {
            return new(true, "The text was inserted, but Enter could not be sent.");
        }
    }

    // The probe is intentionally idle-only and single-flight. UIA belongs to another process and
    // can block; no timer tick is allowed to pile up behind a slow provider.
    private async Task PollSelectionBubbleAsync()
    {
        if (selectionProbeRunning || lifetime.IsCancellationRequested) return;
        if (onboarding || busy || recorder != null || commandRecording || holdSession || shortcutCapture || MenuOpen() || SettingsOpen)
        { HideSelectionBubble(); return; }
        if (!selectionBubbleEnabled) { HideSelectionBubble(); return; }
        // A bubble that appears while the pointer is still dragging a selection would sit under
        // the pointer and interrupt the gesture. Wait for the button to come up.
        if (Native.KeyHeld(0x01) || Native.KeyHeld(0x02)) { HideSelectionBubble(); return; }
        var foreground = Native.CaptureForeground();
        if (foreground.Window == IntPtr.Zero || foreground.ProcessId == (uint)Environment.ProcessId)
        { HideSelectionBubble(); return; }
        try
        {
            if (Native.AssessTarget(foreground.Window).risky) { HideSelectionBubble(); return; }
        }
        catch { HideSelectionBubble(); return; }
        selectionProbeRunning = true;
        try
        {
            var peek = await CorrectionReader.TryAsync(() => CommandSelection.Peek(foreground.Window, foreground.ProcessId))
                .WaitAsync(TimeSpan.FromMilliseconds(900), lifetime.Token);
            if (lifetime.IsCancellationRequested) { HideSelectionBubble(); return; }
            if (peek == null) { dismissedBubbleKey = null; pendingBubbleKey = null; HideSelectionBubble(); return; }
            string key = BubbleKey(foreground, peek);
            if (key == dismissedBubbleKey || busy || recorder != null || commandRecording || shortcutCapture || SettingsOpen ||
                Native.GetForegroundWindow() != foreground.Window)
            { HideSelectionBubble(); return; }
            // Two consecutive identical reads before the first show. A selection still being
            // dragged or extended with the keyboard is not a decision yet.
            if (selectionBubble?.IsVisible != true && key != pendingBubbleKey)
            { pendingBubbleKey = key; HideSelectionBubble(); return; }
            ShowSelectionBubble(peek, foreground);
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch { HideSelectionBubble(); }
        finally { selectionProbeRunning = false; }
    }

    private async Task WaitForSelectionProbeAsync()
    {
        for (int i = 0; i < 60 && selectionProbeRunning && !lifetime.IsCancellationRequested; i++)
            await Task.Delay(15);
    }

    private static string BubbleKey((IntPtr Window, uint ProcessId) foreground, CommandSelection.SelectionPreview selection)
    {
        // Do not retain the selection itself just to remember a dismissal. A hash plus the
        // bounds is enough to tell one selection from the next.
        string hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(selection.Text)));
        return foreground.Window.ToInt64().ToString("X") + "|" + hash + "|" +
            (int)selection.Left + "," + (int)selection.Top + "," + (int)selection.Right + "," + (int)selection.Bottom;
    }

    private void ShowSelectionBubble(CommandSelection.SelectionPreview selection, (IntPtr Window, uint ProcessId) foreground)
    {
        selectionBubbleTarget = foreground;
        selectionBubbleKey = BubbleKey(foreground, selection);
        pendingBubbleKey = selectionBubbleKey;
        if (selectionBubble == null)
        {
            selectionBubble = new SelectionBubble(StartCommandFromBubble, DismissSelectionBubble);
            selectionBubble.Closed += (_, _) => selectionBubble = null;
        }
        selectionBubble.ShowAt(selection, commandHotkeyRegistered ? SettingsView.ShortcutLabel(commandShortcut) : "Click to use");
    }

    private void DismissSelectionBubble()
    {
        // The key is captured before Hide clears it, so the same selection stays quiet until the
        // user selects something else (or clears the selection and starts again).
        dismissedBubbleKey = selectionBubbleKey;
        HideSelectionBubble();
    }

    private void HideSelectionBubble()
    {
        selectionBubble?.Hide();
        selectionBubbleTarget = default;
        selectionBubbleKey = null;
    }

    private async void StartCommandFromBubble()
    {
        var captured = selectionBubbleTarget;
        HideSelectionBubble();
        selectionBubbleTimer.Stop();
        try
        {
            await WaitForSelectionProbeAsync();
            HideSelectionBubble();
            if (captured.Window == IntPtr.Zero || lifetime.IsCancellationRequested || onboarding || busy || recorder != null || commandRecording || shortcutCapture || MenuOpen() || SettingsOpen) return;
            commandRecording = true;
            try { await ToggleAsync(captured); }
            catch { commandRecording = false; }
        }
        finally
        {
            // Starting from the bubble must not disable the bubble for the rest of the session,
            // whatever the start attempt did.
            if (!lifetime.IsCancellationRequested) selectionBubbleTimer.Start();
        }
    }

    // Stops and processes one dictation. `current` is the recorder holding the words; `savedWav`
    // is the memory-only recording a retry re-sends instead of capturing again. Everything else
    // comes from the fields the caller restored: target, snapshot, key, cancellation, chunks.
    private async Task ProcessDictationAsync(AudioRecorder? current, byte[]? savedWav, bool retried, bool savedPreRollUsed = false)
    {
        // Stop-to-insertion is measured from the moment processing starts. A retry starts a new
        // measurement rather than inheriting the original attempt's wait.
        var stopToInsertion = Stopwatch.StartNew();
        // A new attempt starts with no offer of its own: whatever happens below decides.
        retryOffered = false;
        retryCancelled = false;
        byte[]? capturedAudio = savedWav; // null until the recorder hands the audio over
        bool preRollUsed = retried ? savedPreRollUsed : current?.PreRollUsed == true;
        string? recoverableText = null;
        string? formattingError = null;
        // Always false now: there is no "no checks" level left to grant this. The variable
        // stays because it is what makes direct streaming impossible, which is the point.
        bool allowUnsafeCopy = false;
        string stage = "Microphone";
        CancellationToken sessionToken = recordingCancellation!.Token;
        try
        {
            SetStatus("One moment…", memorySafetyStop ? "Memory safety stop reached; transcribing your voice" : "Transcribing your voice", PillState.Working);
            var nearbyTarget = Native.CaptureForeground();
            var nearbyControl = targetControl;
            var capturedNearby = recordingNearby is { IsCompletedSuccessfully: true } ? recordingNearby.Result : null;
            Task<string?>? verifiedNearby = capturedNearby != null && nearbyTarget.Window == target
                ? CorrectionReader.TryAsync(() => NearbyContextReader.Verify(nearbyTarget, nearbyControl, capturedNearby)) : null;
            byte[] wav;
            double recordingMs = listeningStartedAt?.Elapsed.TotalMilliseconds ?? 0;
            // A retry already holds the audio in memory: the recorder stopped when the user
            // finished speaking, so nothing is captured a second time.
            if (savedWav != null) wav = savedWav;
            else
            {
                try { wav = await current!.StopAsync(); }
                catch (InvalidOperationException ex) when (ex.Message == "Recording was too short. Please try again.")
                {
                    // "Too short" is almost never a microphone fault. Say what actually happened,
                    // using the real elapsed time and captured size.
                    var advice = ShortRecordingGuide.Explain(recordingMs, current!.NewCapturedBytes);
                    Diagnostics.Record(DiagnosticKind.DictationFailed, DiagnosticStage.Microphone, ex, durationMs: diagnosticDictationTimer?.ElapsedMilliseconds, categoryOverride: DiagnosticError.NoSpeech);
                    SetStatus("Didn't catch that", advice.Explanation, PillState.Problem);
                    QueuePreRollOffer();
                    return;
                }
            }
            // From here the capture has succeeded, which is the precondition for keeping it (RT-02).
            capturedAudio = wav;
            bool limitReached = current?.LimitReached == true;
            // Audio is 16 kHz, mono, 16-bit PCM with a 44-byte WAV header.
            TimeSpan recordingDuration = TimeSpan.FromSeconds((wav.Length - 44) / 32000d);
            var preferences = recordingPreferences!;
            var personal = recordingPersonal!;
            string formatterVocabulary = string.Join("\n", new[] { preferences.UsePersonalization ? personal.Vocabulary : "", preferences.LearnCorrections ? personal.LearnedWords : "" }.Where(x => x.Length > 0));
            string key = recordingKey!;
            stage = "Transcription";
            var transcriptionTimer = Stopwatch.StartNew();
            if (wav.Length - 44 >= 100 * 32000)
            {
                chunkSession!.EnableLongMode();
                int start = chunkSession.WindowStart;
                chunkSession.UpdateWindow(wav[(44 + start)..], start);
            }
            else chunkSession!.Update(wav[44..]);
            string raw = await chunkSession!.FinishAsync(wav);
            if (chunkSession.NeedsReview || limitReached)
            {
                SaveRecovery(raw, limitReached
                    ? "The recording reached its memory limit and may be cut off. Nothing was inserted. Review the marked sections before copying."
                    : "Some audio segments could not be joined confidently or transcribed. Nothing was inserted. Review the marked sections before copying.", false);
                return;
            }
            if (chunkSession.UsedFullRecordingFallback) { Diagnostics.Record(DiagnosticKind.TranscriptionFallback, DiagnosticStage.Transcription); SetStatus("Heard you", "Full recording retry used", PillState.Working); }
            else if (session.LastEngine == TranscriptionEngine.WindowsSpeech) SetStatus("Heard you", "Offline speech", PillState.Working);
            transcriptionTimer.Stop();
            // Formatting follows the engine that actually answered. If Windows Speech answered
            // because the cloud was unreachable, keep the rest of the dictation local instead of
            // waiting for a second request that will fail too.
            bool cloudFormatting = key.Length > 0
                && TranscriptionModes.AllowsCloud(preferences.TranscriptionMode)
                && session.LastEngine == TranscriptionEngine.Cloud;
            Diagnostics.Record(DiagnosticKind.TranscriptionComplete, DiagnosticStage.Transcription, durationMs: (long)transcriptionTimer.Elapsed.TotalMilliseconds,
                model: session.LastEngine == TranscriptionEngine.WindowsSpeech ? DiagnosticModel.WindowsSpeech : DiagnosticModel.Unknown);
            TimeSpan? formattingTime = null;
            TimeSpan? firstDeltaTime = null;
            string? polishedText = null;
            if (raw.Length == 0) { Diagnostics.Record(DiagnosticKind.DictationFailed, DiagnosticStage.Transcription, durationMs: diagnosticDictationTimer?.ElapsedMilliseconds, categoryOverride: DiagnosticError.NoSpeech); SetStatus("Didn't catch that", "Try speaking a little louder", PillState.Problem); return; }
            if (commandRecording)
            {
                var command = CommandInstruction.Parse(raw);
                var selection = commandSelection ?? throw new InvalidOperationException("The original selection is unavailable.");
                if (InsertionGuard.HasUnsafeCharacters(command.Instruction))
                {
                    recoverableText = null;
                    SetStatus("Not sent", "That instruction contains characters Ivy Say will not send", PillState.Problem);
                    return;
                }
                if (command.Instruction.Length > 4000)
                {
                    recoverableText = null;
                    SetStatus("Too long", "Use a shorter instruction", PillState.Problem);
                    return;
                }
                if (command.Instruction.Length == 0)
                {
                    // The one wordless gesture: "press enter" is still an explicit user request.
                    // It does not get a rewrite preview because there is no rewrite.
                    await ShortcutReleaseWait.WaitAsync(() => Native.ShortcutHeld(commandShortcut, null), () => SetStatus("Let go of the keys…", "Waiting to send Enter", PillState.Working), TimeSpan.FromSeconds(10), sessionToken);
                    bool enterTarget = await CorrectionReader.TryAsync(() => CommandSelection.Verify(target, targetProcessId, selection) ? new object() : null).WaitAsync(TimeSpan.FromSeconds(2), sessionToken) != null;
                    if (!enterTarget || Native.GetForegroundWindow() != target || Native.FocusedControl(target) != targetControl || Native.AssessTarget(target).risky)
                    { SetStatus("Not sent", "The target or selection changed", PillState.Problem); return; }
                    if (!command.PressEnter)
                    {
                        SetStatus("Didn't catch that", "Try saying what you want changed", PillState.Problem);
                        return;
                    }
                    ValidateSettingsTarget();
                    Native.SendKey(0x0D);
                    Diagnostics.Record(DiagnosticKind.DictationSucceeded, DiagnosticStage.Insertion, durationMs: diagnosticDictationTimer?.ElapsedMilliseconds);
                    LocalActivation.Observe(keyReady: true, dictationSucceeded: true);
                    SetStatus("Done", "Enter sent", PillState.Done);
                    return;
                }
                SetStatus("Working…", "Asking Ivy", PillState.Working);
                string? appName = null;
                if (recordingAppName != null)
                {
                    try { appName = await recordingAppName.WaitAsync(TimeSpan.FromSeconds(1), sessionToken); }
                    catch (Exception) { /* The app name is optional context, never a reason to fail. */ }
                }
                string? appStyle = (recordingPreferences ?? preferences).LearnAppStyles
                    ? AppStyleProfiles.CommandHint(recordingPersonal?.AppStyles ?? new List<AppStyleProfile>(), appName)
                    : null;
                bool search = CommandInstruction.NeedsWebSearch(command.Instruction, selection.Text.Length > 0);
                string output = await provider.RunCommandAsync(command.Instruction, selection.Text, search, key, sessionToken, appName, appStyle);
                if (string.IsNullOrWhiteSpace(output)) throw new InvalidOperationException("Ask Ivy returned an empty result.");
                if (InsertionGuard.HasUnsafeCharacters(output))
                {
                    recoverableText = null;
                    SetStatus("Not inserted", "Ask Ivy returned characters Ivy Say will not type", PillState.Problem);
                    return;
                }
                recoverableText = output;
                await ShortcutReleaseWait.WaitAsync(() => Native.ShortcutHeld(commandShortcut, null), () => SetStatus("Let go of the keys…", "Waiting for you to review", PillState.Working), TimeSpan.FromSeconds(10), sessionToken);
                SetStatus("Review the change", "Nothing is inserted until you accept", PillState.Working);
                CommandAcceptResult reviewed = await ReviewCommandAsync(selection, output, command.Instruction, appName, command.PressEnter, key, appStyle, sessionToken);
                if (!reviewed.Inserted)
                {
                    // A failed Accept is not a Discard: keep the candidate available through
                    // Recover last dictation. Only the user's explicit Discard drops it.
                    if (!reviewed.KeepForRecovery) recoverableText = null;
                    if (reviewed.KeepForRecovery)
                        SetStatus("Not inserted", reviewed.Message ?? "The change could not be inserted", PillState.Problem);
                    else
                        SetStatus("Discarded", "Nothing was inserted", PillState.Idle);
                    return;
                }
                recoverableText = null;
                Diagnostics.Record(DiagnosticKind.DictationSucceeded, DiagnosticStage.Insertion, durationMs: diagnosticDictationTimer?.ElapsedMilliseconds);
                LocalActivation.Observe(keyReady: true, dictationSucceeded: true);
                if (string.IsNullOrWhiteSpace(reviewed.Message)) SetStatus("Done", "Ask Ivy complete", PillState.Done);
                else SetStatus("Inserted with a warning", reviewed.Message, PillState.Problem);
                return;
            }
            // Layer I: explicit spoken formatting controls, only at the start or end.
            // Spoken layout words ("bullet point", "new line") used to be gated on the voice-commands
            // switch that opened YouTube and ran shell commands. That feature is gone; this is not.
            // Detect local inline controls before the legacy edge-command parser can strip them.
            // Snippets take precedence below; they are always inserted exactly as saved.
            var inlineFormatting = SpokenFormatting.Apply(raw);
            var spokenCommand = inlineFormatting.Applied ? null : SpeechCommands.Parse(raw);
            string commandSource = spokenCommand?.Remainder ?? raw;
            // A spoken retraction is interpreted here, not left to the model: the revoked text is
            // passed explicitly so the formatter is told what to remove, instead of being asked to
            // work it out from a long transcript. This is the edit it most often gets wrong.
            var retraction = RetractionGuard.Find(commandSource);
            // Layer B: conservative deterministic cleanup. Never rewrites ordinary words.
            var cleaned = SpeechCleanup.Apply(commandSource, preferences.CleanHesitations);
            if (preferences.CleanHesitations && cleaned.RemovedHesitations > 0 && SpeechCleanup.IsEmpty(cleaned.Text))
            {
                Diagnostics.Record(DiagnosticKind.DictationFailed, DiagnosticStage.Formatting, durationMs: diagnosticDictationTimer?.ElapsedMilliseconds);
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
            bool smartEnabled = !localFormatting && !isSnippet && cloudFormatting && preferences.SmartSnippets && names.Count > 0 && string.Join("\n", names.Select(x => x.Key)) == personal.ApprovedSnippetNames;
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
            stage = "Formatting";
            bool structured = System.Text.RegularExpressions.Regex.IsMatch(raw, @"^\s*(code|bullet|bullets)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
            if (isSnippet || localFormatting || preferences.FormattingMode == "structured") structured = true; // Preserve the exact saved expansion.
            string? nearby = preferences.UseNearbyText && verifiedNearby is { IsCompletedSuccessfully: true } && Native.GetForegroundWindow() == target && Native.FocusedControl(target) == targetControl ? verifiedNearby.Result : null;
            string? sharedNearby = NearbyContext.ForSharing(preferences.UseNearbyText, preferences.ShareNearbyText, nearby);
            bool guardedQuestion = DictationGuard.RequiresGuard(corrected);
            bool directComplete = false;
            var formatterChoice = FormatterSelection.Select(raw, preferences.SmartFormatterRouting, preferences.FormatterWordThreshold);
            string formattingModel = formatterChoice.Model;
            bool usedFallback = false;
            FirstWordTimer? firstWordTimer = null;
            string? editSummary = null;
            if (cloudFormatting && preferences.EditBasedFormatting && !isSnippet && !localFormatting && smartSnippets == null)
            {
                SetStatus("Tidying…", "Not inserted yet", PillState.Working);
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
                        () => { usedFallback = true; Diagnostics.Record(DiagnosticKind.FormattingFallback, DiagnosticStage.Formatting); },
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
                    Diagnostics.Record(DiagnosticKind.FormattingFailed, DiagnosticStage.Formatting, ex);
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
            if (cloudFormatting && !isSnippet && !localFormatting && !preferences.EditBasedFormatting)
            {
                SetStatus("Tidying…", "Not inserted yet", PillState.Working);
                // Atomic commit is a safety invariant, not a user preference. Never expose generated text
                // to the target until the complete transcription/formatting result is ready.
                bool direct = AtomicCommitPolicy.StreamDirect && noteInsertTarget == null && !Native.AssessTarget(target).risky && spokenCommand == null && !smartEnabled && NearbyContext.CanStreamDirect(preferences.StreamDirect, allowUnsafeCopy, guardedQuestion, sharedNearby);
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
                        string preview = DraftPreview.Tail(streamed.ToString());
                        SetStatus(direct ? "Typing…" : smartEnabled || guardedQuestion ? "Tidying…" : "Preview · not inserted",
                            smartEnabled ? "Checking snippets" : guardedQuestion ? "Checking your dictation" : preview, PillState.Working);
                        if (direct)
                        {
                            await directBuffer.AppendAsync(fragment);
                        }
                    },
                    () =>
                    {
                        usedFallback = true;
                        Diagnostics.Record(DiagnosticKind.FormattingFallback, DiagnosticStage.Formatting);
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
                        Diagnostics.Record(DiagnosticKind.DictationFailed, DiagnosticStage.Insertion, ex);
                        SetStatus("Cut off", "Some text may already be there", PillState.Problem);
                        SaveRecovery(streamed.ToString(), "Streaming stopped before completion. Some or all of this partial text may already be in the original app. Check it before copying; do not blindly paste it again.", allowUnsafeCopy, true);
                        recoverableText = null;
                        return;
                    }
                    if (ex is TimeoutException || sessionToken.IsCancellationRequested) throw;
                    // Never display or log the provider response, transcript, or API key.
                    Diagnostics.Record(DiagnosticKind.FormattingFailed, DiagnosticStage.Formatting, ex);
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
            // A spoken shape is local language parsing. The cloud paths above apply it to their
            // finished text; when no cloud request produced text (Local mode, an offline engine,
            // or a failed request), apply it to the local result here instead of dropping it.
            if (spokenCommand != null && !isSnippet && !localFormatting && polishedText == null && recoverableText != null)
            {
                recoverableText = SpeechCommands.ApplyShape(recoverableText, spokenCommand);
                structured |= spokenCommand.Shape != SpeechCommands.Shape.Plain || spokenCommand.NewLine;
            }
            if (formattingTime is { } measuredFormatting && polishedText != null)
                Diagnostics.Record(DiagnosticKind.FormattingComplete, DiagnosticStage.Formatting, durationMs: (long)measuredFormatting.TotalMilliseconds,
                    model: formattingModel == FormatterRouter.Primary ? DiagnosticModel.FormattingFast : formattingModel == FormatterRouter.Fallback ? DiagnosticModel.FormattingQuality : formattingModel == FormatterRouter.LastResort ? DiagnosticModel.FormattingLastResort : DiagnosticModel.Unknown);
            if (directComplete)
            {
                Diagnostics.Record(DiagnosticKind.DictationSucceeded, DiagnosticStage.Insertion, durationMs: diagnosticDictationTimer?.ElapsedMilliseconds);
                LocalActivation.Observe(keyReady: true, dictationSucceeded: true);
                Diagnostics.Record(DiagnosticKind.OutputLatency, DiagnosticStage.Insertion, durationMs: stopToInsertion.ElapsedMilliseconds);
                if (preferences.LearnCorrections || preferences.LearnAppStyles) LearningFeedback.Finish("Direct streaming skips learning; choose Wait until the text is ready to learn from edits.");
                _ = UsageStatistics.Default.RecordAsync(polishedText!, recordingDuration, DateTime.Now);
                SproutHistory.Default.Record(WordCount.Count(polishedText!), DateTime.Now);
                // Retries clear recordingHistoryTarget; this guard is additional defence in depth.
                if (preferences.HistoryEnabled && !isSnippet && !retried) _ = SaveHistoryAsync(raw, polishedText!, preRollUsed ? Array.Empty<byte>() : wav, preferences.HistoryAudioEnabled && !preRollUsed, preRollUsed ? HistoryEntry.PreRollReason : null, recordingHistoryTarget, recordingHistoryGeneration, lifetime.Token);
                recoverableText = null;
                ClearReportedProblem();
                SetCompletionStatus(firstWordTimer, formattingModel, usedFallback);
                if (noteInsertTarget != null)
                {
                    // Direct streaming into a note is not offered: a note is a document, and
                    // partial sentences appearing in it are worse than waiting a moment.
                    noteInsertTarget(polishedText!);
                    noteInsertTarget = null;
                    recoverableText = null;
                    ClearReportedProblem();
                    SetStatus("Note updated", "Saved automatically", PillState.Done);
                    return;
                }
                if (preferences.ShowComparison)
                    new ComparisonWindow(raw, corrected, polishedText, TranscribeLabel() + (chunkSession!.UsedFullRecordingFallback ? " · full WAV retry" : chunkSession.ChunkCount > 0 ? " · chunked" : " · full recording"), transcriptionTimer.Elapsed, formattingTime, firstDeltaTime, formattingError, ModelLabel(formattingModel), usedFallback, cloudFormatting && !isSnippet, preferences.UsePersonalization, PlaybackPrivacy.ForWindow(wav, preRollUsed), preferences.Microphone ?? "Windows default (may change after restart)", formatterChoice.Reason, isSnippet ? expansion : null).Show();
                return;
            }
            // Never review, insert, or record a missing result. This also makes the
            // non-null invariant explicit after the early-return streaming paths.
            if (recoverableText is not string resultText)
            {
                Diagnostics.Record(DiagnosticKind.DictationFailed, DiagnosticStage.Formatting, durationMs: diagnosticDictationTimer?.ElapsedMilliseconds);
                SetStatus("Nothing to type", "There was no finished text", PillState.Problem);
                return;
            }
            // One final local presentation pass. It only affects spacing and blank lines; it
            // never changes a word. Exact snippets stay byte-for-byte as saved.
            if (!isSnippet)
            {
                string tidy = LocalTypography.Apply(resultText);
                if (!string.Equals(tidy, resultText, StringComparison.Ordinal))
                {
                    resultText = tidy;
                    recoverableText = tidy;
                    if (polishedText != null) polishedText = tidy;
                }
            }
            // The formatter is not allowed to change meaning. These checks are local and
            // deterministic; when one fires, the user's own words are shown for review rather
            // than silently typing the model result.
            var fidelity = FormattingFidelity.Review(corrected, resultText, preferences.FormattingMode, isSnippet || localFormatting);
            if (fidelity != null)
            {
                Diagnostics.Record(DiagnosticKind.DictationFailed, DiagnosticStage.Insertion, durationMs: diagnosticDictationTimer?.ElapsedMilliseconds, categoryOverride: DiagnosticError.ReviewRequired);
                SetStatus("Check before typing", "The tidy changed meaning", PillState.Problem);
                if (preferences.LearnCorrections || preferences.LearnAppStyles) LearningFeedback.Finish("Learning skipped because the formatted text changed meaning.");
                string reviewDraft = spokenCommand is null ? fidelity.Draft : SpeechCommands.ApplyShape(fidelity.Draft, spokenCommand);
                new ReviewWindow(reviewDraft, raw, fidelity.Explanation, PlaybackPrivacy.ForWindow(wav, preRollUsed), null, preferences.EditBasedFormatting, PillSurface).Show();
                recoverableText = null;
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
                Diagnostics.Record(DiagnosticKind.DictationFailed, DiagnosticStage.Insertion, durationMs: diagnosticDictationTimer?.ElapsedMilliseconds, categoryOverride: DiagnosticError.ReviewRequired);
                SetStatus("Check before typing", "Nothing typed automatically", PillState.Problem);
                if (preferences.LearnCorrections || preferences.LearnAppStyles) LearningFeedback.Finish("Learning skipped because the text was held for security review.");
                // Console output is shown for manual review/copy only; never offer automatic
                // insertion back into a shell, including for matched snippets.
                string editNote = editSummary != null ? $" Edits applied to your words: {editSummary}." : "";
                new ReviewWindow(resultText, raw, reviewReason + editNote + " Review before copying.", PlaybackPrivacy.ForWindow(wav, preRollUsed), null, preferences.EditBasedFormatting, PillSurface).Show();
                recoverableText = null;
                return;
            }
            stage = "Insertion";
            // Do not inject while modifiers from the shortcut are still held.
            await WaitForShortcutReleaseAsync(sessionToken);
            // Separate consecutive prose dictations without adding trailing whitespace to code or lists.
            string insertedText = resultText + (structured ? "" : " ");
            CorrectionReader.Snapshot? learningSnapshot = null;
            var learningTarget = Native.CaptureForeground();
            string? learningApp = recordingAppName is { IsCompletedSuccessfully: true } ? recordingAppName.Result : null;
            bool learnStyle = preferences.LearnAppStyles && learningApp != null && AppStyleProfiles.Eligible(corrected, preferences.FormattingMode);
            if ((preferences.LearnCorrections || learnStyle) && !isSnippet && formattingError == null && settingsTargetElement == null && !SettingsOpen && learningTarget.Window == target && insertedText.Length <= 160)
            {
                try { learningSnapshot = await CorrectionReader.TryAsync(() => CorrectionReader.Before(learningTarget.Window, learningTarget.ProcessId)).WaitAsync(TimeSpan.FromMilliseconds(150), lifetime.Token); }
                catch (TimeoutException) { }
            }
            if (noteInsertTarget != null)
            {
                noteInsertTarget(insertedText);
                Diagnostics.Record(DiagnosticKind.DictationSucceeded, DiagnosticStage.Insertion, durationMs: diagnosticDictationTimer?.ElapsedMilliseconds);
                LocalActivation.Observe(keyReady: true, dictationSucceeded: true);
                Diagnostics.Record(DiagnosticKind.OutputLatency, DiagnosticStage.Insertion, durationMs: stopToInsertion.ElapsedMilliseconds);
                noteInsertTarget = null;
                SetStatus(practiceInsert ? "Practice text ready" : "Note updated", practiceInsert ? "Try another style or sentence" : "Saved automatically", PillState.Done);
                return;
            }
            // A discard that landed while this retry was finishing has the last word: nothing is
            // typed, and the retry's cleanup reports the discard. Without this check the text could
            // still appear after the user let the recording go.
            if (retried && retryDiscarded) { recoverableText = null; return; }
            session.Insert(insertedText, target, targetControl, polishedText != null && firstWordTimer != null ? firstWordTimer.Observe : null, ValidateSettingsTarget);
            Diagnostics.Record(DiagnosticKind.DictationSucceeded, DiagnosticStage.Insertion, durationMs: diagnosticDictationTimer?.ElapsedMilliseconds);
            LocalActivation.Observe(keyReady: true, dictationSucceeded: true);
            Diagnostics.Record(DiagnosticKind.OutputLatency, DiagnosticStage.Insertion, durationMs: stopToInsertion.ElapsedMilliseconds);
            // The text is in and the target is unchanged, so this is the one insertion quick undo
            // may take back. Snippets are deliberately excluded: an exact saved expansion is not
            // something undo should remove, and the docs and testing checklist already promise
            // that. Remember the raw words too: Copy original returns those verbatim.
            if (!isSnippet)
            {
                undoBuffer.Remember(target, targetControl, targetProcessId, insertedText, raw, UndoTextTarget.CaptureFocus(target, targetProcessId));
                if (undoBuffer.Peek != null) ShowUndoButton();
            }
            if (learningSnapshot != null)
            {
                LearningFeedback.Start();
                _ = ObserveCorrectionAsync(learningTarget, learningSnapshot, insertedText, learningGeneration, preferences.LearnCorrections, learnStyle ? learningApp : null, lifetime.Token);
            }
            else if (preferences.LearnCorrections || preferences.LearnAppStyles)
                LearningFeedback.Finish("Learning skipped: this insertion or field was not eligible or could not be read safely.");
            if (polishedText != null) firstWordTimer?.Complete();
            _ = UsageStatistics.Default.RecordAsync(resultText, recordingDuration, DateTime.Now);
            SproutHistory.Default.Record(WordCount.Count(resultText), DateTime.Now);
            // Retries clear recordingHistoryTarget; this guard is additional defence in depth.
            if (preferences.HistoryEnabled && !isSnippet && !retried) _ = SaveHistoryAsync(raw, resultText, preRollUsed ? Array.Empty<byte>() : wav, preferences.HistoryAudioEnabled && !preRollUsed, preRollUsed ? HistoryEntry.PreRollReason : null, recordingHistoryTarget, recordingHistoryGeneration, lifetime.Token);
            recoverableText = null;
            if (formattingError != null) SetStatus("Typed untidied", usedFallback ? $"{formattingError} · cleanup failed" : formattingError, PillState.Done);
            else if (isSnippet) SetStatus("Phrase typed", "AI formatting skipped", PillState.Done);
            else if (polishedText != null) SetCompletionStatus(firstWordTimer, formattingModel, usedFallback);
            else SetStatus("Ready", shortcutLabel, PillState.Idle);
            if (preferences.ShowComparison)
                new ComparisonWindow(raw, corrected, polishedText, TranscribeLabel() + (chunkSession!.UsedFullRecordingFallback ? " · full WAV retry" : chunkSession.ChunkCount > 0 ? " · chunked" : " · full recording"), transcriptionTimer.Elapsed, formattingTime, firstDeltaTime, formattingError, ModelLabel(formattingModel), usedFallback, cloudFormatting && !isSnippet, preferences.UsePersonalization, PlaybackPrivacy.ForWindow(wav, preRollUsed), preferences.Microphone ?? "Windows default (may change after restart)", formatterChoice.Reason, isSnippet ? expansion : null).Show();
        }
        catch (OperationCanceledException ex) when (lifetime.IsCancellationRequested) { Diagnostics.Record(DiagnosticKind.DictationFailed, DiagnosticStage.Application, ex); }
        catch (Exception ex) when (ex is TimeoutException || (ex is OperationCanceledException && sessionToken.IsCancellationRequested))
        {
            Diagnostics.Record(DiagnosticKind.DictationFailed, stage == "Microphone" ? DiagnosticStage.Microphone : stage == "Transcription" ? DiagnosticStage.Transcription : stage == "Formatting" ? DiagnosticStage.Formatting : DiagnosticStage.Insertion, ex, durationMs: diagnosticDictationTimer?.ElapsedMilliseconds);
            if (recoverableText != null) { SaveRecovery(recoverableText, "Processing was cancelled or timed out. Check the target before copying; text may already have been sent.", allowUnsafeCopy, true); recoverableText = null; }
            else if (ex is TimeoutException)
            {
                // A budget running out is transient: offer the same recording again.
                if (OfferRetry(capturedAudio, ex, stage, userCancelled: false, preRollUsed) == RetryOffer.None)
                    SetStatus("Timed out", "Nothing was typed. Try again", PillState.Problem);
            }
            else
            {
                // The user stopped this attempt. The recording stays in memory, because cancelling
                // a retry is not the same as throwing the words away (RT-11).
                retryCancelled = true;
                if (retryAttempt) { if (!retryDiscarded) SetStatus(RetryCopy.CancelledTitle, RetryCopy.CancelledDetail, PillState.Problem); }
                else SetStatus("Cancelled", "Stopped", PillState.Idle);
            }
        }
        catch (Exception ex)
        {
            Diagnostics.Record(DiagnosticKind.DictationFailed, stage == "Microphone" ? DiagnosticStage.Microphone : stage == "Transcription" ? DiagnosticStage.Transcription : stage == "Formatting" ? DiagnosticStage.Formatting : DiagnosticStage.Insertion, ex, durationMs: diagnosticDictationTimer?.ElapsedMilliseconds);
            if (recoverableText != null)
            {
                if (recordingPreferences?.LearnCorrections == true || recordingPreferences?.LearnAppStyles == true) LearningFeedback.Finish("Learning skipped because insertion did not complete.");
                SetStatus("Check this over", "Some text may not have been typed", PillState.Problem);
                SaveRecovery(recoverableText, "Text could not be fully inserted into the original window. Some text may already have been inserted.", allowUnsafeCopy, true);
            }
            // RT-02: the recording is kept only when capture finished and the failure is one that
            // can plausibly answer on a second attempt. Everything else keeps its own message.
            else if (OfferRetry(capturedAudio, ex, stage, sessionToken.IsCancellationRequested || lifetime.IsCancellationRequested, preRollUsed) == RetryOffer.None)
                ShowError(ex, stage);
        }
        finally { commandRecording = false; commandSelection = null; listeningStartedAt = null; recordingCancellation?.Cancel(); recordingCancellation?.Dispose(); recordingCancellation = null; chunkSession = null; recordingPreferences = null; recordingPersonal = null; recordingKey = null; recordingAppName = null; recordingNearby = null; recordingHistoryTarget = null; settingsTargetElement = null; noteInsertTarget = null; practiceInsert = false; current?.Dispose(); recordingHints = ""; session.Complete(); ResumeMicrophoneKeeper(); if (undoBuffer.Peek != null) ShowUndoButton(); RefreshRetryAffordances(); ScheduleIdleHide(); }
    }

    private void SaveRecovery(string text, string explanation, bool allowUnsafeCopy, bool mayHaveTyped = false)
    {
        pendingRecovery = (text, explanation, allowUnsafeCopy, mayHaveTyped);
        ShowPill();
        SetStatus("Needs a quick look", "Right-click the bar and choose Recover last dictation", PillState.Problem);
        notificationArea?.ShowRecoveryAvailable();
    }

    // ---- Memory-only failed-audio retry ------------------------------------------------------
    //
    // One recording, in memory, for ten minutes. The pill and the tray both offer Retry and
    // Discard while it is held; nothing here writes, serializes or reports the audio.

    private bool HasFailedAudio() => failedAudio.Live(DateTimeOffset.UtcNow) != null;

    // Shows Retry and Discard wherever a failed recording is still held, and hides them the moment
    // it is gone. Never shown while recording or while text is being prepared: an action that
    // cannot run must not be offered.
    private void RefreshRetryAffordances()
    {
        bool held = HasFailedAudio();
        bool offered = held && recorder == null && !busy;
        if (RetryButton != null) RetryButton.Visibility = offered ? Visibility.Visible : Visibility.Collapsed;
        if (DiscardButton != null) DiscardButton.Visibility = offered ? Visibility.Visible : Visibility.Collapsed;
        if (RetryMenuItem != null) RetryMenuItem.Visibility = held ? Visibility.Visible : Visibility.Collapsed;
        if (DiscardMenuItem != null) DiscardMenuItem.Visibility = held ? Visibility.Visible : Visibility.Collapsed;
        // The two chips share the pill's fixed width with the status word. The title gives ground
        // first while they are on screen, so the row cannot overflow however long a later
        // translation of the status is: a shortened status beats a clipped action.
        if (StatusTitle != null) StatusTitle.MaxWidth = offered ? IslandGeometry.RetryTitleMaxWidth : IslandGeometry.StatusTitleMaxWidth;
    }

    // The ten minutes ran out while the offer was still on screen.
    private void PruneFailedAudio()
    {
        if (!failedAudio.HasAudio) return;
        if (failedAudio.Live(DateTimeOffset.UtcNow) != null) return;
        RefreshRetryAffordances();
        if (recorder != null || busy) return;
        ShowPill();
        SetStatus(RetryCopy.ExpiredTitle, RetryCopy.ExpiredDetail, PillState.Idle);
        ScheduleIdleHide();
    }

    // RT-02 to RT-04 and RT-13: the recording is kept only when capture finished and the failure
    // is one a second attempt can plausibly get past. Every other failure keeps its own message.
    private RetryOffer OfferRetry(byte[]? audio, Exception? error, string stage, bool userCancelled, bool preRollUsed)
    {
        var verdict = RetryPolicy.Classify(error, stage, userCancelled);
        var settingsSnapshot = recordingPreferences;
        if (audio == null || !verdict.Retryable || settingsSnapshot == null) return RetryOffer.None;
        var now = DateTimeOffset.UtcNow;
        // The ten minutes are counted from the failure that produced the recording, never from the
        // attempt, and a discarded recording is never offered back (RT-06).
        var previous = failedAudio.Live(now);
        // The discard guard belongs to the attempt it interrupted. A discard that happened while
        // an unrelated dictation was running must not stop that dictation's own failure from
        // being offered, so it only applies while a retry is the thing failing.
        var retention = RetryRetentionPolicy.Decide(retryDiscarded && retryAttempt, retryAttempt, previous, now,
            FailedDictation.Retention);
        if (retention == RetryRetention.Discarded) return RetryOffer.Released;
        if (retention == RetryRetention.Expired)
        {
            failedAudio.Clear();
            RefreshRetryAffordances();
            ShowPill();
            SetStatus(RetryCopy.ExpiredTitle, RetryCopy.ExpiredDetail, PillState.Idle);
            return RetryOffer.Released;
        }
        DateTimeOffset failedAt = RetryRetentionPolicy.FailedAtFor(retryAttempt, previous, now);
        string? appName = recordingAppName is { IsCompletedSuccessfully: true } ? recordingAppName.Result : null;
        var failed = new FailedDictation(audio, settingsSnapshot, recordingHints, target, targetControl, targetProcessId,
            appName, GroqClient.DefaultModel, verdict.Category, failedAt, recordingPersonal, preRollUsed);
        if (failedAudio.Keep(failed) == FailedAudioKeep.TooLarge)
        {
            // Nothing is held, and the pill says why. Keeping a trimmed recording would type a
            // different dictation than the one the user spoke.
            RefreshRetryAffordances();
            ShowPill();
            SetStatus(RetryCopy.TooLargeTitle, RetryCopy.TooLargeDetail, PillState.Problem);
            return RetryOffer.TooLarge;
        }
        retryOffered = true;
        ShowPill();
        SetStatus(retryAttempt ? RetryCopy.RetryFailedTitle : RetryCopy.FailureTitle, RetryCopy.FailureDetail, PillState.Problem);
        RefreshRetryAffordances();
        notificationArea?.ShowRetryAvailable();
        return RetryOffer.Offered;
    }

    private void RetryFailedClicked(object sender, RoutedEventArgs e) => RetryFailedDictation();

    private void DiscardFailedClicked(object sender, RoutedEventArgs e) => DiscardFailedDictation();

    // Menu and tray entry point, so the action is reachable without touching the pill.
    private void RetryFailedDictation()
    {
        if (PillMenu.IsOpen) PillMenu.IsOpen = false;
        _ = RetryFailedDictationAsync();
    }

    // RT-11: discarding clears the buffer and the offer together, and says so. A button that
    // appears to do nothing reads as a button that does not work.
    private void DiscardFailedDictation()
    {
        if (PillMenu.IsOpen) PillMenu.IsOpen = false;
        bool held = failedAudio.HasAudio;
        // A retry may be running right now. Discard has to mean "stop and let it go": the guard
        // stops a failure from putting the audio back, and the cancellation stops the attempt
        // from typing words the user just discarded.
        retryDiscarded = true;
        failedAudio.Clear();
        if (retryAttempt) recordingCancellation?.Cancel();
        RefreshRetryAffordances();
        ShowPill();
        SetStatus(held ? RetryCopy.DiscardedTitle : "Nothing to discard", held ? RetryCopy.DiscardedDetail : "No failed recording is waiting",
            held ? PillState.Done : PillState.Idle);
        ScheduleIdleHide();
    }

    // A retry re-sends the audio the user already spoke, through the same pipeline, with the
    // snapshot that was taken when it failed (RT-08). It is user-initiated only: nothing re-uploads
    // on its own when the network comes back (RT-12).
    private async Task RetryFailedDictationAsync()
    {
        var failed = failedAudio.Live(DateTimeOffset.UtcNow);
        RefreshRetryAffordances();
        if (failed == null)
        {
            ShowPill();
            SetStatus(RetryCopy.ExpiredTitle, RetryCopy.ExpiredDetail, PillState.Idle);
            return;
        }
        if (busy || recorder != null || holdSession || commandRecording || shortcutCapture)
        {
            ShowPill();
            SetStatus("One at a time", "Finish this dictation first", PillState.Problem);
            return;
        }
        string key;
        try
        {
            if (!EngineReady()) throw new InvalidOperationException("A Groq key or offline speech language is needed before a retry can be sent.");
            key = KeyStore.Exists ? KeyStore.Load() : "";
        }
        catch
        {
            // RT-03: a missing or unreadable key cannot succeed on a second attempt, so the
            // recording is released instead of being kept for a retry that cannot work.
            failedAudio.Clear();
            RefreshRetryAffordances();
            ShowPill();
            ShowGarden();
            garden?.FocusKey();
            SetStatus(RetryCopy.MissingKeyTitle, RetryCopy.MissingKeyDetail, PillState.Problem);
            return;
        }
        if (!session.TryBegin()) return;
        microphoneKeeper.SuspendPreRoll();
        try
        {
            retryAttempt = true;
            retryOffered = false;
            retryCancelled = false;
            retryDiscarded = false;
            memorySafetyStop = false;
            recordingPaused = false;
            // The snapshot, not today's settings: language, hints, microphone, model, compression
            // and formatting style all come from the session that failed.
            recordingPreferences = failed.Settings;
            recordingPersonal = failed.Personal as PersonalizationData ?? new PersonalizationData();
            recordingKey = key;
            recordingHints = failed.Snapshot.Hints;
            recordingAppName = failed.Snapshot.AppName == null ? null : Task.FromResult<string?>(failed.Snapshot.AppName);
            recordingNearby = null;
            recordingHistoryTarget = null;
            recordingHistoryGeneration = DictationHistory.Generation;
            settingsTargetElement = null;
            noteInsertTarget = null;
            practiceInsert = false;
            commandRecording = false;
            commandSelection = null;
            listeningStartedAt = null;
            target = failed.Window;
            targetControl = failed.Control;
            targetProcessId = failed.ProcessId;
            recordingCancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            chunkSession = new ChunkedTranscription(Preferences.TranscribeAfterSeconds, TranscriptionSetup.CompressionFor(failed.Settings, failed.Snapshot.CompressionKbps), failed.Snapshot.Hints,
                (audio, opus, prompt, token) => session.TranscribeAsync(audio, opus, key, failed.Snapshot.Language, prompt, token), recordingCancellation.Token);
            diagnosticDictationTimer = Stopwatch.StartNew();
            ShowPill();
            SetStatus(RetryCopy.RetryingTitle, RetryCopy.RetryingDetail, PillState.Working);
            session.Prepared(true);
            session.BeginProcessing();
            // RT-09/RT-10: the words go back into the field that failed, or to recovery when that
            // field is no longer in front. Never into whatever the user happens to be looking at.
            if (RetryTargetPolicy.Decide(target, targetControl, Native.GetForegroundWindow(), Native.FocusedControl(target)) == RetryTarget.SameField)
                await ProcessDictationAsync(null, failed.Audio, retried: true, savedPreRollUsed: failed.PreRollUsed);
            else await TranscribeToRecoveryAsync(failed);
        }
        catch (Exception ex)
        {
            CrashGuard.Report(ex, "retrying a failed dictation");
        }
        finally
        {
            retryAttempt = false;
            // RT-06/RT-11: kept while the failure is still transient or the user cancelled,
            // released for everything else, including a successful insertion and a discard.
            if (retryDiscarded || (!retryOffered && !retryCancelled)) failedAudio.Clear();
            recordingCancellation?.Cancel();
            recordingCancellation?.Dispose();
            recordingCancellation = null;
            chunkSession = null;
            recordingPreferences = null;
            recordingPersonal = null;
            recordingKey = null;
            recordingAppName = null;
            recordingNearby = null;
            recordingHistoryTarget = null;
            settingsTargetElement = null;
            recordingHints = "";
            session.Complete();
            ResumeMicrophoneKeeper();
            if (undoBuffer.Peek != null) ShowUndoButton();
            RefreshRetryAffordances();
            // A discard during the attempt has the last word, whatever the pipeline stopped at.
            if (retryDiscarded) SetStatus(RetryCopy.DiscardedTitle, RetryCopy.DiscardedDetail, PillState.Done);
            ScheduleIdleHide();
        }
    }

    // RT-10: the app the user started in is no longer in front, so nothing is typed anywhere. The
    // same recording is transcribed with the same snapshot and handed over for review instead.
    private async Task TranscribeToRecoveryAsync(FailedDictation failed)
    {
        SetStatus(RetryCopy.RetryingTitle, RetryCopy.RetryingDetail, PillState.Working);
        try
        {
            var single = new ChunkedTranscription(Preferences.TranscribeAfterSeconds, TranscriptionSetup.CompressionFor(failed.Settings, failed.Snapshot.CompressionKbps), failed.Snapshot.Hints,
                (audio, opus, prompt, token) => session.TranscribeAsync(audio, opus, recordingKey!, failed.Snapshot.Language, prompt, token),
                recordingCancellation!.Token);
            string text = (await single.FinishAsync(failed.Audio)).Trim();
            if (text.Length == 0) throw new InvalidOperationException("A transcription chunk was empty.");
            // The same last word: a discard during the final stretch opens no window and keeps no
            // copy, so the words the user let go cannot come back as a review window.
            if (retryDiscarded) return;
            SaveRecovery(text, RetryCopy.TargetChangedDetail, false);
            new RecoveryWindow(text, RetryCopy.TargetChangedDetail, mayHaveTyped: false).Show();
            failedAudio.Clear();
            RefreshRetryAffordances();
        }
        catch (OperationCanceledException) when (recordingCancellation?.IsCancellationRequested == true)
        {
            // The user stopped the retry. The recording stays and the pill says the retry was
            // cancelled: this is not a network failure and must not be reported as one.
            retryCancelled = true;
            if (!retryDiscarded) SetStatus(RetryCopy.CancelledTitle, RetryCopy.CancelledDetail, PillState.Problem);
        }
        catch (Exception ex)
        {
            // A second transient failure keeps the audio and offers another attempt; anything else
            // says what went wrong and stops offering.
            if (OfferRetry(failed.Audio, ex, "Transcription", recordingCancellation?.IsCancellationRequested == true, failed.PreRollUsed) == RetryOffer.None)
                ShowError(ex, "Transcription");
        }
    }
    // Runs on every right-click. Anything thrown here used to propagate on the UI thread and
    // close the app, which is why opening the menu could look like Ivy Say quitting.
    // A WPF context menu is not a Window, so AnyOtherIvyWindowOpen cannot see it.
    private bool MenuOpen() => PillMenu.IsOpen || System.Windows.Controls.ContextMenuService.GetContextMenu(this)?.IsOpen == true;
    private void PillMenuClosed(object sender, RoutedEventArgs e) { updateInstallTimer.Start(); ScheduleIdleHide(); }
    private void PillMenuOpened(object sender, RoutedEventArgs e)
    {
        // Keep the placement target steady while WPF owns the open popup.
        idleHideTimer.Stop();
        // A short entrance is decorative; menu commands are immediately available.
        Lively.Menu(PillMenu);
        // The user is here and looking at the pill; if an update is waiting, notice it now.
        WakeUpdateCheck();
        try
        {
            CancelProcessingMenu.Visibility = session.State == SessionCoordinator.Phase.Processing ? Visibility.Visible : Visibility.Collapsed;
            // Cancelling a retry keeps the recording; cancelling a fresh dictation throws it away.
            // The row says which one it is.
            CancelProcessingMenu.Header = retryAttempt ? "Cancel retry" : "Cancel processing";
        }
        catch { CancelProcessingMenu.Visibility = Visibility.Collapsed; }
        try { MissedFirstWordMenu.Visibility = PreRollOffer.ShowMenu(Preferences.Load(), recorder != null || session.State != SessionCoordinator.Phase.Idle || holdSession, preRollOfferPending) ? Visibility.Visible : Visibility.Collapsed; }
        catch { MissedFirstWordMenu.Visibility = Visibility.Collapsed; }
        RecoveryMenuItem.Visibility = pendingRecovery != null ? Visibility.Visible : Visibility.Collapsed;
        RefreshRetryAffordances();
        // The running version is always reachable here, even when the bar never shows.
        VersionBadge.Text = "v" + AppVersion.Short;
        VersionBadge.ToolTip = "Ivy Say " + AppVersion.Stamp;
        System.Windows.Automation.AutomationProperties.SetName(VersionBadge, "Ivy Say version " + AppVersion.Stamp);
        // Opening the menu is user activity, so an idle update must not start under it. The
        // install is also blocked while a menu is open (see CanApplyUpdate).
        updateInstallTimer.Stop();
    }
    private void RecoverLastClicked(object sender, RoutedEventArgs e) => RecoverLast();
    private void MissedFirstWordClicked(object sender, RoutedEventArgs e) => QueuePreRollOffer();
    private bool preRollOfferPending;
    private void QueuePreRollOffer()
    {
        if (preRollOfferPending || lifetime.IsCancellationRequested) return;
        preRollOfferPending = true;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(async () =>
        {
            try
            {
                while (busy || recorder != null) await Task.Delay(250, lifetime.Token);
                if (lifetime.IsCancellationRequested) return;
                var preferences = Preferences.Load();
                if (!PreRollOffer.ShouldOffer(complained: true, preferences)) return;
                var choice = IvyDialog.ShowPreRollOffer(preferences.KeepMicrophoneReady);
                preferences = Preferences.Load();
                PreRollOffer.RecordDecision(preferences, choice == MessageBoxResult.Yes);
                preferences.Save();
                ApplyLivePreferences();
            }
            catch { /* An offer must never interrupt recovery or dictation. */ }
            finally { preRollOfferPending = false; }
        }));
    }
    private void RecoverLast()
    {
        if (pendingRecovery is not { } item) { ShowPill(); SetStatus("Nothing to recover", "There's nothing waiting to recover", PillState.Idle); return; }
        var recovery = new RecoveryWindow(item.Text, item.Explanation, item.AllowUnsafeCopy, item.MayHaveTyped);
        recovery.Closed += (_, _) => QueuePreRollOffer();
        recovery.Show();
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
    // Quick undo: take back the last thing Ivy Say typed, without typing anything in its place.
    //
    // It edits the target's own text and never types anything back: undo removes exactly what
    // Ivy inserted, leaving the field as it was before the dictation. The caret is assumed to be
    // at the end of the insertion, which is where typing leaves it. Removal is proven with UI
    // Automation: Backspace first, then an exact UIA selection plus Delete, then the application's
    // own undo, then a posted key message. No clipboard is used, and a removal that cannot be
    // proven never retypes anything.
    private UndoDecision EvaluateUndoPolicy()
    {
        var entry = undoBuffer.Peek;
        return UndoPolicy.Evaluate(entry, busy, recorder != null, Native.GetForegroundWindow(),
            Native.FocusedControl(entry?.Window ?? IntPtr.Zero), DateTimeOffset.UtcNow);
    }

    private bool HasUndoOrCopy() => EvaluateUndoPolicy().Action is UndoAction.Undo or UndoAction.Copy;
    private string UndoActionLabel() => UndoPolicy.ActionLabel(EvaluateUndoPolicy().Action);

    private void HideUndoButton()
    {
        undoVisibilityTimer.Stop();
        UndoButton.Visibility = Visibility.Collapsed;
    }

    private void ShowUndoButton()
    {
        var decision = EvaluateUndoPolicy();
        if (decision.Action is not (UndoAction.Undo or UndoAction.Copy)) { HideUndoButton(); return; }
        undoVisibilityTimer.Stop();
        undoVisibilityTimer.Start();
        RefreshUndoVisibility();
        // Undo may become available after the completion status was measured.
        RefreshIslandWidth();
    }
    // Undo is a resting-state action. During listening, working and failure the pill already
    // has a more urgent action, and three action groups would leave the preview no room in a
    // fixed 440 px surface. Hiding it here also fixes the old overlap where a fresh dictation
    // within the ten-second undo window could push Cancel outside the capsule.
    private void RefreshUndoVisibility()
    {
        var decision = EvaluateUndoPolicy();
        bool resting = CurrentPillState is PillState.Idle or PillState.Done;
        if (!undoVisibilityTimer.IsEnabled || !resting || decision.Action is not (UndoAction.Undo or UndoAction.Copy))
        {
            UndoButton.Visibility = Visibility.Collapsed;
            return;
        }
        string label = UndoPolicy.ActionLabel(decision.Action);
        UndoButton.Content = decision.Action == UndoAction.Copy ? "Copy original" : "Undo";
        UndoButton.ToolTip = label;
        System.Windows.Automation.AutomationProperties.SetName(UndoButton, label);
        UndoButton.Visibility = Visibility.Visible;
    }

    private void UndoOrCopyLastClicked(object sender, RoutedEventArgs e) => UndoOrCopyLast(restoreTarget: true);

    // Async void is the right shape for a hotkey, a tray command and a button: all three are
    // event sources that cannot await. The work that can wait (shortcut release) runs on the
    // dispatcher without blocking the hotkey message, and a stray failure stays in the app.
    // A refused undo changed nothing, so it is information, not an error. Keep the pill in its
    // resting colour; red is reserved for the paths where text may actually have been touched.
    private void ShowUndoUnavailable(UndoDecision decision, string? detail = null)
    {
        ShowPill();
        string title = decision.Reason switch
        {
            "Nothing to undo yet" => "Nothing to undo",
            "Too long ago to undo" => "Too late to undo",
            "Finish, then undo" => "Finish first",
            "Click back where the text went, then undo." => "Undo needs the same field",
            _ => "Nothing undone"
        };
        SetStatus(title, detail ?? decision.Reason, PillState.Idle);
        ScheduleIdleHide();
    }

    private async void UndoOrCopyLast(bool restoreTarget = false)
    {
        try { await UndoOrCopyLastAsync(restoreTarget); }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception exception) { CrashGuard.Report(exception, "undoing the last dictation"); }
    }

    private async Task UndoOrCopyLastAsync(bool restoreTarget)
    {
        if (undoRunning) return;
        undoRunning = true;
        try
        {
            if (restoreTarget) await RestoreUndoTargetAsync();
            var decision = EvaluateUndoPolicy();
            if (decision.Action == UndoAction.Undo) { await UndoLastDictationAsync(); return; }
            if (decision.Action == UndoAction.Copy)
            {
                var entry = undoBuffer.Peek!;
                HideUndoButton();
                try { Clipboard.SetText(entry.Original); SetStatus("Original words copied", "Paste them where you need them", PillState.Done); }
                catch
                {
                    // The clipboard can be locked. The words are still ours to offer, so put
                    // them in recovery instead of leaving a dead status pointing nowhere.
                    SaveRecovery(entry.Original, "The original words could not be copied. Copy them from here instead.", false);
                    SetStatus("Could not copy original words", "Get last text back has them", PillState.Problem);
                }
                return;
            }
            ShowUndoUnavailable(decision);
        }
        finally { undoRunning = false; }
    }

    // Clicking the pill's Undo button (or choosing it from the tray) can move focus just enough
    // that the same window/focus guard refuses the action, which made the button answer
    // "Nothing undone" while the shortcut worked. An explicit click is a request to act on the
    // recorded field, so put that window and field back in front before re-running the guard.
    private async Task RestoreUndoTargetAsync()
    {
        if (busy || recorder != null) return;
        if (undoBuffer.Peek is not { } entry) return;
        IntPtr foreground = Native.GetForegroundWindow();
        bool focusMatches = entry.Control == IntPtr.Zero || Native.FocusedControl(entry.Window) == entry.Control;
        if (!UndoPolicy.ShouldRestoreTarget(foreground, entry.Window, focusMatches)) return;
        Native.ActivateWindow(entry.Window, entry.Control);
        for (int attempt = 0; attempt < 8; attempt++)
        {
            await Task.Delay(25, lifetime.Token);
            if (Native.GetForegroundWindow() == entry.Window &&
                (entry.Control == IntPtr.Zero || Native.FocusedControl(entry.Window) == entry.Control)) return;
        }
    }

    private async Task UndoLastDictationAsync()
    {
        HideUndoButton();
        var entry = undoBuffer.Peek;
        var decision = EvaluateUndoPolicy();
        if (decision.Action != UndoAction.Undo)
        {
            // Say why in the user's terms. Every branch here means "nothing was removed".
            ShowUndoUnavailable(decision);
            return;
        }
        var undo = entry!;
        // The setting is read when the action runs, not when the text was inserted. A user who
        // changes it in Settings gets the choice they just saved.
        bool restoreOriginal = UndoBehaviors.RestoresOriginal(Preferences.Load().UndoBehavior);
        void ValidateTarget()
        {
            if (Native.GetForegroundWindow() != undo.Window || (undo.Control != IntPtr.Zero && Native.FocusedControl(undo.Window) != undo.Control))
                throw new InvalidOperationException("The target or focused control changed.");
        }
        int units = undo.InsertedLength;
        async Task<string?> ReadBeforeAsync(int wanted) =>
            await Task.Run(() => UndoTextTarget.ReadBefore(undo.Window, undo.ProcessId, wanted, undo.Focus), lifetime.Token);
        async Task CollapseAsync() =>
            await Task.Run(() => UndoTextTarget.CollapseSelection(undo.Window, undo.ProcessId, undo.Focus), lifetime.Token);
        // The whole-field read is new to verification and can be large. Bound it so a busy
        // renderer never makes undo appear to hang; a missing read falls back to the caret.
        async Task<string?> ReadDocumentAsync()
        {
            try
            {
                return await Task.Run(() => UndoTextTarget.ReadDocument(undo.Window, undo.ProcessId, undo.Inserted, undo.Focus), lifetime.Token)
                    .WaitAsync(TimeSpan.FromMilliseconds(400), lifetime.Token);
            }
            catch (TimeoutException) { return null; }
        }
        async Task<bool> TryReplaceValueAsync() =>
            await Task.Run(() => UndoTextTarget.TryReplaceValue(undo.Window, undo.ProcessId, undo.Inserted, undo.Original, undo.Focus), lifetime.Token);
        string expected = "";
        bool expectedKnown = false;
        string? before = null;
        string? documentBefore = null;
        string? targetDocument = null;
        bool DocumentMatches(string? document) =>
            expectedKnown && targetDocument != null && document != null && document == targetDocument;
        void Succeed()
        {
            undoBuffer.Clear();
            SetStatus("Undone", "The last dictation was removed", PillState.Done);
            ScheduleIdleHide();
        }
        void SucceedReplaced()
        {
            undoBuffer.Clear();
            SetStatus("Original words restored", "The tidy text was replaced with what Ivy heard", PillState.Done);
            ScheduleIdleHide();
        }
        // The removal routes prove that the text before the caret is expected. In restore mode
        // that proof is also the only safe place to type: if the caret cannot be read, putting
        // the raw words at a guess would modify text that Ivy did not insert.
        async Task FinishAsync()
        {
            if (!restoreOriginal) { Succeed(); return; }
            // The removal is already proven. Say what happens next before typing the raw words
            // back, so a user who chose "Put my original words back" does not read the return of
            // their sentence as a failed undo.
            SetStatus("Putting your words back…", "Undo removed the tidy text; restoring what Ivy heard", PillState.Working);
            string? atCaret = await ReadBeforeAsync(units + 8);
            bool documentProven = targetDocument != null && DocumentMatches(await ReadDocumentAsync());
            if (atCaret == null || (!documentProven && !UndoTextEdit.RemovedExactly(expected, atCaret)))
            {
                undoBuffer.Clear();
                SaveRecovery(undo.Original, "The tidy text was removed, but the original words could not be put back at the caret safely. They are here to copy.", false, mayHaveTyped: true);
                SetStatus("Text removed", "Your original words are in recovery to copy", PillState.Idle);
                ScheduleIdleHide();
                return;
            }
            try
            {
                ValidateTarget();
                // The whole-document check already proves the removal. The caret check is a
                // fallback for providers that only expose a caret range. Put back a separator
                // only when the field trimmed the one Ivy appended and no document was available.
                string toType = targetDocument != null
                    ? undo.Original
                    : (UndoTextEdit.MissingSuffix(expected, atCaret) ?? "") + undo.Original;
                // The same inserter, foreground check and guard as a normal dictation. This is
                // the only path where undo types anything, and it types the remembered raw
                // transcript, never a model response.
                session.Insert(toType, undo.Window, undo.Control, validate: ValidateTarget);
                undoBuffer.Clear();
                SetStatus("Original words restored", "The tidy text was replaced with what Ivy heard", PillState.Done);
            }
            catch (Exception)
            {
                undoBuffer.Clear();
                SaveRecovery(undo.Original, "The tidy text was removed, but the original words could not be put back. They are here to copy.", false, mayHaveTyped: true);
            }
            ScheduleIdleHide();
        }
        async Task<(string? Text, bool Removed)> WaitForRemovalAsync(int wanted, int timeoutMilliseconds)
        {
            string? latest = null;
            for (int waited = 0; waited <= timeoutMilliseconds; waited += 100)
            {
                latest = await ReadBeforeAsync(wanted);
                if (UndoTextEdit.RemovedExactly(expected, latest)) return (latest, true);
                // The caret range can go unreadable the instant the field changes. The whole
                // document is the authoritative answer and must be checked before deciding
                // that a deletion did not land.
                if (DocumentMatches(await ReadDocumentAsync())) return (expected, true);
                if (waited < timeoutMilliseconds) await Task.Delay(100, lifetime.Token);
            }
            return (latest, false);
        }
        // A target can acknowledge a batch of Backspaces but process only part of it. The whole
        // field, rather than a caret snippet, tells us exactly what is left: if it is the expected
        // result followed by the opening part of the characters we meant to remove, delete that
        // exact remainder. This cannot eat a word in front of the insertion.
        async Task<(string? Text, bool Removed)> RetryRemainingAsync(string? after)
        {
            bool removed = false;
            if (targetDocument is not string target) return (after, false);
            for (int attempt = 0; attempt < 2; attempt++)
            {
                string? document = await ReadDocumentAsync();
                if (document == null) return (after, false);
                if (document == target) return (expected, true);
                if (!document.StartsWith(target, StringComparison.Ordinal)) return (after, false);
                string actualInserted = before![expected.Length..];
                string extra = document[target.Length..];
                if (extra.Length == 0 || extra.Length >= actualInserted.Length ||
                    !actualInserted.StartsWith(extra, StringComparison.Ordinal)) return (after, false);
                int remaining = new StringInfo(extra).LengthInTextElements;
                Native.SendBackspace(remaining, ValidateTarget);
                await Task.Delay(UndoBuffer.SettleMilliseconds, lifetime.Token);
                (after, removed) = await WaitForRemovalAsync(units * 3 + 16, 1200);
                if (removed) return (after, true);
            }
            return (after, false);
        }

        async Task<bool> RestoreAsync(string before, string? after)
        {
            // When the whole field was read, it is the authoritative repair target. A field that
            // deleted one character too many is a prefix of that target, and only the missing
            // tail needs to be typed back. This cannot guess at a caret in a long document.
            if (targetDocument != null)
            {
                string? document = await ReadDocumentAsync();
                if (document == targetDocument) return true;
                if (document != null && document.Length < targetDocument.Length &&
                    targetDocument.StartsWith(document, StringComparison.Ordinal))
                {
                    Native.TypeTextBatch(targetDocument[document.Length..], undo.Window, undo.Control);
                    await Task.Delay(80, lifetime.Token);
                    return DocumentMatches(await ReadDocumentAsync());
                }
            }
            // Never put the insertion back merely to create a fresh target for another removal
            // route. In the field this looked like undo removing the sentence and then retyping
            // it two seconds later, with a red "Nothing undone" when the next route also failed.
            // Only an exact whole-document target may be repaired; otherwise stop and keep the
            // original words in recovery.
            return after == null ? false : after == before;
        }
        async Task FailSafelyAsync(string detail, bool mayHaveChanged = false)
        {
            // A route can remove the text and still leave the caret unreadable, which used
            // to show the red "Nothing undone" pill over a field that had already been undone.
            // Give a busy renderer a moment to publish the final value. When the text never
            // matched the insertion in the first place there is nothing to confirm.
            if (expectedKnown)
            {
                for (int attempt = 0; attempt < 8; attempt++)
                {
                    if (DocumentMatches(await ReadDocumentAsync()))
                    {
                        await FinishAsync();
                        return;
                    }
                    // A provider that exposes only a caret range has no whole document to
                    // compare. The caret is still authoritative when it reads exactly the
                    // pre-insertion text: the removal did land, so this must not become a red
                    // "Nothing undone" over a field that is already undone.
                    string? atCaret = await ReadBeforeAsync(units + 8);
                    if (atCaret != null && UndoTextEdit.RemovedExactly(expected, atCaret))
                    {
                        await FinishAsync();
                        return;
                    }
                    await Task.Delay(100, lifetime.Token);
                }
            }
            // Keep the recovery honest about what happened to the field. A failed repair may
            // have removed part of the insertion; saying "Nothing was typed" there was untrue.
            string explanation = mayHaveChanged
                ? "Undo could not finish safely. Some text may have been removed; your original words are here to copy."
                : detail.TrimEnd('.') + ". Nothing was typed. Your words are here to copy.";
            SaveRecovery(undo.Original, explanation, false, mayHaveChanged);
            undoBuffer.Clear();
            SetStatus(mayHaveChanged ? "Nothing undone" : "Undo did not run", detail,
                mayHaveChanged ? PillState.Problem : PillState.Idle);
            ScheduleIdleHide();
        }

        if (restoreOriginal && InsertionGuard.HasUnsafeCharacters(undo.Original))
        {
            await FailSafelyAsync("The original words contain characters Ivy Say will not type");
            return;
        }

        try
        {
            ShowPill();
            // The undo shortcut is a chord. Windows consumes the key press, but Control and Alt
            // are still physically held for a moment after the hotkey fires. Sending backspaces
            // then would make the target see Ctrl+Backspace (delete a word) instead of Backspace,
            // and the restored text would be typed as menu accelerators. Wait for every key in
            // the chord to be released before touching the target, exactly as insertion does.
            if (undoShortcut.Valid && Native.ShortcutHeld(undoShortcut, null))
            {
                SetStatus("Let go of the keys…", "Undo starts when you release the shortcut", PillState.Working);
                await ShortcutReleaseWait.WaitAsync(
                    () => Native.ShortcutHeld(undoShortcut, null),
                    () => SetStatus("Let go of the keys…", "Undo starts when you release the shortcut", PillState.Working),
                    TimeSpan.FromSeconds(10), lifetime.Token);
            }
            // Waiting gives the user and the target time to change focus, and the entry time to
            // expire. Re-run the same guard after the wait rather than trusting the first answer.
            decision = EvaluateUndoPolicy();
            if (decision.Action != UndoAction.Undo || !ReferenceEquals(undoBuffer.Peek, undo))
            {
                // A dictation can finish while the chord is being released. Never apply the old
                // backspaces to the new insertion: the buffer changed under us, so do nothing.
                ShowUndoUnavailable(decision, decision.Action == UndoAction.Undo ? "A new dictation replaced it" : null);
                return;
            }
            SetStatus("Retracting…", "Removing that last dictation", PillState.Working);
            // The caret is left where typing put it, at the end. Nothing else is sent first: a
            // synthetic click or Escape could act on the other app, and undo must only ever touch
            // the text Ivy Say itself typed. Every keystroke is re-checked against the window and
            // field it is going into, exactly as insertion is.
            // Put the recorded window and field back in front even on the shortcut path. A
            // browser can keep the right window foreground while its internal field focus moved
            // to the frame; without this, Backspace and Ctrl+Z went nowhere.
            Native.ActivateWindow(undo.Window, undo.Control);
            await Task.Delay(100, lifetime.Token);
            // Never retype the raw words on a hopeful guess. Read what is actually in front of
            // the caret first, and only type after a removal route has been proven to take the
            // remembered characters away.
            before = await ReadBeforeAsync(units + 8);
            if (before == null)
            {
                // No readable text pattern. A ValuePattern write is the one route that does not
                // need to read the caret; remove mode takes the insertion away, and restore mode
                // replaces it with the raw transcript in the same write.
                if (restoreOriginal)
                {
                    if (await TryReplaceValueAsync()) { SucceedReplaced(); return; }
                }
                else if (await Task.Run(() => UndoTextTarget.TryRemoveValue(undo.Window, undo.ProcessId, undo.Inserted, undo.Focus), lifetime.Token))
                {
                    Succeed();
                    return;
                }
                await FailSafelyAsync("This field could not be checked safely");
                return;
            }
            if (!UndoTextEdit.TryExpected(before, undo.Inserted, out expected))
            {
                // The readable element may be the page document while the value lives on a
                // child input. A direct value write is still safe: it only fires when that
                // value itself ends with exactly the remembered insertion. In restore mode the
                // same write puts the raw words in its place, so the caret is irrelevant.
                if (restoreOriginal)
                {
                    if (await TryReplaceValueAsync()) { SucceedReplaced(); return; }
                }
                else if (await Task.Run(() => UndoTextTarget.TryRemoveValue(undo.Window, undo.ProcessId, undo.Inserted, undo.Focus), lifetime.Token))
                {
                    Succeed();
                    return;
                }
                await FailSafelyAsync("The text has changed since it was typed");
                return;
            }
            expectedKnown = true;
            // Capture the whole field before touching it. If it ends with the remembered text at
            // the caret, replacing that suffix with the text that came before it is an exact
            // target document for removal, independent of a huge prefix or a sliding caret window.
            documentBefore = await ReadDocumentAsync();
            if (documentBefore != null)
                targetDocument = UndoTextEdit.TargetDocument(documentBefore, before, expected);
            // The field may have trimmed the trailing separator Ivy appended. Delete exactly the
            // characters that were matched, not the longer remembered string.
            int removeUnits = new StringInfo(before[expected.Length..]).LengthInTextElements;
            bool removed = false;
            // If there is text after the caret, the whole-document target above is unavailable.
            // A writable value is still exact and does not depend on the caret or on a batch of
            // editing keys; use it before the keyboard routes in that case.
            if (targetDocument == null)
            {
                if (restoreOriginal)
                {
                    if (await TryReplaceValueAsync()) { SucceedReplaced(); return; }
                }
                else if (await Task.Run(() => UndoTextTarget.TryRemoveValue(undo.Window, undo.ProcessId, undo.Inserted, undo.Focus), lifetime.Token))
                {
                    Succeed();
                    return;
                }
            }
            // A paragraph is one whole-value write instead of hundreds of key presses when the
            // field exposes a writable ValuePattern. A failed write is restored by the route.
            if (restoreOriginal)
            {
                if (removeUnits > 24 && await TryReplaceValueAsync()) { SucceedReplaced(); return; }
            }
            else if (removeUnits > 24 &&
                await Task.Run(() => UndoTextTarget.CanWriteValue(undo.Window, undo.ProcessId, undo.Focus), lifetime.Token) &&
                await Task.Run(() => UndoTextTarget.TryRemoveValue(undo.Window, undo.ProcessId, undo.Inserted, undo.Focus), lifetime.Token))
            {
                Succeed();
                return;
            }
            // Route 1: the ordinary editing key, sent as a hardware scan code.
            Native.SendBackspace(removeUnits, ValidateTarget);
            await Task.Delay(UndoBuffer.SettleMilliseconds, lifetime.Token);
            string? after;
            (after, removed) = await WaitForRemovalAsync(units * 3 + 16, 1800);
            if (!removed)
            {
                // A target can drop part of a Backspace batch. Finish the remainder first when
                // the field still shows the insertion suffix; only a genuinely odd result is
                // repaired and sent through the slower routes.
                (after, removed) = await RetryRemainingAsync(after);
            }
            if (!removed && targetDocument != null &&
                await Task.Run(() => UndoTextTarget.TrySetValue(undo.Window, undo.ProcessId, targetDocument, undo.Focus), lifetime.Token))
            {
                // The whole field can be restored to the exact pre-insertion state in one write
                // when the target exposes a writable value. Never send more Backspaces after a
                // partial batch; that is what used to remove part of the word before the text.
                if (!restoreOriginal) { Succeed(); return; }
                after = await ReadBeforeAsync(units * 3 + 16);
                removed = true;
            }
            if (!removed)
            {
                // A partial or over-eager removal is repaired from the text read above before
                // another route is tried, so the field always starts from the same insertion.
                if (!await RestoreAsync(before, after))
                {
                    await FailSafelyAsync("The text could not be put back safely", mayHaveChanged: true);
                    return;
                }
                // Route 2: select the exact insertion through UI Automation and delete that
                // selection. Selecting is not the same as typing over it: a provider can report
                // a selection that the page's editor does not actually apply, which is how the
                // raw words previously ended up after the tidy sentence.
                var target = await Task.Run(() => UndoTextTarget.TrySelect(undo.Window, undo.ProcessId, undo.Inserted, undo.Focus), lifetime.Token);
                if (target == UndoTextTarget.Result.Changed)
                {
                    await FailSafelyAsync("The text has changed since it was typed");
                    return;
                }
                if (target == UndoTextTarget.Result.Selected)
                {
                    ValidateTarget();
                    Native.SendKey(Native.VK_DELETE);
                    (after, removed) = await WaitForRemovalAsync(units * 3 + 16, 1000);
                    if (!removed)
                    {
                        // The selection is still live. WM_CLEAR is the edit control's own
                        // delete-selection command and does not use the clipboard.
                        IntPtr focused = undo.Control != IntPtr.Zero ? undo.Control : Native.FocusedControl(undo.Window);
                        Native.ClearSelection(focused);
                        (after, removed) = await WaitForRemovalAsync(units * 3 + 16, 1000);
                    }
                    if (!removed)
                    {
                        await CollapseAsync();
                        after = await ReadBeforeAsync(units * 3 + 16) ?? after;
                        if (!await RestoreAsync(before, after))
                        {
                            await FailSafelyAsync("The text could not be put back safely", mayHaveChanged: true);
                            return;
                        }
                    }
                }
            }
            // Route 3: replace the field's value with exactly the same value minus the insertion,
            // or with the raw words in its place. It works even when every editing key is ignored.
            // It is only accepted when the field can show the new value; a failed write is restored.
            if (!removed)
            {
                if (restoreOriginal)
                {
                    // Replace the remembered insertion with the raw words in one write. This has
                    // no caret dependency, so it is safe even when the field ignored every key.
                    if (await TryReplaceValueAsync()) { SucceedReplaced(); return; }
                }
                else if (await Task.Run(() => UndoTextTarget.TryRemoveValue(undo.Window, undo.ProcessId, undo.Inserted, undo.Focus), lifetime.Token))
                    removed = true;
                // In restore mode a failed write leaves the field untouched; the checks below
                // still catch a removal that an earlier route landed but could not report.
                if (!removed)
                {
                    after = await ReadBeforeAsync(units * 3 + 16);
                    if (UndoTextEdit.RemovedExactly(expected, after)) removed = true;
                    else if (after != null && after != before)
                    {
                        await CollapseAsync();
                        after = await ReadBeforeAsync(units * 3 + 16) ?? after;
                        if (!await RestoreAsync(before, after))
                        {
                            await FailSafelyAsync("The text could not be put back safely", mayHaveChanged: true);
                            return;
                        }
                    }
                }
            }
            // Route 4: the application's own undo command. Browsers group synthetic typing into
            // their edit history even when they ignore a synthetic Backspace. One press is used
            // to measure how much one undo removes, then only the remaining presses are sent.
            // Never send Ctrl+Z if the user chose plain Ctrl+Z as the dictation shortcut: that
            // would start a recording instead of undoing the field.
            bool appUndoWouldTriggerDictation = currentShortcut.Valid && currentShortcut.Key == 0x5A &&
                currentShortcut.Modifiers == Native.MOD_CONTROL;
            if (!removed && !appUndoWouldTriggerDictation)
            {
                ValidateTarget();
                Native.SendUndo();
                (after, removed) = await WaitForRemovalAsync(units * 3 + 16, 1200);
                if (!removed && after != null && UndoTextEdit.MissingSuffix(before, after) != null)
                {
                    int removedPerPress = before.Length - after.Length;
                    int remaining = after.Length - expected.Length;
                    if (removedPerPress > 0 && remaining > 0)
                    {
                        int presses = Math.Clamp((remaining + removedPerPress - 1) / removedPerPress, 1, 200);
                        for (int i = 0; i < presses; i++) Native.SendUndo();
                        await Task.Delay(80 + Math.Min(presses, 100) * 10, lifetime.Token);
                        after = await ReadBeforeAsync(units * 3 + 16);
                        removed = UndoTextEdit.RemovedExactly(expected, after);
                    }
                }
                if (!removed)
                {
                    await CollapseAsync();
                    after = await ReadBeforeAsync(units * 3 + 16) ?? after;
                    if (!await RestoreAsync(before, after))
                    {
                        await FailSafelyAsync("The text could not be put back safely", mayHaveChanged: true);
                        return;
                    }
                }
            }
            // Route 5: post the editing key to the focused child window. Some Chromium surfaces
            // drop SendInput here but still process their normal window message.
            if (!removed)
            {
                await CollapseAsync();
                after = await ReadBeforeAsync(units * 3 + 16) ?? after;
                if (!await RestoreAsync(before, after))
                {
                    await FailSafelyAsync("The text could not be put back safely", mayHaveChanged: true);
                    return;
                }
                if (undo.Control != IntPtr.Zero)
                {
                    Native.PostBackspace(undo.Control, removeUnits);
                    (after, removed) = await WaitForRemovalAsync(units * 3 + 16, 1500);
                }
                if (!removed)
                {
                    await CollapseAsync();
                    after = await ReadBeforeAsync(units * 3 + 16) ?? after;
                    if (!await RestoreAsync(before, after))
                    {
                        await FailSafelyAsync("The text could not be put back safely", mayHaveChanged: true);
                        return;
                    }
                    await FailSafelyAsync("This field would not give the text back");
                    return;
                }
            }
            await FinishAsync();
        }
        catch (TimeoutException)
        {
            // Nothing was sent: the wait gave up before the chord was released.
            ShowPill();
            SetStatus("Undo not started", "Let go of the shortcut, then undo again", PillState.Idle);
            ScheduleIdleHide();
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception)
        {
            // The edit may have landed before a later call failed. Check the field before
            // showing a failure over text that is already gone.
            if (DocumentMatches(await ReadDocumentAsync()))
            {
                await FinishAsync();
                return;
            }
            // Partial removal cannot be retried: sending the same backspaces again would eat text
            // that was never ours. Offer the original words in recovery instead.
            SaveRecovery(undo.Original, "Undo could not finish. Some text may have been removed; your original words are here to copy.", false, mayHaveTyped: true);
            undoBuffer.Clear();
        }
        ScheduleIdleHide();
    }

    private static bool EngineReady() => TranscriptionSetup.IsReady(Preferences.Load(), KeyStore.Exists);

    // What the comparison view says it transcribed with. Turbo always, large v3 when turbo is
    // refused, so saying so is accurate for every dictation.
    private string TranscribeLabel() => session.LastEngine == TranscriptionEngine.WindowsSpeech
        ? "Windows speech · offline"
        : GroqClient.DefaultModel + " · falls back to large v3";

    private void CancelProcessing(object sender, RoutedEventArgs e)
    {
        if (session.State != SessionCoordinator.Phase.Processing) return;
        // The click has to land immediately even when the request takes a moment to unwind.
        // The button stays in place, disabled, until the cancelled state replaces it.
        CancelButton.IsEnabled = false;
        System.Windows.Automation.AutomationProperties.SetName(CancelButton, "Cancelling");
        recordingCancellation?.Cancel();
    }

    private static async Task CleanupHistoryAsync()
    {
        try { await DictationHistory.CleanupAsync(Preferences.Load().HistoryDays); }
        catch { /* Retention cleanup is retried later; never interrupt dictation. */ }
    }
    private async Task SaveHistoryAsync(string raw, string result, byte[] wav, bool includeAudio, string? audioOmittedReason, Task<HistoryFieldSafety.Target?>? captured, long generation, CancellationToken token)
    {
        // Read once, now: the recording state that holds this task is cleared as soon as the
        // dictation session ends, which can happen while this save is still waiting on disk.
        string? historyApp = recordingAppName is { IsCompletedSuccessfully: true } ? recordingAppName.Result : null;
        try
        {
            if (captured is not { IsCompletedSuccessfully: true } || captured.Result == null) return;
            var target = await HistoryFieldSafety.TryAsync(() => HistoryFieldSafety.Verify(captured.Result)).WaitAsync(TimeSpan.FromSeconds(2), token);
            if (target == null || token.IsCancellationRequested) return;
            if (!await DictationHistory.RecordAsync(raw, result, wav, includeAudio, generation, historyApp, audioOmittedReason) && !token.IsCancellationRequested && recorder == null && !busy)
                SetStatus("Dictation inserted", "Could not save history", PillState.Done);
        }
        catch { if (!token.IsCancellationRequested && recorder == null && !busy) SetStatus("Dictation inserted", "Could not save history", PillState.Done); }
    }

    private void ValidateSettingsTarget()
    {
        if (settingsTargetElement != null)
            SettingsTargetGuard.Validate(settingsTargetElement, Keyboard.FocusedElement, SettingsOpen, garden?.IsActive == true);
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
            if (generation != learningGeneration || SettingsOpen) return;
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
    // This names the formatter, so it must not follow the transcription engine. An automatic
    // dictation can transcribe locally and still be tidied by the cloud formatter.
    private string ModelLabel(string model) => model == FormatterRouter.LastResort ? "Backup formatter" : model == FormatterRouter.Fallback ? "GPT-OSS 120B" : "GPT-OSS 20B";
    // Any successful dictation clears the "already reported" latch: the next failure is new
    // information and deserves its own dialog.
    private void ClearReportedProblem() => lastReportedProblem = "";

    private void SetCompletionStatus(FirstWordTimer? timer, string model, bool usedFallback)
    {
        // The user does not need to know which model answered. What they need to know is that the
        // text went out, how quickly it started, and that the target app is worth a glance.
        _ = model; _ = usedFallback;
        string detail = session.LastEngine == TranscriptionEngine.WindowsSpeech
            ? "Typed offline. Check the app: it may not show exactly as sent."
            : "Typed for you. Check the app: it may not show exactly as sent.";
        if (timer?.FirstWord is TimeSpan elapsed)
            SetStatus($"Sent · {elapsed.TotalSeconds:F1}s", detail, PillState.Done);
        else SetStatus("Sent to app", detail, PillState.Done);
    }
    // One 320 ms pulse, only on success, only when motion is allowed.
    private void Breathe()
    {
        if (!Lively.MotionAllowed) return;
        // Start from the scale that is actually on screen. A second success inside the first
        // pulse then continues from where the pill is, instead of snapping back to 1 to begin.
        double from = PillLayersScale.ScaleX;
        var up = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        up.KeyFrames.Add(new EasingDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero)) { EasingFunction = Lively.Easing() });
        up.KeyFrames.Add(new EasingDoubleKeyFrame(MotionSpec.SuccessScale, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(MotionSpec.SuccessPeakMs))) { EasingFunction = Lively.Easing() });
        up.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(MotionSpec.SuccessMs))) { EasingFunction = Lively.Easing() });
        PillLayersScale.BeginAnimation(ScaleTransform.ScaleXProperty, up);
        PillLayersScale.BeginAnimation(ScaleTransform.ScaleYProperty, up.Clone());
    }
    private readonly Stopwatch diagnosticStateTimer = Stopwatch.StartNew();
    private void SetStatus(string title, string detail) => SetStatus(title, detail, PillState.Idle);
    // The pill's appearance is decided by a state passed in, not by guessing at the words in the
    // title. Guessing worked only while the copy happened to contain triggers like "Thinking" or
    // "failed", so every reword to plainer language silently changed the animation. A state is
    // explicit, and the status text is free to be written for humans. The type itself lives in
    // PillState.cs, because the Garden reads it too.
    private void SetStatus(string title, string detail, PillState state)
    {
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
            var diagnosticState = state switch
            {
                PillState.Listening => DiagnosticKind.StateListening,
                PillState.Working => DiagnosticKind.StateWorking,
                PillState.Done => DiagnosticKind.StateDone,
                PillState.Problem => DiagnosticKind.StateProblem,
                _ => DiagnosticKind.StateIdle
            };
            Diagnostics.Record(diagnosticState, durationMs: Math.Min(diagnosticStateTimer.ElapsedMilliseconds, 3600000));
            diagnosticStateTimer.Restart();
            pillVisualState = visualState;
            if (Lively.MotionAllowed)
            {
                var motion = new DoubleAnimation(0.96, 1, TimeSpan.FromMilliseconds(MotionSpec.ReleaseMs))
                { EasingFunction = Lively.Easing(), FillBehavior = FillBehavior.Stop };
                PillScale.BeginAnimation(ScaleTransform.ScaleXProperty, motion);
                PillScale.BeginAnimation(ScaleTransform.ScaleYProperty, motion.Clone());
            }
            else
            {
                // Turning Windows animations off must stop a transition already in flight, not
                // leave the content parked at a partially scaled frame.
                PillScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                PillScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                PillScale.ScaleX = PillScale.ScaleY = 1;
            }
        }
        // The vine grows in, never pops. A seed that becomes a tendril over 240 ms reads as growth;
        // one that swaps over a single frame reads as a different icon. Reduced motion swaps it.
        double targetGrowth = listening || processing || done || problem ? 1 : 0;
        // Read the animated value before replacing the timeline, so a state change halfway through
        // a growth continues from the current stem length instead of restarting at its base value.
        double growthFrom = Bud.Growth;
        Bud.BeginAnimation(IvyBudView.GrowthProperty, null);
        Bud.Growth = targetGrowth;
        if (Lively.MotionAllowed && Bud.IsLoaded && Math.Abs(growthFrom - targetGrowth) > .01)
            Bud.BeginAnimation(IvyBudView.GrowthProperty,
                new DoubleAnimation(growthFrom, targetGrowth, TimeSpan.FromMilliseconds(MotionSpec.BudMs))
                { EasingFunction = Lively.Easing(), FillBehavior = FillBehavior.Stop });
        // The Bud shows the state as a shape; the word beside it says the same thing in text.
        // Neither is derived from the other, and neither is guessed from the status sentence.
        Bud.State = problem ? IvyBudView.BudState.Knot
            : done ? IvyBudView.BudState.Leaf
            : processing ? IvyBudView.BudState.Stem
            : listening ? IvyBudView.BudState.Grow
            : IvyBudView.BudState.Rest;
        // A state that is worth looking at gets a bigger vine: the shape says how much attention
        // it wants, so a failure is not the same size as a resting seed.
        double budScale = problem || done ? 1.0 : listening || processing ? 0.92 : 0.55;
        Bud.Width = 22 * budScale; Bud.Height = 22 * budScale;
        // A streaming preview is display-only: it replaces the secondary line while processing and
        // never reaches insertion. "Not inserted" stays in the state word so the safety message is
        // still visible; the full sentence remains in the accessible help text.
        bool showingPreview = processing && title == "Preview · not inserted" && !string.IsNullOrWhiteSpace(detail);
        StatusTitle.Text = showingPreview ? "Not inserted" : listening ? (recordingPaused ? "Paused" : "Listening") : processing ? "Working" : title;
        ProcessingDetail.Text = showingPreview ? detail : "Not inserted yet";
        ProcessingDetail.Visibility = processing ? Visibility.Visible : Visibility.Collapsed;
        ProcessingDetail.MaxWidth = showingPreview ? IslandGeometry.PreviewDetailMaxWidth : IslandGeometry.DetailMaxWidth;
        // A preview can be Arabic, Hebrew or Urdu even while the app's own labels stay English.
        // The pill's two dynamic lines follow the text instead of hugging the left edge, exactly
        // as the review and recovery windows already do.
        TextDirection.Apply(StatusTitle, StatusTitle.Text);
        TextDirection.Apply(ProcessingDetail, ProcessingDetail.Text);
        System.Windows.Automation.AutomationProperties.SetName(ProcessingDetail, showingPreview ? "Draft preview, not inserted" : "Processing detail");
        System.Windows.Automation.AutomationProperties.SetHelpText(ProcessingDetail, showingPreview ? "Draft preview, not inserted. This text is not in the target." : "Not inserted yet.");
        if (stateChanged && !listening) Lively.State(StatusTitle);
        StatusTitle.ToolTip = showingPreview ? "Draft preview, not inserted · " + detail : title + " · " + detail;
        // The mock's listening pill is the tone chip, the amber voice wave, the timer and the
        // stop: it does not repeat "Listening" in words, because the moving wave and the stop
        // button already say it. Every other state keeps the Bud and its word, which is what
        // carries working, done and needs-you without any colour at all.
        ProcessingDots.Visibility = Visibility.Collapsed;
        InputMeter.Visibility = listening && !recordingPaused ? Visibility.Visible : Visibility.Collapsed;
        Bud.Visibility = listening ? Visibility.Collapsed : Visibility.Visible;
        StatusTitle.Visibility = listening && !recordingPaused ? Visibility.Collapsed : Visibility.Visible;
        ModeChip.Visibility = listening || state == PillState.Idle ? Visibility.Visible : Visibility.Collapsed;
        ModeChipText.Text = FormattingModes.Label(Preferences.Load().FormattingMode);
        TimerChip.Visibility = listening ? Visibility.Visible : Visibility.Collapsed;
        StopButton.Visibility = listening && !currentShortcut.Hold ? Visibility.Visible : Visibility.Collapsed;
        PauseButton.Visibility = listening && !currentShortcut.Hold ? Visibility.Visible : Visibility.Collapsed;
        // Working is the one state with no visible way out. The menu has had Cancel all along;
        // the pill shows it too, so leaving does not require knowing to right-click.
        if (CancelButton != null)
        {
            CancelButton.Visibility = processing ? Visibility.Visible : Visibility.Collapsed;
            CancelButton.IsEnabled = processing;
            System.Windows.Automation.AutomationProperties.SetName(CancelButton, "Cancel processing");
        }
        RecoveryButton.Visibility = problem && pendingRecovery != null ? Visibility.Visible : Visibility.Collapsed;
        // Retry and Discard follow the buffer, never the status text: they are visible exactly
        // while a failed recording is still held and nothing else is running.
        RefreshRetryAffordances();
        RefreshUndoVisibility();
        // The Bud's rim carries the state too, but only as a second cue: the shape above already
        // differs, which is what makes this readable without colour.
        PillSurface.BorderBrush = Palette.Brush(problem ? Palette.BudDanger : Palette.BudBorder);
        PillSurface.Background = Palette.Brush(Palette.BudSurface);
        // A finished dictation gets one small breath outward and back. It is the difference between
        // "the text was typed" and "the app noticed and is pleased about it".
        if (done && !problem && stateChanged) Breathe();
        if (listening && Lively.MotionAllowed) levelTimer.Start();
        else { levelTimer.Stop(); InputMeter.Level = 0; Bud.Level = 0; }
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
        microphoneKeeper.SetPreRollEnabled(preferences.KeepMicrophoneReady && preferences.PreRollEnabled);
        microphoneKeeper.ResumePreRoll();
        if (preferences.KeepMicrophoneReady) microphoneKeeper.EnsureRunning(preferences.Microphone);
        else microphoneKeeper.Stop();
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
        microphoneKeeper.SetPreRollEnabled(saved.PreRollEnabled && saved.KeepMicrophoneReady);
        if (saved.KeepMicrophoneReady) microphoneKeeper.Start(saved.Microphone);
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
        if (recorder == null && !busy && !SettingsOpen && notificationArea != null && !MenuOpen())
        {
            idleHideTimer.Interval = after ?? IslandGeometry.RestWhenIdle;
            idleHideTimer.Start();
        }
    }
    private void PausePillRecording(object sender, RoutedEventArgs e)
    {
        if (recorder == null || busy || currentShortcut.Hold) return;
        recordingPaused = !recordingPaused;
        recorder.SetPaused(recordingPaused);
        if (recordingPaused)
        {
            recordingTimer.Stop();
            listeningStartedAt?.Stop();
            PauseGlyph.Text = "▶";
            PauseButton.ToolTip = "Resume recording";
            System.Windows.Automation.AutomationProperties.SetName(PauseButton, "Resume recording");
            SetStatus("Paused", "Microphone remains open; audio is discarded until you resume.", PillState.Listening);
        }
        else
        {
            listeningStartedAt?.Start();
            // Resume only the remaining capture time, not a fresh safety window.
            recordingTimer.Interval = TimeSpan.FromSeconds(Math.Max(.1, CaptureSafetySeconds - recorder.CapturedBytes / 32000d));
            recordingTimer.Start();
            PauseGlyph.Text = "Ⅱ";
            PauseButton.ToolTip = "Pause recording";
            System.Windows.Automation.AutomationProperties.SetName(PauseButton, "Pause recording");
            SetStatus("Listening", "Press shortcut again to finish", PillState.Listening);
        }
    }
    private void QuitPill(object sender, RoutedEventArgs e) => Application.Current.Shutdown();
    // The pill is the primary surface for a problem, and a dialog is reserved for the first
    // time a given problem appears. Pressing the shortcut again used to raise the same modal
    // on every attempt, which made a mic that was merely busy feel like the app was broken.
    private string lastReportedProblem = "";
    // When the user was told "Listening" — the moment speech (or a chime they can beat) began.
    private Stopwatch? listeningStartedAt;
    private Stopwatch? diagnosticDictationTimer;
    // m:ss; the chip is monospaced so a 9 -> 10 change
    // does not shift everything beside it.
    private string ElapsedLabel()
    {
        var elapsed = listeningStartedAt?.Elapsed ?? TimeSpan.Zero;
        return $"{(int)elapsed.TotalMinutes}:{elapsed.Seconds:00}";
    }
    private void ShowError(Exception ex, string stage)
    {
        string message = FailureDetails.Explain(ex, stage);
        SetStatus("Couldn't finish that", message, PillState.Problem);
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
    private async Task<string> TestSupportMicrophoneAsync()
    {
        if (!session.TryBegin()) return "Finish the current dictation before testing.";
        microphoneKeeper.SuspendPreRoll();
        AudioRecorder? test = null;
        bool stopped = false;
        try
        {
            var testPreferences = Preferences.Load();
            test = new AudioRecorder(testPreferences.Microphone, testPreferences.KeepMicrophoneReady ? microphoneKeeper : null);
            await test.StartAsync(lifetime.Token);
            await Task.Delay(700, lifetime.Token);
            _ = await test.StopAsync(); // Discard test audio; it is never uploaded or saved.
            stopped = true;
            Diagnostics.Record(test.SelectionFellBack ? DiagnosticKind.MicrophoneFallback : DiagnosticKind.MicrophoneOpened, DiagnosticStage.Microphone);
            return test.SelectionFellBack ? "Microphone opened using the Windows default." : "Microphone opened successfully.";
        }
        catch (Exception ex)
        {
            Diagnostics.Record(DiagnosticKind.MicrophoneFailed, DiagnosticStage.Microphone, ex);
            return "Microphone could not be opened. Check Windows permissions and your input.";
        }
        finally
        {
            // End a borrowed capture even when opening or waiting failed; otherwise the keeper
            // could continue retaining samples after the test has finished.
            if (test != null && !stopped) { try { await test.StopAsync(); } catch { } }
            test?.Dispose();
            session.Prepared(false);
            ResumeMicrophoneKeeper();
        }
    }

    // Only map the updater's known fixed messages; never copy arbitrary problem text.
    private string SafeUpdateResult()
    {
        if (!updater.Enabled) return "unavailable";
        if (!hasCompletedUpdateCheck) return "not checked yet";
        string result = updateCheckProblem == null && updater.LastCheckSucceeded ? "completed" : updater.LastProblem switch
        {
            AutomaticUpdates.RetryPausedProblem => "failed (retry paused)",
            "The update check timed out. Ivy Say keeps working." => "failed (timeout)",
            "The update service or release assets could not be reached. Check your connection and try again." => "failed (connection)",
            "The update could not be checked or verified. Ivy Say keeps working; try again later or use the official release." => "failed (check or verification)",
            _ => "failed"
        };
        return result + " at " + lastUpdateCheckUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
    }

    private static string StartupRegistrationStatus()
    {
        try { return StartupRegistration.Read().Existed ? "present" : "absent"; }
        catch { return "unavailable"; }
    }

    private void AttachSettings(SettingsView page)
    {
        settings = page;
        page.DiagnosticsRuntimeStatus = () =>
            "Dictation shortcut: " + SettingsView.ShortcutLabel(currentShortcut) + " (" + (hotkeyRegistered ? "registered" : "not registered") + ")" +
            "\nUndo shortcut: " + SettingsView.ShortcutLabel(undoShortcut) + " (" + (undoHotkeyRegistered ? "registered" : "not registered") + ")" +
            "\nAsk Ivy shortcut: " + SettingsView.ShortcutLabel(commandShortcut) + " (" + (commandHotkeyRegistered ? "registered" : "not registered") + ")" +
            "\nWindows startup registration: " + StartupRegistrationStatus() +
            "\nLast update check: " + SafeUpdateResult();
        page.DeletePreRoll = microphoneKeeper.ClearPreRoll;
        page.DisablePreRoll = () => microphoneKeeper.SetPreRollEnabled(false);
        page.TestMicrophone = TestSupportMicrophoneAsync;
        page.RefreshDiagnostics();
        page.CanCaptureShortcut = () => !busy && recorder == null && !holdSession;
        page.ShortcutCaptureChanged = CaptureChanged;
        page.ApplyShortcut = binding => ConfigureShortcut(binding);
        page.ApplyUndoShortcut = ConfigureUndoShortcut;
        page.ApplyCommandShortcut = ConfigureCommandShortcut;
        page.PreferencesSaved += (_, _) =>
        {
            var saved = Preferences.Load();
            selectionBubbleEnabled = saved.ShowSelectionBubble;
            if (!selectionBubbleEnabled) HideSelectionBubble();
            // Apply the microphone choice now: the user just changed it, and the next press
            // should use it without a restart.
            microphoneKeeper.SetPreRollEnabled(saved.PreRollEnabled && saved.KeepMicrophoneReady);
            if (saved.KeepMicrophoneReady) microphoneKeeper.Start(saved.Microphone);
            else microphoneKeeper.Stop();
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
        page.ReportRegistration(hotkeyRegistered, undoHotkeyRegistered, commandHotkeyRegistered);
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
            if (garden == null || !garden.IsVisible) ShowGarden();
            if (garden == null) return;
            garden.ShowHistoryPage();
            garden.Activate();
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
                if (onboarding) garden.BeginOnboarding();
                garden.OnboardingCompleted += (_, _) => { onboarding = false; ScheduleIdleHide(); };
                garden.DictationRequested += async (_, action) =>
                {
                    // The Garden started it, so the Bud has to be visible while it listens: a
                    // recording with no visible state is a recording the user cannot stop.
                    ShowPill();
                    idleHideTimer.Stop();
                    if (action == "stop") { if (recorder != null && !busy) await ToggleAsync(); }
                    else if (recorder == null && !busy)
                    {
                        if (!EngineReady()) { garden?.FocusKey(); return; }
                        var practice = garden;
                        if (practice == null) return;
                        practice.FocusPractice();
                        noteInsertTarget = practice.InsertPracticeText;
                        practiceInsert = true;
                        await ToggleAsync(Native.CaptureForeground());
                    }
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
                garden.OpenNotesForSnippetsRequested = () =>
                {
                    ToggleNotes();
                    notesWindow?.PromptSnippets();
                };
                garden.SettingsOpened += (_, page) => AttachSettings(page);
                garden.SettingsClosed += (_, _) => settings = null;
                garden.Closed += (_, _) =>
                {
                    // The Settings page died with the window, so the host must not keep pointing at
                    // it: a stale page would answer "is Settings open?" after it has gone.
                    garden = null;
                    settings = null;
                    Dispatcher.BeginInvoke(new Action(() => ScheduleIdleHide()));
                };
            }
            RefreshGarden();
            garden.Show();
            garden.Activate();
            // Activate() can lose the foreground race when the app was started by a sign-in
            // task or an installer. Attaching to the foreground thread makes the first-run
            // window actually arrive in front of whatever was there, instead of behind it.
            var handle = new WindowInteropHelper(garden).Handle;
            if (handle != IntPtr.Zero) Native.ActivateWindow(handle);
        }
        catch (Exception exception) { CrashGuard.Report(exception, "opening the Garden"); }
    }

    private void ShowFromSecondLaunch()
    {
        try
        {
            // Show the pill first so a hidden bar cannot remain the only surface if the Garden
            // fails to open; ShowGarden then activates the real home.
            ShowPill();
            ShowGarden();
        }
        catch (Exception exception) { CrashGuard.Report(exception, "opening Ivy Say from a second launch"); }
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
            PinToBottomEdge(center, area.Left, area.Right, area.Bottom);
            return;
        }
        // Position is on no monitor at all: come back to the bottom of the active screen.
        PinToBottomEdge(area.X + area.Width / 2.0, area.Left, area.Right, area.Bottom);
        SetStatus("Centred", $"Moved back to the bottom of your screen. Press {RecoveryAccess.MenuShortcutLabel} for the menu", PillState.Done);
    }
    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        if (!IsLoaded) return;
        EnsurePillReachable();
        // A display change can leave the surface mid-morph; settle it without animating.
        ApplyIslandShape(islandExpanded, animate: false);
    }
    // The window is a fixed box; only its horizontal position is meaningful. It floats near the
    // bottom of the working area, 24 px above the taskbar, centred on the user's anchor.
    private double islandAnchorX = double.NaN;
    private void PinToBottomEdge(double anchorCenterX) => PinToBottomEdge(anchorCenterX, SystemParameters.WorkArea);
    private void PinToBottomEdge(double anchorCenterX, System.Windows.Rect area) => PinToBottomEdge(anchorCenterX, area.Left, area.Right, area.Bottom);
    // Takes plain numbers so both the WPF work area and a WinForms screen area can be used.
    private void PinToBottomEdge(double anchorCenterX, double left, double right, double bottom)
    {
        Left = IslandGeometry.LeftForAnchor(anchorCenterX, left, right);
        islandAnchorX = Left + IslandGeometry.WindowWidth / 2;
        Top = IslandGeometry.TopFor(0, bottom);
        RememberPlacement();
    }
    // The bar came back to the middle of the screen on every launch. Moving it is a preference —
    // people put it where their cursor lives — so the position is remembered and restored.
    // Only the horizontal anchor: the vertical position is always just above the taskbar by design.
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
        if (e.ClickCount == 2) { PinToBottomEdge(SystemParameters.WorkArea.Left + SystemParameters.WorkArea.Width / 2, SystemParameters.WorkArea); return; }
        try { DragMove(); }
        catch (InvalidOperationException) { return; } // Button released between press and drag.
        PinToBottomEdge(Left + IslandGeometry.WindowWidth / 2, SystemParameters.WorkArea);
    }

    // Dynamic Island style morph. The surface's bounds are the real animated property, so
    // the shape itself grows rather than a scaled copy of it. Content cross-fades, and when
    // the island opens it arrives just after the shape, the way content is revealed once the
    // island has opened. Everything is skipped for reduced motion or high contrast.
    private bool islandExpanded;
    private bool idlePulseRunning;
    // Motion permission is owned by Lively, which also owns the deterministic test override.
    // A second copy here meant reduced-motion could settle every other surface while the pill
    // still animated, and made the morph impossible to disable in the UI smoke test.
    private double IslandContentWidth()
    {
        // Measure even while collapsed, so the island opens to the right size in one motion
        // instead of opening narrow and then widening.
        PillContent.Measure(new Size(double.PositiveInfinity, IslandGeometry.ExpandedHeight));
        return IslandGeometry.ContentWidth(PillContent.DesiredSize.Width);
    }
    // The open pill's height depends on the state: the mock's working pill is 44 px, and its
    // sent confirmation is the shorter 36 px one. Both rest on the same bottom line.
    private double PillHeight() => pillVisualState == "done" ? IslandGeometry.SentHeight : IslandGeometry.ExpandedHeight;
    private double ExpandedIslandWidth() => pillVisualState == "done"
        ? IslandGeometry.CompletionWidth(IslandContentWidth())
        : IslandGeometry.ExpandedWidth(IslandContentWidth());
    // One place decides what the surface looks like. "Settle" is the state the island must
    // converge to for the current pillVisualState; the animated path is only a transition
    // towards it, and every animation ends by re-applying it. That makes a stuck or
    // half-faded pill impossible: whatever interrupts a morph, the next layout pass or
    // state change lands back on a fully consistent shape, opacity and visibility.
    private void ApplyIslandShape(bool expanded, bool animate)
    {
        if (!expanded) HideUndoButton();
        islandExpanded = expanded;
        if (animate && Lively.MotionAllowed && IsVisible && PillSurface.IsLoaded)
        {
            double width = expanded ? ExpandedIslandWidth() : IslandGeometry.CollapsedWidth;
            StartMorph(expanded ? IslandShape.Expanded(width, PillHeight()) : IslandShape.Collapsed,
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
    // CompositionTime is the time since the compositor started, not the time since this morph
    // started. It begins at a large value, so treating it as a first delta advanced the morph by
    // the 200 ms clamp on the very first frame: the pill appeared to jump most of the way open.
    // MinValue is the "no frame has been presented yet" sentinel; the first callback only records
    // the clock, and the second one advances by the real inter-frame time.
    private TimeSpan morphTicks = TimeSpan.MinValue;
    private void StartMorph(IslandShape target, TimeSpan duration)
    {
        if (morphState is { Running: true }) morphState.Retarget(target, duration);
        else morphState = IslandMorphState.Start(CurrentShape(), target, duration);
        // Both layers are laid out and hit-test-inert for the duration; only the arriving one
        // takes clicks once the morph settles.
        PillContent.IsHitTestVisible = false;
        IslandDots.IsHitTestVisible = false;
        // Opening stops the resting pulse: two independent motions over one surface read as noise.
        if (islandExpanded)
        {
            IdleDot.BeginAnimation(UIElement.OpacityProperty, null);
            idlePulseRunning = false;
        }
        morphTicks = TimeSpan.MinValue;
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
        var now = e is RenderingEventArgs args ? args.RenderingTime
            : morphTicks == TimeSpan.MinValue ? TimeSpan.Zero : morphTicks + TimeSpan.FromMilliseconds(16);
        if (morphTicks == TimeSpan.MinValue)
        {
            // The shape is already on screen at its starting value; this callback is the clock's
            // zero, not a frame of movement.
            morphTicks = now;
            return;
        }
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
    // The pill inlines its dark palette so it can sit over any application. High contrast is the
    // one caller that gets to replace that palette: the surface becomes the system window, its
    // rim and text become the system window text, and the menu follows. Every assignment records
    // its previous value so turning high contrast off restores the design system in place.
    private readonly List<Action> highContrastRestore = new();
    internal void ApplyHighContrast(bool enabled)
    {
        if (!enabled)
        {
            foreach (Action restore in highContrastRestore) restore();
            highContrastRestore.Clear();
            return;
        }
        if (highContrastRestore.Count > 0) return;
        void Set(FrameworkElement element, DependencyProperty property, object value)
        {
            object original = element.GetValue(property);
            highContrastRestore.Add(() => element.SetValue(property, original));
            element.SetValue(property, value);
        }
        Set(PillSurface, Border.BackgroundProperty, SystemColors.WindowBrush);
        Set(PillSurface, Border.BorderBrushProperty, SystemColors.WindowTextBrush);
        foreach (TextBlock text in Descendants<TextBlock>(PillSurface)) Set(text, TextBlock.ForegroundProperty, SystemColors.WindowTextBrush);
        foreach (Button button in Descendants<Button>(PillSurface))
        {
            Set(button, Control.BackgroundProperty, SystemColors.ControlBrush);
            Set(button, Control.ForegroundProperty, SystemColors.ControlTextBrush);
            Set(button, Control.BorderBrushProperty, SystemColors.WindowTextBrush);
        }
        Set(PillMenu, Control.BackgroundProperty, SystemColors.WindowBrush);
        Set(PillMenu, Control.ForegroundProperty, SystemColors.WindowTextBrush);
        Set(PillMenu, Control.BorderBrushProperty, SystemColors.WindowTextBrush);
        foreach (MenuItem item in PillMenu.Items.OfType<MenuItem>())
        {
            Set(item, Control.ForegroundProperty, SystemColors.WindowTextBrush);
            Set(item, Control.BackgroundProperty, SystemColors.WindowBrush);
        }
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (T descendant in Descendants<T>(child)) yield return descendant;
        }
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
        // Bottom-align the surface in the fixed window as it changes height, so the resting
        // capsule and the open pill both sit on the same line above the taskbar, and the pill
        // grows upward from where the capsule was rather than drifting away from it.
        Canvas.SetTop(PillSurface, IslandGeometry.WindowHeight - IslandGeometry.WindowBottomPadding - shape.Height);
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
        double width = expanded ? ExpandedIslandWidth() : IslandGeometry.CollapsedWidth;
        var shape = expanded ? IslandShape.Expanded(width, PillHeight()) : IslandShape.Collapsed;
        ApplyShape(shape, final: true);
        PillSurface.Cursor = expanded ? AppCursors.Hand : AppCursors.Arrow;
        PillContent.IsHitTestVisible = true;
        IslandDots.IsHitTestVisible = false;
        if (!expanded) { PillContent.Visibility = Visibility.Collapsed; PillContent.Opacity = 0; IslandDots.Visibility = Visibility.Visible; IslandDots.Opacity = 1; PulseIdleDot(); }
        else
        {
            IslandDots.Visibility = Visibility.Collapsed; IslandDots.Opacity = 0;
            PillContent.Visibility = Visibility.Visible; PillContent.Opacity = 1;
            // The mark is not on screen in the open pill; ending the breath here keeps a hidden
            // element from holding a forever timeline.
            IdleDot.BeginAnimation(UIElement.OpacityProperty, null);
            idlePulseRunning = false;
        }
        PillScale.ScaleX = 1; PillScale.ScaleY = 1;
        // Re-anchor so the window's edge never drifts off screen as the surface grows.
        if (!double.IsNaN(islandAnchorX) && IsLoaded) PinToBottomEdge(islandAnchorX);
    }
    // The resting mark breathes slowly, so the app looks awake even when nothing is happening.
    // The full cycle is 2.6 s: slow enough to read as calm rather than as a notification demanding
    // attention, and the pill's opening stops it so the two motions never compete.
    private void PulseIdleDot()
    {
        if (!Lively.MotionAllowed)
        {
            IdleDot.BeginAnimation(UIElement.OpacityProperty, null);
            IdleDot.Opacity = 1;
            idlePulseRunning = false;
            return;
        }
        // SettleIsland runs after every status change. Starting a new repeating timeline each
        // time reset the breath mid-exhale, which read as a flicker on a mark that is supposed to
        // be the calmest thing in the app; one running pulse is enough.
        if (idlePulseRunning) return;
        idlePulseRunning = true;
        var breathe = new DoubleAnimation(1, MotionSpec.IdlePulseMin, TimeSpan.FromMilliseconds(MotionSpec.IdlePulseMs))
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
        // Hover/status changes must not shrink the popup placement target while the menu is open.
        if (MenuOpen() && islandExpanded && !shouldExpand) return;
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
    // A longer status text widens the open island, and a state change can shorten it (the sent
    // confirmation is 36 px), without re-running the entrance.
    private void RefreshIslandWidth()
    {
        if (!islandExpanded) return;
        double width = ExpandedIslandWidth();
        double height = PillHeight();
        if (Math.Abs(width - PillSurface.Width) < 1 && Math.Abs(height - PillSurface.Height) < 0.5)
        {
            // Same bounds, but the corner radius is still derived from the current height: a
            // status change must never be able to leave the surface boxed.
            PillSurface.CornerRadius = new CornerRadius(IslandGeometry.RadiusFor(true, PillSurface.Width, PillSurface.Height));
            return;
        }
        if (!Lively.MotionAllowed || !PillSurface.IsLoaded) { SettleIsland(); return; }
        // A status swap inside the open island only changes its bounds; it runs through the same
        // interpolator as a full morph so the outline stays a capsule while it resizes.
        StartMorph(IslandShape.Expanded(width, height), IslandGeometry.WidenDuration);
    }
}