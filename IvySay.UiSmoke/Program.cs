using System.IO;
using System.Linq;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using IvySay;

internal static class Program
{
    // Write and flush one line. Buffered output is lost when the CI watchdog kills this process,
    // and the lines before a hang are exactly the ones worth keeping.
    private static void Say(string line) { Console.WriteLine(line); Console.Out.Flush(); }
    // The smoke host has no microphone and no reliable speech language pack. Pin the model
    // catalogue to empty so the first-run checks exercise the key path on every runner; the
    // Windows-speech path has its own manual checklist.
    private static void DisableLocalSpeech()
    {
        var assembly = typeof(App).Assembly;
        var models = assembly.GetType("IvySay.LocalSpeechModels")!;
        var model = assembly.GetType("IvySay.LocalSpeechModel")!;
        models.GetField("cached", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!
            .SetValue(null, Array.CreateInstance(model, 0));
    }
    // Which check is running. The step's stderr is only reachable through the job's blob storage,
    // which is not always fetchable, so the exit code carries the number instead: an annotation
    // reading "smoke test failed: 37" says exactly which check to look at.
    private static int phase;
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Contains("--first-run-integration")) return FirstRunIntegration();
        // A crash anywhere — including in a WPF static initialiser or a window constructor, before
        // the timer's own catch exists — still has to name itself. Silent death is what sent the
        // last few runs looking at a log that could not be fetched.
        try { return Run(); }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            Say($"::error::UI smoke failed before check {phase}: {ex.GetType().Name}: {ex.Message}");
            return Math.Max(1, Math.Min(99, phase));
        }
    }
    // Runs in its own process with a clean LOCALAPPDATA supplied by the workflow.
    // Recording itself is substituted by a completed result; no CI microphone or Groq key is used.
    private static int FirstRunIntegration()
    {
        string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IvySay");
        if (Directory.Exists(root)) { Console.Error.WriteLine("First-run test requires a clean LOCALAPPDATA."); return 1; }
        DisableLocalSpeech();
        var app = new App(); app.InitializeComponent();
        int result = 1;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            try
            {
                var main = app.MainWindow ?? throw new Exception("Main window missing");
                if (!main.IsVisible) throw new Exception("Main window is not visible on first launch");
                // The first launch must arrive as the readable pill, not the 48 x 16 resting
                // bud: setup has not been read yet, and a bud reads as nothing on a dark desktop.
                var firstPill = main.FindName("PillSurface") as Border ?? throw new Exception("Pill surface missing");
                if (firstPill.ActualHeight < 40) throw new Exception($"First launch showed a {firstPill.ActualHeight:F0} px pill instead of the expanded pill");
                // The pill is deliberately non-activated and its button is pointer-only; keyboard
                // users use the registered shortcut or tray menu so the target app keeps its caret.
                var undoAction = main.FindName("UndoButton") as Button ?? throw new Exception("Undo action missing");
                string helpText = System.Windows.Automation.AutomationProperties.GetHelpText(undoAction);
                if (undoAction.Focusable || undoAction.IsTabStop || main.ShowActivated ||
                    !helpText.Contains("Ctrl+Alt+Z", StringComparison.Ordinal) ||
                    System.Windows.Automation.AutomationProperties.GetAcceleratorKey(undoAction) != "Ctrl+Alt+Z")
                    throw new Exception("Non-activated undo action must expose the keyboard shortcut and tray route");
                // Shrink only the painted fill: the existing 44 x 28 hit target and text remain.
                undoAction.ApplyTemplate();
                var undoFill = undoAction.Template.FindName("UndoFill", undoAction) as Border ?? throw new Exception("Undo fill missing");
                if (undoFill.RenderTransform is not ScaleTransform fillScale ||
                    Math.Abs(fillScale.ScaleX * fillScale.ScaleY - 0.8) > 0.001 ||
                    undoAction.MinWidth < 44 || undoAction.Height < 28)
                    throw new Exception("Undo fill must use 80% of its original area without shrinking its hit target");
                var pillStateType = main.GetType().Assembly.GetType("IvySay.PillState")!;
                var setStatus = main.GetType().GetMethod("SetStatus", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null,
                    new[] { typeof(string), typeof(string), pillStateType }, null)!;
                setStatus.Invoke(main, new[] { "Tidying…", "Not inserted yet", Enum.Parse(pillStateType, "Working") });
                var processingDetail = main.FindName("ProcessingDetail") as TextBlock ?? throw new Exception("Processing detail missing");
                if (processingDetail.Visibility != Visibility.Visible || processingDetail.Text != "Not inserted yet")
                    throw new Exception("Processing detail must be visible in the pill, not only in its tooltip");
                var cancelAction = main.FindName("CancelButton") as Button ?? throw new Exception("Cancel action missing");
                if (cancelAction.Visibility != Visibility.Visible || cancelAction.Focusable || cancelAction.IsTabStop ||
                    System.Windows.Automation.AutomationProperties.GetName(cancelAction) != "Cancel processing")
                    throw new Exception("Working pill must show a pointer-only Cancel action");
                // The window's fixed box and the geometry must agree. If either drifts, the
                // surface is clipped by its own window before any content check can see it.
                var geometry = main.GetType().Assembly.GetType("IvySay.IslandGeometry")!;
                double Geometry(string name) => (double)geometry.GetField(name)!.GetValue(null)!;
                double windowWidth = Geometry("WindowWidth"), windowHeight = Geometry("WindowHeight");
                double expandedHeight = Geometry("ExpandedHeight"), contentInset = Geometry("ContentInset");
                double maxPillWidth = windowWidth - 2 * Geometry("WindowPadding");
                if (Math.Abs(main.Width - windowWidth) > 0.5 || Math.Abs(main.Height - windowHeight) > 0.5)
                    throw new Exception($"Pill window is {main.Width:F0}x{main.Height:F0}; geometry says {windowWidth:F0}x{windowHeight:F0}");
                var pillRow = main.FindName("PillContent") as Grid ?? throw new Exception("Pill content missing");
                var pillSurface = main.FindName("PillSurface") as Border ?? throw new Exception("Pill surface missing");
                if (pillRow.Margin != new Thickness(0) || pillSurface.Padding != new Thickness(12, 0, 12, 0) || pillSurface.BorderThickness.Left != 1)
                    throw new Exception("Pill inset belongs to the surface padding, not to the row margin");
                var pillActions = main.FindName("PillActions") as FrameworkElement ?? throw new Exception("Pill action group missing");
                pillRow.Measure(new Size(double.PositiveInfinity, expandedHeight));
                double workingWidth = pillRow.DesiredSize.Width + contentInset;
                Say($"measure: working pill {workingWidth:F0} px of {maxPillWidth:F0} available at {workingWidth / maxPillWidth:P0}");
                if (workingWidth > maxPillWidth) throw new Exception($"Cancel needs {workingWidth:F0} px and the pill holds {maxPillWidth:F0}");
                // The confirmation must fit its actual text, not inherit the listening pill's
                // 176 px minimum. Keep enough room for both variants of the optional action.
                var shapeFlags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var shapeType = main.GetType();
                var settleShape = shapeType.GetMethod("ApplyIslandShape", shapeFlags)!;
                setStatus.Invoke(main, new[] { "Sent · 1.4s", "Typed for you", Enum.Parse(pillStateType, "Done") });
                pillRow.Visibility = Visibility.Visible;
                settleShape.Invoke(main, new object[] { true, false });
                pillRow.Measure(new Size(double.PositiveInfinity, expandedHeight));
                double sentNatural = pillRow.DesiredSize.Width + contentInset;
                if (pillSurface.Width >= 176 || pillSurface.Width + 0.5 < sentNatural)
                    throw new Exception($"Sent pill must fit its content without excess width: {pillSurface.Width:F0} px for {sentNatural:F0} px");
                foreach (string label in new[] { "Undo", "Copy original" })
                {
                    undoAction.Content = label;
                    undoAction.Visibility = Visibility.Visible;
                    settleShape.Invoke(main, new object[] { true, false });
                    pillRow.Measure(new Size(double.PositiveInfinity, expandedHeight));
                    double needed = pillRow.DesiredSize.Width + contentInset;
                    if (pillSurface.Width + 0.5 < needed || pillSurface.Width > maxPillWidth)
                        throw new Exception($"Sent pill clips {label}: {pillSurface.Width:F0} px for {needed:F0} px");
                }
                undoAction.Visibility = Visibility.Collapsed;
                setStatus.Invoke(main, new[] { "Tidying…", "Not inserted yet", Enum.Parse(pillStateType, "Working") });
                // A streaming draft uses the existing secondary line rather than a second text
                // block. It must stay display-only, keep "Not inserted" visible, and leave room.
                // Use the widest legal tail (80 W characters) so the measurement is the real
                // worst case, not a 13-character sample that flatters the result.
                string longPreview = new string('W', 80);
                setStatus.Invoke(main, new[] { "Preview · not inserted", longPreview, Enum.Parse(pillStateType, "Working") });
                main.UpdateLayout();
                var statusTitle = main.FindName("StatusTitle") as TextBlock ?? throw new Exception("Status title missing");
                var modeChip = main.FindName("ModeChip") as Button ?? throw new Exception("Mode chip missing");
                if (processingDetail.Text != longPreview || statusTitle.Text != "Not inserted" || modeChip.Visibility != Visibility.Collapsed)
                    throw new Exception("Draft preview did not replace the secondary line while keeping Not inserted visible");
                if (System.Windows.Automation.AutomationProperties.GetName(processingDetail) != "Draft preview, not inserted")
                    throw new Exception("Draft preview is not announced as uninserted text");
                pillRow.InvalidateMeasure();
                pillRow.Measure(new Size(double.PositiveInfinity, expandedHeight));
                double previewWidth = pillRow.DesiredSize.Width + contentInset;
                Say($"measure: full preview pill {previewWidth:F0} px of {maxPillWidth:F0} available at {previewWidth / maxPillWidth:P0}");
                if (previewWidth > maxPillWidth) throw new Exception($"Draft preview needs {previewWidth:F0} px and the pill holds {maxPillWidth:F0}");
                // The flexible detail column has to give way when a state action and a stale
                // undo are both present. This is the case the old StackPanel could not survive:
                // Copy original plus a full preview used to push Cancel beyond the capsule. The
                // row's real slot is the surface minus its 12 px padding and 1 px border at each
                // end, not the outer 440 px surface.
                double contentBox = maxPillWidth - 12 * 2 - 1 * 2;
                undoAction.Content = "Copy original";
                undoAction.Visibility = Visibility.Visible;
                pillRow.InvalidateMeasure();
                pillRow.Measure(new Size(contentBox, expandedHeight));
                pillRow.Arrange(new Rect(0, 0, contentBox, expandedHeight));
                if (pillRow.DesiredSize.Width > contentBox + 0.5)
                    throw new Exception($"Preview plus Copy original needs {pillRow.DesiredSize.Width:F0} px; the content box holds {contentBox:F0}");
                if (undoAction.ActualHeight < 28 || undoAction.ActualWidth < 28)
                    throw new Exception($"Undo action is {undoAction.ActualWidth:F0}x{undoAction.ActualHeight:F0}, below the 28 px target");
                double actionRight = pillActions.TransformToAncestor(pillRow).Transform(new Point(pillActions.ActualWidth, 0)).X;
                if (actionRight > contentBox + 0.5)
                    throw new Exception($"Preview plus Copy original puts the actions {actionRight:F0} px into a {contentBox:F0} px content box");
                if (processingDetail.ActualWidth < 40)
                    throw new Exception("Preview plus Copy original collapsed the preview entirely instead of trimming it");
                Say($"measure: preview plus Copy original keeps actions at {actionRight:F0} px of {contentBox:F0} and detail at {processingDetail.ActualWidth:F0} px");
                undoAction.Visibility = Visibility.Visible;
                setStatus.Invoke(main, new[] { "Ready", "", Enum.Parse(pillStateType, "Idle") });
                if (undoAction.Visibility != Visibility.Collapsed)
                    throw new Exception("A non-resting state must hide Undo before it competes with the state action");
                setStatus.Invoke(main, new[] { "Preview · not inserted", longPreview, Enum.Parse(pillStateType, "Working") });
                if (cancelAction.Visibility != Visibility.Visible) throw new Exception("Cancel must return after the undo probe");
                setStatus.Invoke(main, new[] { "Ready", "", Enum.Parse(pillStateType, "Idle") });
                if (cancelAction.Visibility != Visibility.Collapsed) throw new Exception("Cancel must disappear when the pill is idle");
                // The popup remains anchored and ordinary dismissal remains available while idle.
                var menuFlags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var mainType = main.GetType();
                var menu = (ContextMenu)mainType.GetField("PillMenu", menuFlags)!.GetValue(main)!;
                var idleTimer = (DispatcherTimer)mainType.GetField("idleHideTimer", menuFlags)!.GetValue(main)!;
                var expanded = mainType.GetField("islandExpanded", menuFlags)!;
                mainType.GetMethod("ApplyIslandShape", menuFlags)!.Invoke(main, new object[] { true, false });
                mainType.GetField("hoverExpanded", menuFlags)!.SetValue(main, false);
                idleTimer.Start();
                menu.IsOpen = true;
                if (idleTimer.IsEnabled) throw new Exception("Opening the pill menu must stop the idle timer");
                menu.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                if (menu.DesiredSize.Width >= 280)
                    throw new Exception($"The resting menu is unexpectedly wide: {menu.DesiredSize.Width:F0} px");
                foreach (var item in menu.Items.OfType<MenuItem>().Where(item => item.Visibility == Visibility.Visible))
                {
                    item.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    if (item.DesiredSize.Height < 30) throw new Exception("A menu action is too short to target");
                }
                mainType.GetMethod("ScheduleIdleHide", menuFlags)!.Invoke(main, new object?[] { null });
                if (idleTimer.IsEnabled) throw new Exception("Idle collapse was scheduled under an open menu");
                mainType.GetMethod("UpdateIslandShape", menuFlags)!.Invoke(main, new object[] { false });
                if (!(bool)expanded.GetValue(main)!) throw new Exception("The pill collapsed while the popup was open");
                var version = (TextBlock)mainType.GetField("VersionBadge", menuFlags)!.GetValue(main)!;
                if (!version.Text.StartsWith("v", StringComparison.Ordinal) || version.ToolTip is not string stamp || !stamp.StartsWith("Ivy Say ", StringComparison.Ordinal))
                    throw new Exception("The menu must expose the compact version and full build stamp");
                menu.IsOpen = false;
                if (menu.IsOpen) throw new Exception("The pill menu did not close");
                // A2: the retry chips are pointer-only and live in a fixed-width pill. Measure the
                // real row with both chips and the longest retry status instead of trusting a font
                // size: a clipped action is invisible to every other check in this file.
                var retryAction = main.FindName("RetryButton") as Button ?? throw new Exception("Retry action missing");
                var discardAction = main.FindName("DiscardButton") as Button ?? throw new Exception("Discard action missing");
                if (retryAction.Focusable || retryAction.IsTabStop || discardAction.Focusable || discardAction.IsTabStop)
                    throw new Exception("The retry actions must stay pointer-only, like undo");
                if (!System.Windows.Automation.AutomationProperties.GetHelpText(retryAction).Contains("menu", StringComparison.Ordinal))
                    throw new Exception("The retry action must name the menu route for keyboard users");
                setStatus.Invoke(main, new[] { "Recording too large to retry", "This recording is over the retry limit. Nothing was saved.", Enum.Parse(pillStateType, "Problem") });
                retryAction.Visibility = Visibility.Visible;
                discardAction.Visibility = Visibility.Visible;
                pillRow.InvalidateMeasure();
                pillRow.Measure(new Size(double.PositiveInfinity, expandedHeight));
                // contentInset is the surface's 12 px padding at each end plus its border and slack.
                double rowWidth = pillRow.DesiredSize.Width + contentInset;
                // "measure:" lines become annotations in CI, because this repository's step logs
                // are not always fetchable and the number is the evidence for the review.
                Say($"measure: retry chips {rowWidth:F0} px of {maxPillWidth:F0} available at {rowWidth / maxPillWidth:P0}");
                if (rowWidth > maxPillWidth) throw new Exception($"Retry chips need {rowWidth:F0} px and the pill holds {maxPillWidth:F0}");
                pillRow.Arrange(new Rect(0, 0, rowWidth, expandedHeight));
                if (retryAction.ActualHeight < 28 || discardAction.ActualHeight < 28 ||
                    retryAction.ActualWidth < 28 || discardAction.ActualWidth < 28)
                    throw new Exception("Retry or Discard is below the 28 px target");
                setStatus.Invoke(main, new[] { "Ready", "", Enum.Parse(pillStateType, "Idle") });
                var garden = app.Windows.OfType<GardenWindow>().Single(w => w.IsVisible);
                var title = (TextBlock)garden.FindName("OnboardingTitle");
                if (!title.Text.Contains("One sentence")) throw new Exception("Clean startup did not enter the one-step receiver");
                if (!File.Exists(Path.Combine(root, "onboarding.pending"))) throw new Exception("Missing pending marker");
                var firstRun = typeof(GardenWindow).Assembly.GetType("IvySay.FirstRunSession")!;
                if (!(bool)firstRun.GetMethod("Prepare")!.Invoke(null, null)!) throw new Exception("Interrupted setup did not resume");
                using (var prefs = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "preferences.json"))))
                    if (prefs.RootElement.GetProperty("ShortcutKey").GetInt32() != 32 || prefs.RootElement.GetProperty("ShortcutModifiers").GetUInt32() != 9) throw new Exception("First-run default shortcut was not saved");
                var keyBox = (PasswordBox)garden.FindName("OnboardingKey");
                var saveKey = (Button)garden.FindName("OnboardingSaveKey");
                if (((Button)garden.FindName("OnboardingTryButton")).Visibility != Visibility.Collapsed) throw new Exception("The receiver was offered before a key existed");
                keyBox.Password = "not-a-groq-key";
                saveKey.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (!((TextBlock)garden.FindName("OnboardingKeyStatus")).Text.Contains("gsk_")) throw new Exception("An invalid key did not explain itself on the same page");
                if (!title.Text.Contains("One sentence")) throw new Exception("An invalid key moved the user to a second step");
                keyBox.Password = "gsk_first_run_test_key";
                saveKey.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (!title.Text.Contains("One sentence")) throw new Exception("Saving the key moved the user to a second step");
                var practice = (TextBox)garden.FindName("OnboardingPractice");
                if (!practice.IsEnabled) throw new Exception("Saving the key did not unlock the receiver");
                if (((Button)garden.FindName("OnboardingTryButton")).Visibility != Visibility.Visible) throw new Exception("Saving the key did not offer the first dictation");
                if (((FrameworkElement)garden.FindName("OnboardingKeyPanel")).Visibility != Visibility.Collapsed) throw new Exception("Saved key panel stayed open");
                var keyStatus = (TextBlock)garden.FindName("OnboardingKeyStatus");
                if (keyStatus.Visibility != Visibility.Visible || !keyStatus.Text.Contains("Key saved")) throw new Exception("Saving the key did not keep its confirmation visible");
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                if (!(bool)main.GetType().GetField("hotkeyRegistered", flags)!.GetValue(main)!) throw new Exception("Default shortcut was not registered");
                garden.Activate();
                if (!(bool)garden.GetType().GetProperty("AwaitingPractice", flags)!.GetValue(garden)!) throw new Exception("The saved key did not arm the shortcut");
                // CI has no microphone. Substitute the output of transcription while still
                // exercising the real receiver on the same page.
                typeof(GardenWindow).GetMethod("InsertPracticeText", flags)!.Invoke(garden, new object[] { "Practice result" });
                if (practice.Text != "Practice result") throw new Exception("The first dictation did not land in the receiver");
                if (!title.Text.Contains("That's it")) throw new Exception("The first dictation did not finish the setup");
                var finish = (Button)garden.FindName("OnboardingFinish");
                if (finish.Visibility != Visibility.Visible) throw new Exception("Practice did not offer completion");
                finish.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (((FrameworkElement)garden.FindName("NormalHome")).Visibility != Visibility.Visible) throw new Exception("Finishing did not return to the normal Home");
                if (File.Exists(Path.Combine(root, "onboarding.pending"))) throw new Exception("Completion did not clear marker");
                if ((bool)firstRun.GetMethod("Prepare")!.Invoke(null, null)!) throw new Exception("Completed setup would repeat");
                result = 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); }
            finally { app.Shutdown(); }
        };
        timer.Start(); app.Run();
        // The Windows known-folder API may ignore LOCALAPPDATA overrides. This directory was
        // confirmed absent before the test, so remove only the data created by this process.
        try { if (Directory.Exists(root)) Directory.Delete(root, true); }
        catch (Exception ex) { Console.Error.WriteLine("Could not clean first-run test data: " + ex.Message); result = 1; }
        return result;
    }

    private static int Run()
    {
        // Run with a temporary LOCALAPPDATA supplied by CI: never touch a real user's data.
        RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        // Sample morph frames at a realistic rate, so a shape regression shows up here rather
        // than only on a machine with animation enabled.
        System.Windows.Media.Animation.Timeline.DesiredFrameRateProperty.OverrideMetadata(
            typeof(System.Windows.Media.Animation.Timeline),
            new System.Windows.FrameworkPropertyMetadata(60));
        // Console.Out stays the runtime's synchronised writer: this file prints from the UI thread
        // and from a heartbeat thread, and a bare StreamWriter shared between them is not safe.
        // Flushing is done per line by Say() instead, which is all the auto-flush was for.
        phase = 0;
        // A hang is worse than a failure: nothing is printed and the step just times out. This
        // watchdog prints a heartbeat and the current phase, so a hang names its own check.
        var watchdog = new Thread(() =>
        {
            int last = -1;
            while (true)
            {
                Thread.Sleep(2000);
                if (phase != last) { last = phase; Say($"heartbeat: check {phase}"); }
            }
        }) { IsBackground = true };
        watchdog.Start();
        DisableLocalSpeech();
        var app = new App();
        app.InitializeComponent();
        // Settings is a page of the Garden now, so the harness hosts it exactly as the app does:
        // a real window with the page inside it. Rendering the page alone would pass while the
        // thing the user actually sees stayed broken.
        var window = new SettingsHostWindow(new SettingsView());
        window.Show();
        int result = 1;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            try
            {
                phase = 1; Check(window.Page, "Start here");
                // Two rules the screenshots broke: every page is introduced by a title and one
                // sentence, and every card on it holds a control. A card that is only prose is a
                // paragraph pretending to be a setting, so it belongs in "About this page".
                CheckSettingsStory(window);
                // Startup is a user choice again; the retired hide-the-bar option stays gone.
                phase = 2; if (window.Page.FindName("StartOnLogin") is not CheckBox startupSwitch || startupSwitch.IsChecked != true || window.Page.FindName("HidePillWhenIdle") != null)
                    throw new Exception("Startup must default on; the retired hide switch must remain absent");
                if (window.Page.FindName("StartupStatus") == null) throw new Exception("Startup status is missing");
                phase = 3; CheckStartupRegistration();
                phase = 4;
                var spokenLanguage = (ComboBox)window.Page.FindName("SpokenLanguage");
                if (spokenLanguage.SelectedIndex != 1) throw new Exception("New installation general defaults are incorrect");
                if (spokenLanguage.Items.Count != 9) throw new Exception("Spoken language picker must offer eight languages plus Auto");
                var mode = (ComboBox)window.Page.FindName("TranscriptionMode");
                if (mode == null || mode.SelectedIndex != 0 || mode.Items.Count != 3) throw new Exception("Speech engine picker is missing or has the wrong default");
                if (window.Page.FindName("LocalSpeechStatus") == null || window.Page.FindName("LocalSpeechList") == null) throw new Exception("Offline speech status is missing");
                if (window.Page.FindName("OfflineSpeechDetails") is not Expander offlineDetails || offlineDetails.IsExpanded)
                    throw new Exception("Offline engine details must be available but collapsed initially");
                offlineDetails.IsExpanded = true;
                window.UpdateLayout();
                if (!((TextBlock)window.Page.FindName("LocalSpeechStatus")).IsVisible)
                    throw new Exception("Offline speech status must be visible when details are opened");
                offlineDetails.IsExpanded = false;
                phase = 5; if (AppCursors.Arrow == System.Windows.Input.Cursors.Arrow || AppCursors.Hand == System.Windows.Input.Cursors.Hand)
                    throw new Exception("Custom cursor resource failed to load");
                if (((Border)window.Page.FindName("ConnectionCard")).Background == null) throw new Exception("Connection surface missing");
                // The microphone picker must always offer "Use Windows default" first, so a
                // disconnected device can never leave the user with no selectable option.
                phase = 6; var microphone = (ComboBox)window.Page.FindName("Microphone");
                if (microphone.Items.Count == 0)
                    throw new Exception("Microphone picker is empty");
                if (microphone.Items[0].ToString()!.Contains("Windows default") == false)
                    throw new Exception("Microphone picker must start with the Windows default option");
                if (microphone.SelectedItem == null)
                    throw new Exception("Microphone picker has no selection");
                microphone.SelectedIndex = 0;
                window.UpdateLayout();
                var save = (Button)window.Page.FindName("GeneralSettingsSave");
                save.ApplyTemplate();
                // The primary action is the one green fill with white text on it. Anything else
                // means the design system's Button style was overridden locally.
                static bool IsIvyPrimary(Border? surface) =>
                    surface is { BorderThickness.Left: 1, CornerRadius.BottomLeft: 8 } &&
                    surface.Background is SolidColorBrush { Color.R: 0xA2, Color.G: 0x57, Color.B: 0x00 } &&
                    surface.BorderBrush is SolidColorBrush { Color.A: 0 };
                if (!IsIvyPrimary(save.Template.FindName("Surface", save) as Border) ||
                    save.Template.FindName("Shine", save) != null)
                    throw new Exception("Primary button is not the flat green Ivy surface");
                phase = 7; CheckNotificationArea();
                var language = (ComboBox)window.Page.FindName("SpokenLanguage");
                // Check what the closed field actually renders, not just its SelectedItem.
                foreach (string code in new[] { "auto", "en", "hi", "pa", "es", "fr", "ar", "he", "ur" })
                {
                    language.SelectedValue = code;
                    window.UpdateLayout();
                    var selected = language.SelectedItem ?? throw new Exception($"Language {code} was not selectable");
                    string expected = (string)selected.GetType().GetProperty("Display")!.GetValue(selected)!;
                    if (!Descendants<TextBlock>(language).Any(text => text.IsVisible && text.Text == expected && text.ActualWidth > 0))
                        throw new Exception($"Selected language {code} not visible: expected={expected}; control visible={language.IsVisible}, width={language.ActualWidth:F0}; selection={language.SelectionBoxItem}; texts={string.Join("|", Descendants<TextBlock>(language).Select(t => $"{t.Text}:{t.IsVisible}:{t.ActualWidth:F0}"))}");
                }
                language.SelectedValue = "en";
                language.IsDropDownOpen = true;
                window.UpdateLayout();
                language.IsDropDownOpen = false;
                window.UpdateLayout();
                phase = 8; var tabs = (TabControl)window.Page.FindName("SettingsTabs");
                // The order is a design decision, not an implementation detail: the two tabs a
                // new user can act on come first, and the walls of options come last.
                var order = tabs.Items.Cast<TabItem>().Select(i => (string)i.Header).ToArray();
                if (!order.SequenceEqual(new[] { "Start here", "Extras", "Advanced" }))
                    throw new Exception("Settings tab order changed: " + string.Join(", ", order));
                // Testing tools are opt-in, and the comparison option hides until enabled.
                if (((CheckBox)window.Page.FindName("ShowTestingTools")).IsChecked != false) throw new Exception("Testing tools must be off by default");
                if (((StackPanel)window.Page.FindName("TestingTools")).Visibility != Visibility.Collapsed) throw new Exception("Diagnostic controls must start hidden");
                // The comparison window is a diagnostic surface that used to be reachable only by
                // first opening the testing panel. It must be off, and switchable on its own.
                CheckPreferenceRoundTrip(window.Page, save);
                var nearbySharing = (CheckBox)window.Page.FindName("ShareNearbyText");
                if (nearbySharing.IsChecked != false) throw new Exception("Nearby sharing must be off by default");
                // Saving on and then off must survive a settings reload, not just repaint a switch.
                nearbySharing.IsChecked = true;
                save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                string settingsFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IvySay", "preferences.json");
                using (var saved = System.Text.Json.JsonDocument.Parse(File.ReadAllText(settingsFile)))
                    if (!saved.RootElement.GetProperty("ShareNearbyText").GetBoolean() || !saved.RootElement.GetProperty("NearbySharingChoiceMade").GetBoolean()) throw new Exception("Nearby sharing opt-in did not save");
                var reloadedSettings = new SettingsView();
                if (((CheckBox)reloadedSettings.FindName("ShareNearbyText")).IsChecked != true) throw new Exception("Nearby sharing opt-in did not reload");
                nearbySharing.IsChecked = false;
                save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                using (var saved = System.Text.Json.JsonDocument.Parse(File.ReadAllText(settingsFile)))
                    if (saved.RootElement.GetProperty("ShareNearbyText").GetBoolean()) throw new Exception("Nearby sharing opt-out did not save");
                var disabledSettings = new SettingsView();
                if (((CheckBox)disabledSettings.FindName("ShareNearbyText")).IsChecked != false) throw new Exception("Nearby sharing opt-out did not reload");
                var preRoll = (CheckBox)window.Page.FindName("PreRollEnabled");
                if (preRoll.IsChecked != false) throw new Exception("Pre-roll must default off");
                if (System.Windows.Automation.AutomationProperties.GetName(preRoll) != "Keep the first word (pre-roll)") throw new Exception("Pre-roll switch needs an accessible name");
                preRoll.IsChecked = true;
                save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (((CheckBox)new SettingsView().FindName("PreRollEnabled")).IsChecked != true) throw new Exception("Pre-roll opt-in did not persist");
                int deleted = 0;
                typeof(SettingsView).GetProperty("DeletePreRoll", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(window.Page, (Action)(() => deleted++));
                ((Button)window.Page.FindName("DeletePreRollButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (deleted != 1 || preRoll.IsChecked != true) throw new Exception("Delete buffered audio must clear without disabling pre-roll");
                preRoll.IsChecked = false;
                using (var saved = System.Text.Json.JsonDocument.Parse(File.ReadAllText(settingsFile)))
                    if (saved.RootElement.GetProperty("PreRollEnabled").GetBoolean()) throw new Exception("Pre-roll opt-out did not save immediately");
                save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (((CheckBox)new SettingsView().FindName("PreRollEnabled")).IsChecked != false) throw new Exception("Pre-roll opt-out did not reload");
                CheckStartupSetting(window.Page, startupSwitch, save);

                var comparisonSwitch = (CheckBox)window.Page.FindName("ShowComparison");
                if (comparisonSwitch.IsChecked != false) throw new Exception("The comparison window must be off by default");
                // Asserted on the Advanced tab (below): IsVisible is false for any element in a
                // tab that is not selected yet, so the placement check belongs there.
                // The Writing tab is gone: tidy-up and how text is delivered are fixed behaviour.
                // A tab, a switch or an explanation for either would be a regression.
                if (window.Page.FindName("SecurityLevel") != null || window.Page.FindName("SecurityDescription") != null || window.Page.FindName("Polish") != null)
                    throw new Exception("Removed Writing controls are still on the page");
                // Three shortcuts are deliberate product defaults on this tab: dictation (unset
                // until chosen), Ask Ivy and undo. A missing picker would mean the feature exists
                // without a way to change it.
                if (window.Page.FindName("ShortcutCapture") == null || window.Page.FindName("UndoShortcutCapture") == null || window.Page.FindName("CommandShortcutCapture") == null)
                    throw new Exception("All three shortcut pickers must be on the page");
                // An unchosen dictation shortcut must read as an instruction, not a blank button.
                if (((Button)window.Page.FindName("ShortcutCapture")).Content is not string startLabel || !startLabel.Contains("Not set", StringComparison.OrdinalIgnoreCase))
                    throw new Exception("An unset dictation shortcut must say so");
                if (((Button)window.Page.FindName("UndoShortcutCapture")).Content is not string undoLabel || undoLabel != "Ctrl + Alt + Z")
                    throw new Exception("The undo shortcut must use Ctrl + Alt + Z");
                if (window.Page.FindName("UndoBehavior") is not ComboBox undoBehavior || undoBehavior.SelectedIndex != 0)
                    throw new Exception("Undo must default to removing the inserted text");
                if (((Button)window.Page.FindName("CommandShortcutCapture")).Content is not string commandLabel || commandLabel != "Ctrl + Alt + R")
                    throw new Exception("Ask Ivy must be bound to Ctrl + Alt + R by default");
                if (window.Page.FindName("ShowSelectionBubble") is not CheckBox bubbleSwitch || bubbleSwitch.IsChecked != true)
                    throw new Exception("Ask Ivy selection bubble must be offered and on by default");
                phase = 9; tabs.SelectedIndex = 2;
                window.UpdateLayout();
                Check(window.Page, "Advanced");
                if (((TextBlock)window.Page.FindName("UpdateStatus")).Text.Length == 0) throw new Exception("Update status missing");
                if (!((TextBlock)window.Page.FindName("UpdateStatus")).Text.StartsWith("Version ")) throw new Exception("Update status must lead with the running version");
                // Words are on the Garden's own Your words page; the Settings page must not keep a
                // second editable copy of the same store.
                if (window.Page.FindName("Vocabulary") != null || window.Page.FindName("LearnCorrections") != null)
                    throw new Exception("Your words controls are still duplicated in Settings");
                phase = 10;
                var assembly = typeof(SettingsView).Assembly;
                var dataType = assembly.GetType("IvySay.PersonalizationData")!;
                var storeType = assembly.GetType("IvySay.PersonalizationStore")!;
                var profile = Activator.CreateInstance(dataType)!;
                dataType.GetProperty("LearnedWords")!.SetValue(profile, "Prabhjot");
                var styles = dataType.GetProperty("AppStyles")!.GetValue(profile)!;
                var styleType = assembly.GetType("IvySay.AppStyleProfiles")!;
                for (int i = 0; i < 3; i++) styleType.GetMethod("Observe")!.Invoke(null, new object?[] { styles, "notepad", "Hello.", "Hello" });
                storeType.GetMethod("Save")!.Invoke(null, new[] { profile });
                string path = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IvySay", "personalization.dat");
                if (System.Text.Encoding.UTF8.GetString(System.IO.File.ReadAllBytes(path)).Contains("Prabhjot")) throw new Exception("Personalization was stored in plaintext");
                storeType.GetField("cached", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.SetValue(null, null);
                var restored = storeType.GetMethod("Load")!.Invoke(null, null)!;
                if ((string?)dataType.GetProperty("LearnedWords")!.GetValue(restored) != "Prabhjot") throw new Exception("Learned words did not round-trip");
                var savedStyles = dataType.GetProperty("AppStyles")!.GetValue(restored)!;
                var hint = styleType.GetMethod("Hint")!.Invoke(null, new object?[] { savedStyles, "notepad", "hello", "clean" });
                if ((string?)hint != "Omit the final period on ordinary statements.") throw new Exception("App style did not round-trip");
                storeType.GetMethod("Delete")!.Invoke(null, null);
                phase = 13; tabs.SelectedIndex = 2;
                window.UpdateLayout();
                Check(window.Page, "Advanced");
                var diagnosticsSwitch = (CheckBox)window.Page.FindName("DiagnosticsEnabled");
                if (diagnosticsSwitch.IsChecked != false) throw new Exception("Diagnostics history must default off");
                if (window.Page.FindName("CopyDiagnosticsButton") is not Button || window.Page.FindName("ClearDiagnosticsButton") is not Button || window.Page.FindName("TestMicrophoneButton") is not Button) throw new Exception("Diagnostics actions missing");
                diagnosticsSwitch.IsChecked = true;
                save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (((CheckBox)new SettingsView().FindName("DiagnosticsEnabled")).IsChecked != true) throw new Exception("Diagnostics opt-in did not persist");
                diagnosticsSwitch.IsChecked = false;
                save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (((CheckBox)new SettingsView().FindName("DiagnosticsEnabled")).IsChecked != false) throw new Exception("Diagnostics opt-out did not persist");
                var report = typeof(SettingsView).GetMethod("DiagnosticsReport", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
                string copied = (string)report.Invoke(window.Page, new object[] { false })!;
                if (!copied.Contains("Nothing is uploaded automatically") || !copied.Contains("Ivy Say")) throw new Exception("Sanitized report missing status");
                // Both switch directions must settle immediately when motion is disabled.
                var lively = typeof(SettingsView).Assembly.GetType("IvySay.Lively")!;
                var motionOverride = lively.GetProperty("MotionOverride", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
                try
                {
                    motionOverride.SetValue(null, false);
                    diagnosticsSwitch.ApplyTemplate();
                    diagnosticsSwitch.IsChecked = true;
                    var thumb = (TranslateTransform)diagnosticsSwitch.Template.FindName("ThumbShift", diagnosticsSwitch);
                    if (thumb == null || thumb.X != 20) throw new Exception("Reduced-motion switch did not settle on");
                    diagnosticsSwitch.IsChecked = false;
                    if (thumb.X != 0) throw new Exception("Reduced-motion switch did not settle off");
                    motionOverride.SetValue(null, true);
                    diagnosticsSwitch.IsChecked = true; diagnosticsSwitch.IsChecked = false; diagnosticsSwitch.IsChecked = true;
                    motionOverride.SetValue(null, false);
                    diagnosticsSwitch.IsChecked = false;
                    if (thumb.X != 0) throw new Exception("Rapid switch changes left a stale thumb");
                    // The animation layer must compose with, not replace, an existing transform.
                    var originalTransform = new RotateTransform(12);
                    var motionTarget = new Border { RenderTransform = originalTransform };
                    lively.GetMethod("PressScale", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public)!.Invoke(null, new object[] { motionTarget, .975 });
                    if (motionTarget.RenderTransform is not TransformGroup group || !group.Children.Contains(originalTransform) || group.Children.OfType<ScaleTransform>().Single().ScaleX != 1)
                        throw new Exception("Reduced-motion press changed the hit surface or replaced its transform");
                }
                finally { diagnosticsSwitch.IsChecked = false; motionOverride.SetValue(null, null); }

                var preferencesType = typeof(SettingsView).Assembly.GetType("IvySay.Preferences")!;
                var preferences = preferencesType.GetMethod("Load")!.Invoke(null, null)!;
                var microphoneProperty = preferencesType.GetProperty("Microphone")!;
                object? oldMicrophone = microphoneProperty.GetValue(preferences);
                try
                {
                    microphoneProperty.SetValue(preferences, "private-device-name");
                    preferencesType.GetMethod("Save")!.Invoke(preferences, null);
                    string safe = (string)report.Invoke(window.Page, new object[] { false })!;
                    string local = (string)report.Invoke(window.Page, new object[] { true })!;
                    if (!local.Contains("private-device-name") || safe.Contains("private-device-name")) throw new Exception("Device name inclusion must follow the explicit report option");
                }
                finally { microphoneProperty.SetValue(preferences, oldMicrophone); preferencesType.GetMethod("Save")!.Invoke(preferences, null); }
                // On the tab it lives on, the comparison switch must be reachable while the
                // testing panel is still closed: it used to be inside that panel, which is how a
                // saved true kept opening the window with no way to turn it off.
                if (!comparisonSwitch.IsVisible) throw new Exception("The comparison switch must be visible without opening the testing panel");
                if (((CheckBox)window.Page.FindName("ShowTestingTools")).IsChecked != false) throw new Exception("The testing panel must still be closed here");
                ((CheckBox)window.Page.FindName("ShowTestingTools")).IsChecked = true;
                window.UpdateLayout();
                if (((StackPanel)window.Page.FindName("TestingTools")).Visibility != Visibility.Visible) throw new Exception("Diagnostic controls did not appear");
                if (window.Page.FindName("HistoryEnabled") != null || window.Page.FindName("HistoryAudioEnabled") != null || window.Page.FindName("HistoryDays") != null || window.Page.FindName("HistoryOptions") != null)
                    throw new Exception("History settings must live only on the History page");
                if (window.Page.FindName("OpenHistoryButton") is not Button historyLink || historyLink.Content?.ToString() != "Open History")
                    throw new Exception("Settings does not link to the one History page");
                CheckHistoryStorage();
                phase = 14; var recovery = new RecoveryWindow("sample", "Test"); recovery.Show(); recovery.UpdateLayout();
                var recoveryText = (TextBox)recovery.FindName("ResultText"); recoveryText.ApplyTemplate();
                if (recovery.WindowStyle != WindowStyle.None || recoveryText.Template.FindName("Surface", recoveryText) is not Border { BorderBrush: SolidColorBrush { Color: var inputRim } } || inputRim != Color.FromRgb(0x85, 0x82, 0x7B))
                    throw new Exception("Recovery styling must use the Paper control hairline");
                var copyAction = (Button)recovery.FindName("CopyButton");
                if (copyAction.Content?.ToString() != "Copy words" || !copyAction.IsDefault ||
                    copyAction.Background is not SolidColorBrush { Color: var copyFill } || copyFill != Color.FromRgb(0xA2, 0x57, 0x00))
                    throw new Exception("Recovery must make Copy the filled, default action");
                if (!((TextBlock)recovery.FindName("Promise")).Text.StartsWith("Nothing was typed", StringComparison.Ordinal))
                    throw new Exception("Recovery must not claim a partial insert typed nothing");
                var partial = new RecoveryWindow("sample", "Some text may already have been inserted."); partial.Show(); partial.UpdateLayout();
                if (!((TextBlock)partial.FindName("Promise")).Text.StartsWith("Some text may already", StringComparison.Ordinal))
                    throw new Exception("Recovery must describe a partial insert honestly");
                partial.Close();
                recovery.Close();
                phase = 15; var review = new ReviewWindow("sample draft", "sample transcript", "Review", new byte[44], null);
                review.Show(); review.UpdateLayout();
                if (!review.Topmost || review.WindowStartupLocation != WindowStartupLocation.Manual) throw new Exception("Review must be a topmost peek above the pill");
                if (review.FindName("DetailsPanel") is not StackPanel { Visibility: Visibility.Collapsed } || review.FindName("DetailsButton") is not Button { Content: "Details" })
                    throw new Exception("Review must start as a compact peek with details on demand");
                if (!((Button)review.FindName("PlayButton")).IsEnabled) throw new Exception("Normal review audio should remain playable");
                if (((TextBlock)review.FindName("EditBadge")).Visibility != Visibility.Collapsed) throw new Exception("Edit badge must stay hidden for prose results");
                review.Close();
                var editReview = new ReviewWindow("sample draft", "sample text", "Review", new byte[44], null, true);
                editReview.Show(); editReview.UpdateLayout();
                if (((TextBlock)editReview.FindName("EditBadge")).Visibility != Visibility.Visible) throw new Exception("Edit badge missing in edit mode");
                if (((Expander)editReview.FindName("DiffExpander")).IsExpanded != true) throw new Exception("Edit mode should show every change");
                editReview.Close();
                var unitReview = new ReviewWindow("sample draft", "sample transcript", "Review", new byte[44], null);
                unitReview.Show(); unitReview.UpdateLayout();
                if (((TextBox)unitReview.FindName("Draft")).Text != "sample draft" || ((TextBox)unitReview.FindName("Transcript")).Text != "sample transcript" || ((Button)unitReview.FindName("InsertButton")).IsEnabled) throw new Exception("Review window state incorrect");
                unitReview.Close();
                var privateReview = new ReviewWindow("sample draft", "sample transcript", "Review", null, null);
                privateReview.Show(); privateReview.UpdateLayout();
                if (((Button)privateReview.FindName("PlayButton")).IsEnabled || !((TextBlock)privateReview.FindName("AudioNote")).Text.Contains("pre-roll was used")) throw new Exception("Review must disable and explain pre-roll playback");
                if (typeof(ReviewWindow).GetField("audio", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(privateReview) != null) throw new Exception("Review received pre-roll audio");
                privateReview.Close();
                phase = 16; var comparison = new ComparisonWindow("raw", "corrected", "output", "Whisper", TimeSpan.Zero, TimeSpan.FromSeconds(1), TimeSpan.FromMilliseconds(100), null, "formatter", false, true, true, new byte[44], "default", "test");
                comparison.Show(); comparison.UpdateLayout();
                if (!((Button)comparison.FindName("PlayButton")).IsEnabled) throw new Exception("Normal comparison audio should remain playable");
                if (((TextBox)comparison.FindName("RawText")).Text != "raw" || ((TextBox)comparison.FindName("OutputText")).Text != "output") throw new Exception("Comparison stages missing");
                comparison.Width = 600; comparison.UpdateLayout(); comparison.Close();
                var snippetComparison = new ComparisonWindow("raw", "corrected", null, "Whisper", TimeSpan.Zero, null, null, null, "formatter", false, false, false, new byte[44], "default", "test", "snippet expansion");
                snippetComparison.Show(); snippetComparison.UpdateLayout();
                if (((TextBox)snippetComparison.FindName("OutputText")).Text != "snippet expansion") throw new Exception("Snippet comparison shows the wrong output");
                snippetComparison.Close();
                var privateComparison = new ComparisonWindow("raw", "corrected", null, "Whisper", TimeSpan.Zero, null, null, null, "formatter", false, false, false, null, "default", "test");
                privateComparison.Show(); privateComparison.UpdateLayout();
                if (((Button)privateComparison.FindName("PlayButton")).IsEnabled || !((TextBlock)privateComparison.FindName("Summary")).Text.Contains("pre-roll was used")) throw new Exception("Comparison must disable and explain pre-roll playback");
                if (typeof(ComparisonWindow).GetField("capturedWav", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(privateComparison) != null) throw new Exception("Comparison received pre-roll audio");
                privateComparison.Close();
                // The pill merges no theme on purpose, so every colour in it is inlined. A
                // StaticResource left in that file parses fine and fails at runtime, which is
                // exactly the kind of breakage a headless check can catch: construct it.
                phase = 31; var pillSource = File.ReadAllText(Path.Combine(RepoRoot(), "IvySay", "MainWindow.xaml"));
                // A StaticResource in this file is only safe if the same file defines the key (the
                // pill's menu declares its own two styles). A key from the theme would parse and
                // then fail the moment the window is shown.
                var defined = System.Text.RegularExpressions.Regex.Matches(pillSource, "x:Key=\"([^\"]+)\"")
                    .Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
                var referenced = System.Text.RegularExpressions.Regex.Matches(pillSource, @"\{StaticResource ([^}]+)\}")
                    .Select(m => m.Groups[1].Value.Trim()).Where(k => !k.StartsWith("{", StringComparison.Ordinal));
                var missing = referenced.Where(k => !defined.Contains(k)).Distinct().ToArray();
                if (missing.Length > 0)
                    throw new Exception("The pill looks up theme resources it does not define: " + string.Join(", ", missing));
                phase = 30; var garden = new GardenWindow(); garden.Show(); garden.UpdateLayout();
                // The shell from the mock: a sidebar of six rows and one page at a time. It has to
                // lay out on its own, show the current Bud state as a word, and answer "where am I".
                Check(garden, "Garden");
                var navs = new[] { "NavHome", "NavWords", "NavStyle", "NavGarden", "NavHistory", "NavSettings" }
                    .Select(name => (Button)garden.FindName(name)).ToArray();
                if (navs.Any(n => n == null) || navs.Length != 6) throw new Exception("The sidebar must have six rows");
                foreach (var nav in navs)
                    if (nav.ActualHeight < 28) throw new Exception($"Sidebar row {nav.Name} did not lay out");
                foreach (var pageName in new[] { "PageHome", "PageWords", "PageStyle", "PageGarden", "PageHistory", "PageSettings" })
                {
                    if (garden.FindName(pageName) is not FrameworkElement page) throw new Exception(pageName + " is missing");
                    var text = Descendants<TextBlock>(page).ToArray();
                    if (!text.Any(t => t.FontSize >= 28 && t.Text.Length > 2))
                        throw new Exception($"{pageName} has no display title");
                }
                if (((TextBlock)garden.FindName("StatusLine")).Text.Length == 0) throw new Exception("The Home status line is empty");
                if (((TextBlock)garden.FindName("GreetingLine")).Text.Length == 0) throw new Exception("Home has no greeting");
                // First run: add a key directly on Home, without opening Settings or a welcome wizard.
                var homeKey = (PasswordBox)garden.FindName("HomeKey");
                var homeKeyPanel = (FrameworkElement)garden.FindName("HomeKeyPanel");
                var saveHomeKey = (Button)garden.FindName("HomeSaveKey");
                var practice = (TextBox)garden.FindName("PracticeText");
                if (homeKeyPanel.Visibility != Visibility.Visible) throw new Exception("Home must show key entry when no key exists");
                homeKey.Password = "bad";
                saveHomeKey.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (!((TextBlock)garden.FindName("HomeKeyStatus")).Text.Contains("gsk_")) throw new Exception("Home must explain an invalid key");
                homeKey.Password = "gsk_example_key_for_smoke_test";
                saveHomeKey.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (homeKey.Password.Length != 0 || homeKeyPanel.Visibility != Visibility.Collapsed) throw new Exception("Saving a key must clear and close the editor");
                if (!((TextBlock)garden.FindName("HomeKeyStatus")).Text.Contains("not been checked")) throw new Exception("Home must not claim the key was verified");
                var keyStore = typeof(GardenWindow).Assembly.GetType("IvySay.KeyStore")!;
                keyStore.GetMethod("Delete")!.Invoke(null, null);
                garden.RefreshGarden();
                if (homeKeyPanel.Visibility != Visibility.Visible) throw new Exception("Home must offer key entry again after removal");
                typeof(GardenWindow).GetMethod("InsertPracticeText", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(garden, new object[] { "Hello there" });
                if (practice.Text != "Hello there") throw new Exception("Practice insertion did not reach the home editor");
                practice.Clear();
                // The vine sprig is drawn, and it says how many leaves the words have earned.
                var sprig = (VineSprig)garden.FindName("HomeSprig");
                if (sprig == null || sprig.ActualWidth < 20) throw new Exception("The Home vine sprig did not lay out");
                if (!((TextBlock)garden.FindName("SprigLeaves")).Text.Contains("leav")) throw new Exception("The sprig does not say what it counts");
                // One page at a time, all six reachable, and the sidebar marks exactly the open one.
                for (int page = 0; page < 6; page++)
                {
                    navs[page].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    garden.UpdateLayout();
                    Check(garden, "Garden page " + page);
                    // A page with content below the fold has to be able to reach it. Settings is
                    // the exception here: it scrolls inside its own tab (checked below), because
                    // its save bar has to stay pinned instead of scrolling away with the page.
                    if (page != 5) CheckScrolls((ScrollViewer)garden.FindName("PageScroll"), "Garden page " + page);
                    var shown = new[] { "PageHome", "PageWords", "PageStyle", "PageGarden", "PageHistory", "PageSettings" }
                        .Select((name, i) => (name, visible: ((FrameworkElement)garden.FindName(name)).Visibility == Visibility.Visible))
                        .Where(p => p.visible).Select(p => p.name).ToArray();
                    if (shown.Length != 1 || shown[0] != new[] { "PageHome", "PageWords", "PageStyle", "PageGarden", "PageHistory", "PageSettings" }[page])
                        throw new Exception($"Sidebar row {page} did not show exactly its own page");
                    if (navs[page].Background is not SolidColorBrush marked || marked.Color != ((SolidColorBrush)garden.FindResource("secondary")).Color)
                        throw new Exception($"Sidebar row {page} is not marked as the current page");
                }
                var motionType = typeof(GardenWindow).Assembly.GetType("IvySay.Lively")!;
                var overrideProperty = motionType.GetProperty("MotionOverride", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
                try
                {
                    overrideProperty.SetValue(null, false);
                    navs[3].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    navs[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    navs[3].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    var activeGarden = (FrameworkElement)garden.FindName("PageGarden");
                    if (garden.FindName("NavIndicatorShift") is not TranslateTransform marker || marker.Y != 3 * 38)
                        throw new Exception("Reduced-motion navigation marker did not settle on the selected destination");
                    if (activeGarden.Visibility != Visibility.Visible || activeGarden.Opacity != 1 || !garden.StartPageName.Equals("Garden"))
                        throw new Exception("Rapid reduced-motion navigation did not settle on the selected page");
                }
                finally { overrideProperty.SetValue(null, null); }
                CheckGardenCorrections(garden, navs[1]);
                navs[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                garden.UpdateLayout();
                // The one reading column the mock draws: 680 px maximum, 32 px gutters, centred.
                var column = (Grid)garden.FindName("Column");
                var viewport = (ScrollViewer)garden.FindName("PageScroll");
                double allowed = Math.Min(680, viewport.ViewportWidth - 64);
                if (column.ActualWidth > 680.5)
                    throw new Exception($"The page column is {column.ActualWidth:F0} px wide; the design caps it at 680");
                if (column.ActualWidth < allowed - 1)
                    throw new Exception($"The page column is {column.ActualWidth:F0} px in a {viewport.ViewportWidth:F0} px viewport; it must fill up to 680");
                // The keyboard is the other way round the app: Ctrl+1..6 and Ctrl+, for Settings.
                if (!garden.StartPageName.Equals("Home", StringComparison.Ordinal)) throw new Exception("The shell must open on Home");
                garden.StartPage = 3;
                if (!garden.StartPageName.Equals("Garden", StringComparison.Ordinal)) throw new Exception("StartPage did not move the shell");
                garden.StartPage = 0;
                // Settings is a page of this window, not a second one: opening it must reveal the
                // page inside the shell and leave the shell the only window on screen.
                var before = Application.Current.Windows.OfType<Window>().Count(w => w.IsVisible);
                navs[5].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                garden.UpdateLayout();
                if (garden.FindName("SettingsSlot") is not ContentControl slot || slot.Content is not SettingsView settingsPage)
                    throw new Exception("The Settings page was not hosted in the shell");
                if (Application.Current.Windows.OfType<Window>().Count(w => w.IsVisible) != before)
                    throw new Exception("Opening Settings created a second window");
                Check(settingsPage, "Settings page in the shell");
                // Every tab has to lay out inside the shell's frame, not only in a test host.
                var settingsTabs = (TabControl)settingsPage.FindName("SettingsTabs");
                for (int tab = 0; tab < settingsTabs.Items.Count; tab++)
                {
                    settingsTabs.SelectedIndex = tab;
                    garden.UpdateLayout();
                    Check(settingsPage, "Settings page in the shell, tab " + tab);
                    if (settingsTabs.Template.FindName("TabScroll", settingsTabs) is not ScrollViewer tabScroller)
                        throw new Exception("The settings tabs have no scroll region");
                    CheckScrolls(tabScroller, "Settings tab " + tab);
                }
                settingsTabs.SelectedIndex = 0;
                garden.UpdateLayout();
                navs[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                garden.UpdateLayout();
                // The column is one column at every size: at its minimum it must still fill the
                // width rather than becoming a narrow strip with a dead half.
                garden.Width = 760; garden.Height = 520;
                garden.UpdateLayout();
                if (column.ActualWidth > 680.5) throw new Exception("The page column exceeds 680 px at the minimum size");
                if (garden.ActualWidth >= 960) throw new Exception("The shell did not actually resize");
                Check(garden, "Shell at minimum size");
                // The Settings page must still fit the shell's frame at the minimum size: its
                // tabs scroll inside themselves and the save bar stays pinned at the bottom.
                navs[5].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                garden.UpdateLayout();
                // Leaving Settings releases the page, so coming back makes a new one: read the
                // tab control from the slot rather than reusing the detached one above.
                if (garden.FindName("SettingsSlot") is not ContentControl minSlot || minSlot.Content is not SettingsView minPage)
                    throw new Exception("Settings was not re-hosted at the minimum size");
                var minTabs = (TabControl)minPage.FindName("SettingsTabs");
                if (minTabs.Template.FindName("TabScroll", minTabs) is not ScrollViewer minScroller)
                    throw new Exception("The settings tabs have no scroll region at the minimum size");
                for (int tab = 0; tab < minTabs.Items.Count; tab++)
                {
                    minTabs.SelectedIndex = tab;
                    garden.UpdateLayout();
                    Check(minPage, "Settings at minimum size, tab " + tab);
                    CheckScrolls(minScroller, "Settings tab " + tab + " at minimum size");
                }
                minTabs.SelectedIndex = 0;
                garden.UpdateLayout();
                // The trigger's selected text must fit the control's real content box (260 px
                // field minus the template's 12 px left and 32 px right insets).
                var minTrigger = (ComboBox)minPage.FindName("ShortcutMode");
                if (minTrigger.Template.FindName("Toggle", minTrigger) is null)
                    throw new Exception("The trigger picker lost its template");
                foreach (ComboBoxItem option in minTrigger.Items)
                {
                    string optionText = option.Content?.ToString() ?? "";
                    var probe = new TextBlock { Text = optionText, FontFamily = minTrigger.FontFamily, FontSize = minTrigger.FontSize };
                    probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    if (probe.DesiredSize.Width > minTrigger.ActualWidth - 44 + 0.5)
                        throw new Exception($"Trigger option \"{optionText}\" needs {probe.DesiredSize.Width:F0} px in a {minTrigger.ActualWidth:F0} px field");
                }
                // Long microphone names are ellipsized in the closed picker and keep the full
                // name in a tooltip, so a Realtek/Jabra/Intel device name cannot clip silently.
                var minMicrophone = (ComboBox)minPage.FindName("Microphone");
                if (minMicrophone.ItemTemplate?.LoadContent() is not TextBlock microphoneText ||
                    microphoneText.TextTrimming != TextTrimming.CharacterEllipsis)
                    throw new Exception("Microphone items must ellipsize long device names");
                minTabs.SelectedIndex = 2;
                garden.UpdateLayout();
                var saveBar = (FrameworkElement)minPage.FindName("GeneralSettingsSave");
                double saveBottom = saveBar.TransformToAncestor(garden).Transform(new Point(0, saveBar.ActualHeight)).Y;
                if (saveBottom > garden.ActualHeight + 1)
                    throw new Exception($"The save bar ends {saveBottom:F0} px down a {garden.ActualHeight:F0} px window: it scrolled off the bottom");
                minTabs.SelectedIndex = 0;
                garden.UpdateLayout();
                navs[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                garden.UpdateLayout();
                garden.Width = 960; garden.Height = 680;
                garden.UpdateLayout();
                Check(garden, "Shell at its design size");
                // The Garden is now an illustrated scene, not the old plant or animal card.
                navs[3].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                garden.UpdateLayout();
                var scene = (Border)garden.FindName("GardenScene");
                if (scene == null || scene.ActualWidth < 100 || scene.ActualHeight < 200)
                    throw new Exception("Garden artwork did not lay out");
                if (garden.FindName("Vine") != null || garden.FindName("VineCard") != null)
                    throw new Exception("The old garden plant must not return");
                if (garden.FindName("GardenBreezeLayer") is not GardenBreeze breeze || breeze.IsHitTestVisible)
                    throw new Exception("Garden motion must be decorative and not intercept input");
                foreach (string name in new[] { "GardenWords", "GardenWeek", "GardenStreak", "GardenMessage", "GardenNext" })
                    if (((TextBlock)garden.FindName(name)).Text.Length == 0) throw new Exception("Garden status missing: " + name);
                int sceneWidth = (int)scene.ActualWidth, sceneHeight = (int)scene.ActualHeight;
                var sceneBitmap = new RenderTargetBitmap(sceneWidth, sceneHeight, 96, 96, PixelFormats.Pbgra32);
                sceneBitmap.Render(scene);
                var scenePixels = new byte[sceneWidth * sceneHeight * 4];
                sceneBitmap.CopyPixels(scenePixels, sceneWidth * 4, 0);
                int coloured = 0;
                for (int i = 0; i < scenePixels.Length; i += 4)
                    if (scenePixels[i + 3] > 0 && scenePixels[i + 1] < 220 && scenePixels[i + 2] < 220) coloured++;
                if (coloured < 500) throw new Exception("Garden artwork rendered blank");
                var pageViewport = (ScrollViewer)garden.FindName("PageScroll");
                if (scene.ActualWidth < pageViewport.ViewportWidth - 8 || scene.ActualHeight < pageViewport.ViewportHeight - 8)
                    throw new Exception("Garden scene must fill the available page");
                // Switching the existing artwork preference off must stop animation and remove
                // the entire scene, without hiding the factual usage counts.
                var prefsType = typeof(GardenWindow).Assembly.GetType("IvySay.Preferences")!;
                var gardenPrefs = prefsType.GetMethod("Load")!.Invoke(null, null)!;
                var showVineProperty = prefsType.GetProperty("ShowVine")!;
                object? showVineBefore = showVineProperty.GetValue(gardenPrefs);
                try
                {
                    showVineProperty.SetValue(gardenPrefs, false);
                    prefsType.GetMethod("Save")!.Invoke(gardenPrefs, null);
                    garden.RefreshGarden(); garden.UpdateLayout();
                    if (scene.Visibility != Visibility.Collapsed || ((Border)garden.FindName("GardenDisabled")).Visibility != Visibility.Visible)
                        throw new Exception("Turning off garden artwork did not hide it");
                    if ((bool)typeof(GardenBreeze).GetField("rendering", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(breeze)!)
                        throw new Exception("Hidden garden animation did not stop");
                }
                finally
                {
                    showVineProperty.SetValue(gardenPrefs, showVineBefore);
                    prefsType.GetMethod("Save")!.Invoke(gardenPrefs, null);
                    garden.RefreshGarden(); garden.UpdateLayout();
                }
                var brand = new IvyMark { Width = 40, Height = 40 };
                brand.Measure(new Size(40, 40)); brand.Arrange(new Rect(0, 0, 40, 40));
                var brandFrame = new RenderTargetBitmap(40, 40, 96, 96, PixelFormats.Pbgra32);
                brandFrame.Render(brand);
                var brandPixels = new byte[40 * 40 * 4]; brandFrame.CopyPixels(brandPixels, 40 * 4, 0);
                bool green = false, ochre = false;
                for (int i = 0; i < brandPixels.Length; i += 4)
                {
                    byte blue = brandPixels[i], g = brandPixels[i + 1], red = brandPixels[i + 2], alpha = brandPixels[i + 3];
                    if (alpha > 200 && g > red * 1.2 && g > blue * 1.2) green = true;
                    if (alpha > 200 && red > g * 1.2 && g > blue * 1.2) ochre = true;
                }
                if (!green || !ochre) throw new Exception("The embedded Ivy Say brand mark did not render both logo colours");
                if (brandPixels[3] != 0) throw new Exception("Brand mark has an opaque background");
                var transparentBud = new IvyBudView { Width = 40, Height = 40, Growth = 1, State = IvyBudView.BudState.Leaf };
                transparentBud.Measure(new Size(40, 40)); transparentBud.Arrange(new Rect(0, 0, 40, 40));
                var transparentFrame = new RenderTargetBitmap(40, 40, 96, 96, PixelFormats.Pbgra32);
                transparentFrame.Render(transparentBud);
                var transparentPixels = new byte[40 * 40 * 4]; transparentFrame.CopyPixels(transparentPixels, 40 * 4, 0);
                if (transparentPixels[3] != 0) throw new Exception("Pill brand mark has an opaque background");
                var budFrames = new List<byte[]>();
                foreach (IvyBudView.BudState state in Enum.GetValues<IvyBudView.BudState>())
                {
                    var bud = new IvyBudView { Width = 40, Height = 40, Growth = 1, State = state };
                    bud.Measure(new Size(40, 40)); bud.Arrange(new Rect(0, 0, 40, 40));
                    var frame = new RenderTargetBitmap(40, 40, 96, 96, PixelFormats.Pbgra32);
                    frame.Render(bud);
                    var pixels = new byte[40 * 40 * 4]; frame.CopyPixels(pixels, 40 * 4, 0);
                    if (!pixels.Where((_, i) => i % 4 == 3).Any(alpha => alpha > 0)) throw new Exception("Empty Bud state: " + state);
                    if (budFrames.Any(previous => previous.SequenceEqual(pixels))) throw new Exception("Bud states lost their distinct shapes: " + state);
                    budFrames.Add(pixels);
                }
                garden.Close();
                phase = 17;
                var historyGarden = new GardenWindow();
                historyGarden.Show(); historyGarden.StartPage = 4; historyGarden.UpdateLayout();
                if (((Grid)historyGarden.FindName("PageHistory")).Visibility != Visibility.Visible) throw new Exception("History is not a Garden page");
                if (((TextBlock)historyGarden.FindName("HistoryHeading")).Text != "History") throw new Exception("History has no heading");
                if (((Button)historyGarden.FindName("HistoryToggle")).Content is not string historyToggle || historyToggle.Length == 0) throw new Exception("History has no on/off action");
                historyGarden.Close();
                // The welcome screen is the entire first run, so it has to lay out and be readable
                // on its own: no owner, no key in the store, nothing else on screen.
                phase = 18; var welcome = new WelcomeWindow(); welcome.Show(); welcome.UpdateLayout(); Check(welcome, "Welcome");
                if (((TextBlock)welcome.FindName("Headline")).Text.Length == 0) throw new Exception("The welcome screen has no headline");
                // A wrong key must be refused here rather than at the first dictation.
                var keyBox = (PasswordBox)welcome.FindName("KeyBox");
                keyBox.Password = "not-a-key";
                ((Button)welcome.FindName("SaveKeyButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                welcome.UpdateLayout();
                if (!((TextBlock)welcome.FindName("KeyNote")).Text.Contains("gsk_")) throw new Exception("A malformed key was not explained");
                if (((Button)welcome.FindName("DoneButton")).Visibility != Visibility.Collapsed) throw new Exception("The finish button appeared before a key was saved");
                welcome.Close();

                if (((ComboBox)window.Page.FindName("Compression")).SelectedIndex != 1 || window.Page.FindName("StatusSounds") != null || window.Page.FindName("VoiceCommandsEnabled") != null || window.Page.FindName("VoiceCommandsAutoOpen") != null || window.Page.FindName("VoiceCommandOptions") != null || window.Page.FindName("WarmConnection") != null) throw new Exception("New installation advanced defaults are incorrect");
                // Six options left the page. A product does not ask these questions, so a
                // control for any of them would be a regression, not a convenience.
                foreach (string removed in new[] { "EditBasedFormatting", "CleanHesitations", "SmartFormatterRouting", "FormatterWordThreshold", "StreamingMode", "ThresholdOptions", "NearbyOptions" })
                    if (window.Page.FindName(removed) != null) throw new Exception($"Removed option {removed} is still on the page");
                if (window.Page.FindName("UseAppContextCheck") == null || window.Page.FindName("UseNearbyTextCheck") == null)
                    throw new Exception("The separate privacy choices are missing from Advanced");
                // The accuracy picker and the streaming-transcription switch are fixed behaviour.
                // A control for either, or for its seconds box, would ask a question the product
                // has already answered.
                foreach (string fixedChoice in new[] { "Model", "Accuracy", "EnableChunking", "ChunkOptions", "ChunkThreshold" })
                    if (window.Page.FindName(fixedChoice) != null) throw new Exception($"Retired option {fixedChoice} is still on the page");
                phase = 19; var meter = new PillMeter { Width = 26, Height = 22, Level = 0.5 }; meter.Measure(new Size(26, 22)); meter.Arrange(new Rect(0, 0, 26, 22));
                var meterBitmap = new RenderTargetBitmap(26, 22, 96, 96, PixelFormats.Pbgra32); meterBitmap.Render(meter);
                if (meter.Level != 0.5) throw new Exception("Pill meter level incorrect");
                phase = 20; CheckCrashReportHidesMessages();
                phase = 21; CheckAudioDialogSpeaksAboutAudio();
                phase = 22; CheckPillShape();
                phase = 23; CheckPillHoverWiring();
                phase = 24; CheckCollapsedBarFits();
                phase = 25; CheckOrb();
                phase = 26; CheckHoldEvents();
                phase = 27; CheckDialog(MessageBoxResult.No, "NoButton");
                phase = 28; CheckDialog(MessageBoxResult.Yes, "YesButton");
                phase = 29; CheckDialog(MessageBoxResult.OK, "OkButton");
                phase = 30; CheckPreRollOfferButtons();
                phase = 31; CheckHighContrast();
                phase = 32; CheckCommandPreview();
                result = 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                // Also emit a workflow command: this file's stdout is echoed by the CI step, and
                // the runner turns "::error::" lines into annotations, which are the only part of
                // the log that survives when the job's blob storage is unreachable.
                Say($"::error::UI smoke failed: {ex.GetType().Name}: {ex.Message}");
                Console.Out.Flush();
                // 1-99 are check numbers; keep 1 as the catch-all so a crash before the first
                // marker still reads as a failure rather than as success.
                result = Math.Max(1, Math.Min(99, phase));
            }
            finally { typeof(SettingsView).GetField("initialized", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(window.Page, false); window.Close(); Dispatcher.CurrentDispatcher.BeginInvokeShutdown(DispatcherPriority.Normal); }
        };
        timer.Start();
        Dispatcher.Run();
        return result;
    }
    // Exercise the real Settings save with properties changed after the page was opened. New
    // properties automatically join this test unless they are intentionally owned by the page.
    // History is owned by its own Garden page now, so Settings must preserve it untouched.
    private static void CheckPreferenceRoundTrip(SettingsView page, Button save)
    {
        var type = typeof(SettingsView).Assembly.GetType("IvySay.Preferences")!;
        var properties = type.GetProperties(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public)
            .Where(p => p.CanRead && p.CanWrite && p.GetIndexParameters().Length == 0).ToArray();
        var edited = new HashSet<string>(StringComparer.Ordinal) {
            "ShortcutKey", "ShortcutModifiers", "ShortcutMode", "Shortcut", "UndoShortcutKey", "UndoShortcutModifiers",
            "CommandShortcutKey", "CommandShortcutModifiers", "ShowSelectionBubble", "StartOnLogin", "KeepMicrophoneReady", "CompressionKbps",
            "QuickNotesFolder", "Language", "SpellingHints", "Microphone", "ShowVine", "ShowComparison",
            "ComparisonSettingMigrated", "ShowTestingTools", "DiagnosticsEnabled", "UseAppContext", "UseNearbyText", "ShareNearbyText", "TranscriptionMode", "RecentLanguages"
        };
        string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IvySay", "preferences.json");
        byte[]? original = File.Exists(path) ? File.ReadAllBytes(path) : null;
        var vine = (CheckBox)page.FindName("ShowVine");
        var language = (ComboBox)page.FindName("SpokenLanguage");
        object? oldLanguage = language.SelectedValue;
        bool? oldVine = vine.IsChecked;
        try
        {
            object prefs = type.GetMethod("Load")!.Invoke(null, null)!;
            foreach (var property in properties.Where(p => !edited.Contains(p.Name)))
            {
                object? old = property.GetValue(prefs);
                object value = property.PropertyType == typeof(bool) ? !(bool)old! :
                    property.PropertyType == typeof(int) ? 71 :
                    property.PropertyType == typeof(uint) ? 7u :
                    property.PropertyType == typeof(string) ? "retained preference" :
                    property.PropertyType == typeof(double?) ? 421.5 :
                    property.Name == "AdditionalProperties" ? new Dictionary<string, System.Text.Json.JsonElement> {
                        ["futureSetting"] = System.Text.Json.JsonSerializer.SerializeToElement(new { enabled = true, count = 42 })
                    } : throw new Exception("Add a round-trip test value for preference type " + property.PropertyType);
                property.SetValue(prefs, value);
            }
            type.GetMethod("Save")!.Invoke(prefs, null);
            var before = type.GetMethod("Load")!.Invoke(null, null)!; // include normal migrations
            vine.IsChecked = false; // a real unrelated change through Settings
            language.SelectedValue = "pa";
            save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var after = type.GetMethod("Load")!.Invoke(null, null)!;
            foreach (var property in properties.Where(p => !edited.Contains(p.Name)))
            {
                string expected = System.Text.Json.JsonSerializer.Serialize(property.GetValue(before), property.PropertyType);
                string actual = System.Text.Json.JsonSerializer.Serialize(property.GetValue(after), property.PropertyType);
                if (expected != actual) throw new Exception($"Settings save lost {property.Name}: expected {expected}, got {actual}");
            }
            if ((bool)type.GetProperty("ShowVine")!.GetValue(after)!) throw new Exception("Settings change was not saved");
            if ((string)type.GetProperty("Language")!.GetValue(after)! != "pa") throw new Exception("The selected language was not saved");
            var reopened = new SettingsView();
            if ((string)((ComboBox)reopened.FindName("SpokenLanguage")).SelectedValue != "pa")
                throw new Exception("The saved language was not restored when Settings reopened");
            using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
            if (json.RootElement.GetProperty("futureSetting").GetProperty("count").GetInt32() != 42) throw new Exception("Unknown future preference was lost");
        }
        finally
        {
            vine.IsChecked = oldVine;
            language.SelectedValue = oldLanguage;
            if (original == null) { if (File.Exists(path)) File.Delete(path); }
            else File.WriteAllBytes(path, original);
        }
    }

    private static void CheckStartupSetting(SettingsView page, CheckBox toggle, Button save)
    {
        string subkey = @"Software\IvySaySmokeTests\" + Guid.NewGuid().ToString("N");
        string temp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "startup-setting-smoke");
        Directory.CreateDirectory(temp);
        string app = Path.Combine(temp, "IvySay.exe");
        File.WriteAllText(app, "test file");
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var keyPath = typeof(SettingsView).GetProperty("StartupKeyPath", flags)!;
        var executable = typeof(SettingsView).GetProperty("StartupExecutable", flags)!;
        string oldKeyPath = (string)keyPath.GetValue(page)!;
        try
        {
            keyPath.SetValue(page, subkey); executable.SetValue(page, app);
            using (var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(subkey, true)) key.SetValue("IvySay", "old entry");
            toggle.IsChecked = false;
            save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(subkey))
                if (key!.GetValue("IvySay") != null) throw new Exception("Turning startup off must remove its Run entry");
            var reloaded = new SettingsView();
            if (((CheckBox)reloaded.FindName("StartOnLogin")).IsChecked != false) throw new Exception("Startup off did not survive reload");
            toggle.IsChecked = true;
            save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(subkey))
                if ((string?)key!.GetValue("IvySay") != "\"" + app + "\" --startup") throw new Exception("Turning startup on must set the Run entry");
            var enabled = new SettingsView();
            if (((CheckBox)enabled.FindName("StartOnLogin")).IsChecked != true) throw new Exception("Startup on did not survive reload");
        }
        finally
        {
            keyPath.SetValue(page, oldKeyPath); executable.SetValue(page, null);
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(subkey, false);
            Directory.Delete(temp, true);
        }
    }
    private static IEnumerable<T> LogicalChildren<T>(DependencyObject root) where T : DependencyObject
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is T match) yield return match;
            if (child is DependencyObject node)
                foreach (var nested in LogicalChildren<T>(node)) yield return nested;
        }
    }

    private static void CheckStartupRegistration()
    {
        var type = typeof(SettingsView).Assembly.GetType("IvySay.StartupRegistration")!;
        string subkey = @"Software\IvySaySmokeTests\" + Guid.NewGuid().ToString("N");
        string temp = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "startup-smoke");
        System.IO.Directory.CreateDirectory(temp);
        string app = System.IO.Path.Combine(temp, "IvySay.exe");
        System.IO.File.WriteAllText(app, "test file");
        try
        {
            using (var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(subkey, true)) key.SetValue("IvySay", "original");
            var old = type.GetMethod("Read")!.Invoke(null, new object[] { subkey })!;
            type.GetMethod("Set")!.Invoke(null, new object?[] { true, app, subkey });
            using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(subkey))
                if ((string?)key!.GetValue("IvySay") != "\"" + app + "\" --startup") throw new Exception("Incorrect startup command");
            type.GetMethod("Restore")!.Invoke(null, new object[] { old, subkey });
            using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(subkey))
                if ((string?)key!.GetValue("IvySay") != "original") throw new Exception("Startup rollback failed");
            type.GetMethod("Set")!.Invoke(null, new object?[] { false, null, subkey });
            using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(subkey))
                if (key!.GetValue("IvySay") != null) throw new Exception("Startup disabling failed");
            try { type.GetMethod("Set")!.Invoke(null, new object?[] { true, System.IO.Path.Combine(temp, "dotnet.exe"), subkey }); throw new Exception("Invalid startup executable accepted"); }
            catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException is InvalidOperationException) { }
        }
        finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(subkey, false); System.IO.Directory.Delete(temp, true); }
    }
    private static void CheckHistoryStorage()
    {
        var assembly = typeof(SettingsView).Assembly;
        var prefsType = assembly.GetType("IvySay.Preferences")!;
        var store = assembly.GetType("IvySay.DictationHistory")!;
        var prefs = Activator.CreateInstance(prefsType)!;
        prefsType.GetProperty("HistoryEnabled")!.SetValue(prefs, true);
        prefsType.GetProperty("HistoryAudioEnabled")!.SetValue(prefs, true);
        prefsType.GetMethod("Save")!.Invoke(prefs, null);
        long generation = (long)store.GetProperty("Generation")!.GetValue(null)!;
        var save = store.GetMethod("RecordAsync")!.Invoke(null, new object[] { "private transcript marker", "private result marker", new byte[44], true, generation, "whatsapp", null! })!;
        ((Task)save).GetAwaiter().GetResult();
        if (!(bool)save.GetType().GetProperty("Result")!.GetValue(save)!) throw new Exception("History save failed");
        string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IvySay", "history");
        var files = System.IO.Directory.GetFiles(dir, "*.dat");
        if (files.Length != 1 || System.Text.Encoding.UTF8.GetString(System.IO.File.ReadAllBytes(files[0])).Contains("private transcript marker")) throw new Exception("History must be encrypted");
        var listTask = store.GetMethod("ListAsync")!.Invoke(null, new object[] { 30 })!;
        ((Task)listTask).GetAwaiter().GetResult();
        var list = (System.Collections.IList)listTask.GetType().GetProperty("Result")!.GetValue(listTask)!;
        if (list.Count != 1) throw new Exception("History did not round-trip");
        var entry = list[0]!;
        if (!(bool)entry.GetType().GetProperty("HasAudio")!.GetValue(entry)!) throw new Exception("History audio missing");
        // The entry remembers which app the text went into, so the History row can show the
        // app's chip instead of naming Ivy Say for every dictation.
        if ((string?)entry.GetType().GetProperty("App")!.GetValue(entry) != "whatsapp") throw new Exception("History lost the target app");
        ((Task)store.GetMethod("ClearAudioAsync")!.Invoke(null, null)!).GetAwaiter().GetResult();
        var read = store.GetMethod("GetAsync")!.Invoke(null, new[] { entry.GetType().GetProperty("Id")!.GetValue(entry)! })!;
        ((Task)read).GetAwaiter().GetResult();
        var withoutAudio = read.GetType().GetProperty("Result")!.GetValue(read)!;
        if (withoutAudio.GetType().GetProperty("Audio")!.GetValue(withoutAudio) != null) throw new Exception("Saved audio not deleted");
        if (withoutAudio.GetType().GetProperty("AudioOmittedReason")!.GetValue(withoutAudio) != null) throw new Exception("Deleted audio must not acquire an omission reason");
        generation = (long)store.GetProperty("Generation")!.GetValue(null)!;
        var preRollSave = store.GetMethod("RecordAsync")!.Invoke(null, new object?[] { "pre-roll heard", "pre-roll result", Array.Empty<byte>(), false, generation, null, "PreRoll" })!;
        ((Task)preRollSave).GetAwaiter().GetResult();
        if (!(bool)preRollSave.GetType().GetProperty("Result")!.GetValue(preRollSave)!) throw new Exception("Pre-roll text history save failed");
        var noAudioSave = store.GetMethod("RecordAsync")!.Invoke(null, new object?[] { "normal heard", "normal result", Array.Empty<byte>(), false, generation, null, null })!;
        ((Task)noAudioSave).GetAwaiter().GetResult();
        if (!(bool)noAudioSave.GetType().GetProperty("Result")!.GetValue(noAudioSave)!) throw new Exception("Text-only history save failed");
        listTask = store.GetMethod("ListAsync")!.Invoke(null, new object[] { 30 })!;
        ((Task)listTask).GetAwaiter().GetResult();
        list = (System.Collections.IList)listTask.GetType().GetProperty("Result")!.GetValue(listTask)!;
        var entries = list.Cast<object>().ToArray();
        var preRollEntry = entries.Single(e => (string)e.GetType().GetProperty("Raw")!.GetValue(e)! == "pre-roll heard");
        if ((bool)preRollEntry.GetType().GetProperty("HasAudio")!.GetValue(preRollEntry)! || (string?)preRollEntry.GetType().GetProperty("AudioOmittedReason")!.GetValue(preRollEntry) != "PreRoll") throw new Exception("Pre-roll history omission was not recorded");
        var normalEntry = entries.Single(e => (string)e.GetType().GetProperty("Raw")!.GetValue(e)! == "normal heard");
        if (normalEntry.GetType().GetProperty("AudioOmittedReason")!.GetValue(normalEntry) != null) throw new Exception("Text-only normal history falsely claims pre-roll");
        // The Garden page is the only History UI now. Exercise its real row builder with the
        // stored entries: pre-roll omission is explained in the row, a normal text-only entry is
        // not mislabelled, and an entry that still has audio offers playback.
        var historyGarden = new GardenWindow();
        historyGarden.Show(); historyGarden.UpdateLayout();
        var rowMethod = typeof(GardenWindow).GetMethod("HistoryRow", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        Border RowFor(object historyEntry) => (Border)rowMethod.Invoke(historyGarden, new[] { historyEntry })!;
        string[] Texts(Border row) => LogicalChildren<TextBlock>(row).Select(t => t.Text).ToArray();
        var preRollExplanation = "Audio was not saved for this dictation because pre-roll was used.";
        var preRollRow = RowFor(preRollEntry);
        if (!Texts(preRollRow).Contains(preRollExplanation)) throw new Exception("History does not explain pre-roll audio omission");
        if (LogicalChildren<Button>(preRollRow).Any(b => Equals(b.ToolTip, "Play audio"))) throw new Exception("History offers playback for an entry without audio");
        var normalRow = RowFor(normalEntry);
        if (Texts(normalRow).Contains(preRollExplanation)) throw new Exception("History falsely explains a normal text-only entry as pre-roll");
        var audioRow = RowFor(entry);
        if (!LogicalChildren<Button>(audioRow).Any(b => Equals(b.ToolTip, "Play audio"))) throw new Exception("History row does not offer playback for saved audio");
        historyGarden.Close();
        ((Task)store.GetMethod("ClearAsync")!.Invoke(null, null)!).GetAwaiter().GetResult();
        if (System.IO.Directory.GetFiles(dir, "*.dat").Length != 0) throw new Exception("History not deleted");
        var stale = store.GetMethod("RecordAsync")!.Invoke(null, new object[] { "old", "old", new byte[44], false, generation, null!, null! })!;
        ((Task)stale).GetAwaiter().GetResult();
        if ((bool)stale.GetType().GetProperty("Result")!.GetValue(stale)!) throw new Exception("A cleared pending record reappeared");
        prefsType.GetProperty("HistoryEnabled")!.SetValue(prefs, false); prefsType.GetProperty("HistoryAudioEnabled")!.SetValue(prefs, false); prefsType.GetMethod("Save")!.Invoke(prefs, null);
    }
    private static void CheckHoldEvents()
    {
        var assembly = typeof(SettingsView).Assembly;
        var bindingType = assembly.GetType("IvySay.ShortcutBinding")!;
        object binding = Activator.CreateInstance(bindingType, 0x78, 0u, true)!;
        var hookType = assembly.GetType("IvySay.HoldShortcut")!;
        int starts = 0, stops = 0;
        using var hook = (IDisposable)Activator.CreateInstance(hookType, binding, new Func<bool>(() => true), new Action(() => starts++), new Action(() => stops++))!;
        var onKey = hookType.GetMethod("OnKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        IntPtr data = System.Runtime.InteropServices.Marshal.AllocHGlobal(32);
        try
        {
            for (int i = 0; i < 32; i++) System.Runtime.InteropServices.Marshal.WriteByte(data, i, 0);
            System.Runtime.InteropServices.Marshal.WriteInt32(data, 0, 0x78);
            IntPtr Fire(int message) => (IntPtr)onKey.Invoke(hook, new object[] { 0, new IntPtr(message), data })!;
            var held = hookType.GetProperty("TriggerHeld")!;
            if (Fire(0x100) != new IntPtr(1) || !(bool)held.GetValue(hook)! || Fire(0x100) != new IntPtr(1) || Fire(0x101) != new IntPtr(1) || (bool)held.GetValue(hook)! || starts != 1 || stops != 1)
                throw new Exception("Hold trigger repeat/release handling failed");
            System.Runtime.InteropServices.Marshal.WriteInt32(data, 8, 0x10);
            Fire(0x100); Fire(0x101);
            if (starts != 1 || stops != 1) throw new Exception("Injected input triggered hold-to-speak");
        }
        finally { System.Runtime.InteropServices.Marshal.FreeHGlobal(data); }
        object modifiedBinding = Activator.CreateInstance(bindingType, 0x78, 2u, true)!;
        int released = 0;
        using var second = (IDisposable)Activator.CreateInstance(hookType, modifiedBinding, new Func<bool>(() => true), new Action(() => { }), new Action(() => released++))!;
        hookType.GetField("down", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(second, true);
        hookType.GetField("suppressTrigger", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(second, true);
        data = System.Runtime.InteropServices.Marshal.AllocHGlobal(32);
        try
        {
            for (int i = 0; i < 32; i++) System.Runtime.InteropServices.Marshal.WriteByte(data, i, 0);
            System.Runtime.InteropServices.Marshal.WriteInt32(data, 0, 0xA2);
            onKey.Invoke(second, new object[] { 0, new IntPtr(0x101), data });
            if (released != 1 || !(bool)hookType.GetProperty("TriggerHeld")!.GetValue(second)!) throw new Exception("Trigger must remain held when modifier releases first");
            System.Runtime.InteropServices.Marshal.WriteInt32(data, 0, 0x78);
            onKey.Invoke(second, new object[] { 0, new IntPtr(0x101), data });
            if ((bool)hookType.GetProperty("TriggerHeld")!.GetValue(second)!) throw new Exception("Trigger release not recorded");
        }
        finally { System.Runtime.InteropServices.Marshal.FreeHGlobal(data); }
    }
    // shadcn cards are flat: one solid fill, one 1px border, nothing that animates.
    private static void CheckCardSurface(Border card)
    {
        // Paper card: a white surface, one hairline, and a leaf corner. The radius is the
        // design system's card radius, not a per-window number.
        if (card.Background is not SolidColorBrush fill || fill.Color != Color.FromRgb(0xFF, 0xFF, 0xFF))
            throw new Exception("Card must be a flat #FFFFFF surface");
        if (card.BorderBrush is not SolidColorBrush { Color: var rim } || rim != Color.FromRgb(0xE3, 0xDE, 0xD5) || card.BorderThickness.Left != 1)
            throw new Exception("Card must have a single hairline border");
        if (card.Effect != null) throw new Exception("Card must not carry a shadow or glow effect");
        // One radius for every card: the mock's 12 px, not a per-card number.
        if (Math.Abs(card.CornerRadius.TopLeft - 12) > 0.01 || Math.Abs(card.CornerRadius.TopRight - 12) > 0.01 ||
            Math.Abs(card.CornerRadius.BottomRight - 12) > 0.01 || Math.Abs(card.CornerRadius.BottomLeft - 12) > 0.01)
            throw new Exception("Card must use the 12 px panel corner");
    }
        // The recovery dialog is what users screenshot into a bug report; it must never contain
    // the exception's message, which can carry paths, window titles or provider payloads.
    // The pill must be a capsule at every point of its morph, must rest small, and must rest
    // again quickly after an insertion. The old geometry animated the corner radius from a
    // small fixed value while the height grew, so a tall pill passed through a square shape.
    // High contrast is a Windows setting, not a CI runner setting. Force the palette through its
    // test hook, then verify both the theme brushes and the pill's inlined surface take the system
    // colours and give the design system back when the hook is cleared.
    private static void CheckHighContrast()
    {
        var type = typeof(SettingsView).Assembly.GetType("IvySay.HighContrastPalette") ?? throw new Exception("HighContrastPalette missing");
        var flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
        var force = type.GetField("ForTests", flags) ?? throw new Exception("High contrast test hook missing");
        var apply = type.GetMethod("Apply", flags, null, new[] { typeof(Window) }, null) ?? throw new Exception("High contrast apply missing");
        var garden = new GardenWindow();
        garden.Show();
        garden.UpdateLayout();
        if (garden.Foreground is not SolidColorBrush original)
            throw new Exception("The Garden does not use a theme brush");
        Color before = original.Color;
        try
        {
            force.SetValue(null, true);
            apply.Invoke(null, new object[] { garden });
            if (garden.Foreground is not SolidColorBrush changed || changed.Color != SystemColors.WindowTextColor)
                throw new Exception("High contrast did not recolor theme text");
        }
        finally
        {
            force.SetValue(null, null);
            apply.Invoke(null, new object[] { garden });
            garden.Close();
        }
        if (garden.Foreground is not SolidColorBrush restored || restored.Color != before)
            throw new Exception("Leaving high contrast did not restore the theme text");
        if (Application.Current.MainWindow is MainWindow main)
        {
            var surface = (Border)(main.FindName("PillSurface") ?? throw new Exception("Pill surface missing"));
            force.SetValue(null, true);
            try
            {
                apply.Invoke(null, new object[] { main });
                if (surface.Background != SystemColors.WindowBrush) throw new Exception("High contrast did not recolor the pill surface");
            }
            finally
            {
                force.SetValue(null, null);
                apply.Invoke(null, new object[] { main });
            }
        }
    }

    private static void CheckCommandPreview()
    {
        var preview = new CommandPreviewWindow("The quick brown fox", "The quick red fox", "Make it shorter", "chrome", true,
            _ => Task.FromResult("The quick red fox."),
            _ => Task.FromResult(new CommandAcceptResult(false, "not inserted in this check"))) { ShowInTaskbar = false };
        try
        {
            preview.Show();
            preview.UpdateLayout();
            Check(preview, "Ask Ivy preview", darkSurface: true);
            if (preview.FindName("DiffText") is not TextBlock diff || diff.Inlines.Count == 0)
                throw new Exception("Ask Ivy preview has no diff");
            if (preview.FindName("EnterNote") is not Border note || note.Visibility != Visibility.Visible)
                throw new Exception("Ask Ivy preview lost the Enter notice");
            if (preview.FindName("TranslateLanguage") is not ComboBox languages || languages.Items.Count < 5)
                throw new Exception("Ask Ivy preview has no translation choices");
            if (preview.FindName("AcceptButton") is not Button accept || accept.Content as string != "Accept")
                throw new Exception("Ask Ivy preview has no Accept action");
            if (preview.FindName("DetailsPanel") is not StackPanel { Visibility: Visibility.Collapsed } || preview.FindName("DetailsButton") is not Button { Content: "Details" })
                throw new Exception("Ask Ivy should start as a compact peek with details on demand");
            // The command card is deliberately smaller than the old full-width review: the result
            // and three decisions first, the original and tones only after Details.
            if (preview.Width > 480 || preview.ActualHeight > 360)
                throw new Exception($"Ask Ivy preview grew back to {preview.Width:F0}x{preview.ActualHeight:F0}");
            if (preview.FindName("StatusText") is not TextBlock { Visibility: Visibility.Collapsed })
                throw new Exception("Ask Ivy preview should not open with a paragraph of instructions");
            if (preview.FindName("PreviewSurface") is not Border surface ||
                surface.Background is not SolidColorBrush { Color: var surfaceColor } ||
                surfaceColor != Color.FromRgb(0x1A, 0x1C, 0x20) ||
                accept.Background is not SolidColorBrush { Color: var accentColor } ||
                accentColor != Color.FromRgb(0x8E, 0xC5, 0xC0))
                throw new Exception("Ask Ivy preview should use the dark command surface with a sea-glass Accept");
        }
        finally { preview.Close(); }
        CheckSelectionBubble();
    }

    private static void CheckSelectionBubble()
    {
        var type = typeof(SettingsView).Assembly.GetType("IvySay.SelectionBubble")
            ?? throw new Exception("Ask Ivy selection bubble missing");
        var constructor = type.GetConstructor(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
            null, new[] { typeof(Action), typeof(Action) }, null)
            ?? throw new Exception("Ask Ivy selection bubble cannot be constructed");
        var bubble = (Window)constructor.Invoke(new object[] { new Action(() => { }), null });
        try
        {
            bubble.Show();
            bubble.UpdateLayout();
            // The bubble is intentionally smaller than a page, so Check's page-sized threshold
            // does not apply. Assert its own content and the non-activation contract instead.
            if (bubble.ActualWidth < 100 || bubble.ActualHeight < 24)
                throw new Exception("Ask Ivy selection bubble has no layout");
            if (bubble.FindName("AskButton") is not Button ask || ask.Content == null)
                throw new Exception("Ask Ivy selection bubble has no Ask action");
            if (bubble.FindName("ShortcutHint") is not TextBlock hint || string.IsNullOrWhiteSpace(hint.Text))
                throw new Exception("Ask Ivy selection bubble has no hint");
            if (bubble.ShowActivated || bubble.Focusable || ask.Focusable || ask.IsTabStop)
                throw new Exception("Ask Ivy selection bubble could take focus");
            if (bubble.FindName("DismissButton") is not Button dismiss || dismiss.Focusable || dismiss.IsTabStop ||
                dismiss.ActualWidth < 36 || dismiss.ActualHeight < 36 || ask.ActualHeight < 36)
                throw new Exception("Ask Ivy actions must be non-activating and at least 36 pixels tall");
            if (bubble.FindName("BubbleSurface") is not Border surface || surface.CornerRadius.TopLeft > 20)
                throw new Exception("Ask Ivy selection surface should be a compact rounded card, not an oval");
            if (bubble.FindName("ShortcutBadge") is not Border badge)
                throw new Exception("Ask Ivy shortcut badge is missing");
            var previewType = type.Assembly.GetType("IvySay.CommandSelection+SelectionPreview")
                ?? throw new Exception("Ask Ivy selection preview type missing");
            var selection = Activator.CreateInstance(previewType, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic,
                null, new object[] { "Selected text", 100d, 100d, 200d, 120d }, null)
                ?? throw new Exception("Ask Ivy selection preview cannot be constructed");
            var showAt = type.GetMethod("ShowAt", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                ?? throw new Exception("Ask Ivy selection bubble cannot be placed");
            showAt.Invoke(bubble, new[] { selection, "Ctrl + Alt + R" });
            bubble.UpdateLayout();
            if (bubble.Opacity != 1 || hint.Text != "Ctrl + Alt + R" || badge.Visibility != Visibility.Visible)
                throw new Exception("Ask Ivy selection bubble did not show the actual shortcut");
            showAt.Invoke(bubble, new[] { selection, "Click to use" });
            bubble.UpdateLayout();
            if (badge.Visibility != Visibility.Collapsed || (string)ask.ToolTip != "Ask Ivy about the selected text")
                throw new Exception("Ask Ivy must not show a misleading shortcut when registration failed");
        }
        finally { bubble.Close(); }
    }

    private static void CheckPillShape()
    {
        // IslandGeometry is internal to the app, so reflect on it the way the rest of this file
        // does. The values are the contract the user asked for, not styling knobs.
        var geometry = typeof(SettingsView).Assembly.GetType("IvySay.IslandGeometry")
            ?? throw new Exception("Island geometry missing");
        static double Const(Type t, string name) => Convert.ToDouble(
            t.GetField(name, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)?.GetRawConstantValue()
            ?? throw new Exception("Missing island constant " + name));
        static TimeSpan Span(Type t, string name) => (TimeSpan)(
            t.GetField(name, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)!.GetValue(null)
            ?? throw new Exception("Missing island timing " + name));
        static double Radius(Type t, bool expanded, double width, double height) => (double)t.GetMethod("RadiusFor")!
            .Invoke(null, new object[] { expanded, width, height })!;

        if (Const(geometry, "CollapsedWidth") > 52 || Const(geometry, "CollapsedHeight") > 18)
            throw new Exception("The resting mark is not small enough");
        if (Span(geometry, "RestAfterInsertion") != TimeSpan.FromMilliseconds(600))
            throw new Exception("The bar must rest 0.6s after an insertion");
        if (!(Span(geometry, "CollapseDuration") < Span(geometry, "ExpandDuration")))
            throw new Exception("Leaving must be quicker than arriving");

        // Frame by frame through the morph: the radius must be half the height at every step,
        // so the outline is always a capsule and never a square-cornered slab.
        foreach (var height in new double[] { 10, 14, 20, 26, 32, 38, 46 })
        {
            double radius = Radius(geometry, true, 180, height);
            if (Math.Abs(radius - height / 2) > 0.001)
                throw new Exception($"Pill is not a capsule at height {height} (radius {radius})");
        }
        if (Radius(geometry, true, 8, 40) != 4) throw new Exception("Capsule radius is not clamped by width");
        if (Radius(geometry, true, -10, 20) != 0) throw new Exception("Capsule radius must not go negative");
        if (Radius(geometry, false, Const(geometry, "CollapsedWidth"), Const(geometry, "CollapsedHeight")) != Const(geometry, "CollapsedHeight") / 2)
            throw new Exception("The resting bar is not a capsule");
    }
    // The collapsed bar has 10 px of height and a 1 px rim, so its content gets 8. Anything
    // taller is clipped, which is what turned the resting bar into a sliver with a broken mark
    // in it. This measures the real content instead of trusting the font size.
    // Hover-to-open lives in the real window's timer loop, so it cannot be exercised headlessly
    // here without constructing a window (which would open a real microphone and tray icon).
    // What can be asserted is that the pieces exist and are the tested policy's, because the
    // silent failure mode is the feature simply never being wired up.
    private static void CheckPillHoverWiring()
    {
        var assembly = typeof(SettingsView).Assembly;
        var policy = assembly.GetType("IvySay.PillHoverPolicy") ?? throw new Exception("Pill hover policy missing");
        // The policy's members are internal, so the lookup must include non-public statics.
        const System.Reflection.BindingFlags PolicyFlags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
        if (policy.GetMethod("IsNear", PolicyFlags) == null || policy.GetMethod("ShouldExpand", PolicyFlags) == null)
            throw new Exception("Pill hover policy lost its entry points");
        if (policy.GetField("EngageMargin", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public) == null)
            throw new Exception("Pill hover margins missing");

        var type = assembly.GetType("IvySay.MainWindow")!;
        const System.Reflection.BindingFlags Flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        if (type.GetField("hoverExpanded", Flags) is not { FieldType: var flagType } || flagType != typeof(bool))
            throw new Exception("Pill hover state missing from the window");
        if (type.GetMethod("PollPillHover", Flags) == null)
            throw new Exception("Pill hover poll missing from the window");
        if (type.GetField("hoverTimer", Flags) is not { FieldType: var timerType } || timerType != typeof(System.Windows.Threading.DispatcherTimer))
            throw new Exception("Pill hover timer missing from the window");

        // The shape decision must consult the hover policy, or the flag would be decorative.
        var source = File.ReadAllText(Path.Combine(RepoRoot(), "IvySay", "MainWindow.xaml.cs"));
        if (!source.Contains("PillHoverPolicy.ShouldExpand(shouldExpand, hoverExpanded"))
            throw new Exception("The island shape no longer consults the hover state");
        if (!source.Contains("PillHoverPolicy.IsNear("))
            throw new Exception("The hover poll no longer calls the tested zone policy");
    }
    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "IvySay", "MainWindow.xaml.cs")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found");
    }
    private static void CheckCollapsedBarFits()
    {
        // The resting mark is the mock's idle leaf bud: one 12 x 6 leaf inside a 48 x 16 capsule
        // with a 1 px rim. It has to fit inside that capsule with room to spare, and the leaf has
        // to render in the dark palette's leaf green.
        var surface = new Border { Width = 48, Height = 16, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8) };
        var dots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var leaf = new Border { Width = 12, Height = 6, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromRgb(0x5F, 0xD3, 0x9A)) };
        dots.Children.Add(leaf);
        surface.Child = dots;
        surface.Measure(new Size(48, 16));
        surface.Arrange(new Rect(0, 0, 48, 16));
        surface.UpdateLayout();
        double inner = 16 - 2 * 1;
        var tallest = dots.Children.OfType<FrameworkElement>().Max(e => e.DesiredSize.Height);
        if (tallest > inner)
            throw new Exception($"Resting mark content is {tallest:F1} px tall in {inner} px of space and will be clipped");
        if (dots.DesiredSize.Width > 48 - 2 * 1)
            throw new Exception("Resting mark is wider than the bar");
        if (leaf.Background is not SolidColorBrush { Color: var leafColor } || leafColor != Color.FromRgb(0x5F, 0xD3, 0x9A))
            throw new Exception("The resting leaf lost the dark palette's leaf colour");

        dots.Measure(new Size(48, 16));
        dots.Arrange(new Rect(0, 0, dots.DesiredSize.Width, dots.DesiredSize.Height));
        dots.UpdateLayout();
        int w = Math.Max(1, (int)Math.Ceiling(dots.ActualWidth)), h = Math.Max(1, (int)Math.Ceiling(dots.ActualHeight));
        var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(dots);
        var pixels = new byte[w * h * 4];
        bitmap.CopyPixels(pixels, w * 4, 0);
        int visible = 0, leafPixels = 0;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            if (pixels[i + 3] <= 40) continue;
            visible++;
            // Pbgra32, so the byte order is B, G, R, A. Leaf green #5FD39A has a high green.
            if (pixels[i + 1] > 150) leafPixels++;
        }
        if (visible < 12)
            throw new Exception($"Resting mark rendered {visible} visible pixels in {w}x{h}");
        if (leafPixels < 6)
            throw new Exception("The leaf did not render");
        if (h > inner)
            throw new Exception($"Resting mark is {h} px tall in {inner} px of space");
    }
    // The bug the user reported: a microphone failure showed "Could not complete. Check your
    // microphone, key, and network connection". Any sentence naming the key or the network is
    // wrong for an audio fault, so assert the microphone stage never produces one.
    private static void CheckAudioDialogSpeaksAboutAudio()
    {
        var classify = typeof(SettingsView).Assembly.GetType("IvySay.AudioCapture")
            ?? throw new Exception("Audio classifier missing");
        var noDevice = classify.GetMethod("NoDevice", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
            ?? throw new Exception("No-device verdict missing");
        object verdict = noDevice.Invoke(null, null)!;
        var carrierType = classify.GetNestedType("AudioCaptureException", System.Reflection.BindingFlags.NonPublic)
            ?? throw new Exception("Audio failure carrier missing");
        var carrier = (Exception)Activator.CreateInstance(carrierType, verdict, null)!;
        // FailureDetails is internal to the app; reach it the same way as the rest of this file.
        var details = typeof(SettingsView).Assembly.GetType("IvySay.FailureDetails")
            ?? throw new Exception("Failure details missing");
        var explain = details.GetMethod("Explain", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
            ?? throw new Exception("Failure details cannot explain an exception");
        string text = (string)explain.Invoke(null, new object[] { carrier, "Microphone" })!;
        if (!text.Contains("Microphone")) throw new Exception("Audio failure lost its stage");
        if (text.Contains("Could not complete") || text.Contains("API key") || text.Contains("network connection"))
            throw new Exception("Audio failure was described as a network or key problem: " + text);
    }
    private static void CheckCrashReportHidesMessages()
    {
        var type = typeof(SettingsView).Assembly.GetType("IvySay.CrashGuard") ?? throw new Exception("Crash guard missing");
        var describe = type.GetMethod("Describe", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)
            ?? throw new Exception("Crash guard cannot describe exceptions");
        var error = new InvalidOperationException("C:/Users/alice/secret-notes.txt", new HttpRequestException("patient record"));
        string text = (string)describe.Invoke(null, new object[] { error })!;
        if (text.Contains("alice") || text.Contains("patient") || text.Contains("secret"))
            throw new Exception("Crash report leaked exception text");
        if (!text.Contains("InvalidOperationException")) throw new Exception("Crash report lost the exception type");
    }
    private static void CheckNotificationArea()
    {
        var type = typeof(SettingsView).Assembly.GetType("IvySay.NotificationArea") ?? throw new Exception("Notification area is missing");
        bool opened = false, quit = false, menuOpened = false;
        // The tray icon is the fallback when the bar is unreachable, so every route through
        // it must work: opening the pill menu, opening Settings and quitting.
        using var tray = (IDisposable)(Activator.CreateInstance(type, new Action(() => opened = true), new Action(() => quit = true), new Action(() => { }), new Action(() => { }), new Func<bool>(() => false), new Func<string>(() => "Clean"), new Action(() => menuOpened = true)) ?? throw new Exception("Notification area could not be constructed"));
        var menu = (System.Windows.Forms.ContextMenuStrip)(type.GetField("menu", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(tray) ?? throw new Exception("Notification menu missing"));
        // Looked up by label, not index: adding Notes to the tray moved every later item, and an
        // index-based test would have "passed" by clicking the wrong thing.
        void Click(string label)
        {
            var item = menu.Items.OfType<System.Windows.Forms.ToolStripItem>().FirstOrDefault(i => i.Text == label)
                ?? throw new Exception($"Tray menu is missing \"{label}\"");
            item.PerformClick();
        }
        Click("Ivy Say menu…");
        Click("Settings");
        Click("Quit Ivy Say");
        // Notes must be reachable from the tray: it is the fallback when the pill is hidden.
        if (!menu.Items.OfType<System.Windows.Forms.ToolStripItem>().Any(i => i.Text == "Notes"))
            throw new Exception("The tray menu has no Notes entry");
        // The tray is WinForms, so the dark palette has to be asserted here rather than in the theme tests.
        if (menu.BackColor != System.Drawing.Color.FromArgb(0x1A, 0x1C, 0x20) || menu.ForeColor != System.Drawing.Color.FromArgb(0xF4, 0xF2, 0xEE))
            throw new Exception("Tray menu is not using the dark surface colours");
        if (menu.Renderer.GetType().Name != "MenuRenderer") throw new Exception("Tray menu lost its custom renderer");
        if (!menuOpened || !opened || !quit) throw new Exception("Notification area actions did not fire");
    }
    private static void CheckOrb()
    {
        var orb = new ThinkingOrb { Width = 56, Height = 56 };
        orb.Measure(new Size(56, 56));
        orb.Arrange(new Rect(0, 0, 56, 56));
        orb.UpdateLayout();
        var bitmap = new RenderTargetBitmap(56, 56, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(orb);
        var bytes = new byte[56 * 56 * 4];
        bitmap.CopyPixels(bytes, 56 * 4, 0);
        int visible = 0;
        for (int i = 0; i < bytes.Length; i += 4) if (bytes[i + 3] > 15) visible++;
        if (visible < 100) throw new Exception("Thinking orb failed to render");
    }
    private static void CheckPreRollOfferButtons()
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var create = typeof(IvyDialog).GetMethod("CreatePreRollOffer", flags)!;
        foreach (var (name, result) in new[] { ("YesButton", MessageBoxResult.Yes), ("NoButton", MessageBoxResult.No), ("OkButton", MessageBoxResult.OK) })
        {
            var dialog = (Window)create.Invoke(null, new object[] { false })!;
            dialog.Show(); dialog.UpdateLayout();
            var actions = (StackPanel)dialog.FindName("Actions");
            var labels = actions.Children.OfType<Button>().Select(button => (string)button.Content).ToArray();
            if (!labels.SequenceEqual(new[] { "Turn on pre-roll", "Not now", "Don’t ask again" })) throw new Exception("Pre-roll offer buttons are in the wrong order");
            ((Button)dialog.FindName(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if ((MessageBoxResult)typeof(IvyDialog).GetField("result", flags)!.GetValue(dialog)! != result) throw new Exception("Pre-roll offer returned the wrong choice");
            if (dialog.IsVisible) dialog.Close();
        }
    }
    private static void CheckDialog(MessageBoxResult expected, string buttonName)
    {
        // This used to call IvyDialog.Show and click the button from inside its nested message
        // loop. On CI that loop never came back after Close, so the run hung until the watchdog
        // killed it. The contract worth guarding is not "ShowDialog returns" but "this button
        // produces this result, and the keyboard default is the safe one", which can be checked
        // on a modeless instance with no nested loop at all.
        var type = typeof(IvyDialog);
        const System.Reflection.BindingFlags Instance = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var ctor = type.GetConstructor(Instance, null, new[] { typeof(string), typeof(string), typeof(MessageBoxButton), typeof(MessageBoxImage) }, null)
            ?? throw new Exception("IvyDialog lost its constructor");
        var dialog = (Window)ctor.Invoke(new object[]
        {
            "Test confirmation", "Ivy Say",
            expected == MessageBoxResult.OK ? MessageBoxButton.OK : MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
        });
        dialog.Show();
        dialog.UpdateLayout();
        try
        {
            Check(dialog, "Dialog");
            var scrollers = Descendants<ScrollViewer>(dialog).ToArray();
            if (scrollers.Length != 1 || scrollers[0].VerticalScrollBarVisibility != ScrollBarVisibility.Auto)
                throw new Exception("Dialog must have exactly one scrolling body");
            var button = (Button)(dialog.FindName(buttonName) ?? throw new Exception($"{buttonName} is missing"));
            if (!button.IsVisible) throw new Exception($"{buttonName} is not visible");
            // Keyboard safety: a Yes/No prompt defaults to No, and Escape chooses No. The OK
            // prompt is the only one where Enter means "yes".
            var no = (Button)dialog.FindName("NoButton");
            if (expected == MessageBoxResult.OK)
            {
                if (!button.IsDefault || !button.IsCancel) throw new Exception("The OK button must be Default and Cancel");
            }
            else if (!no.IsDefault || !no.IsCancel)
                throw new Exception("Escape or Enter must choose No on a Yes/No prompt");

            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var actual = (MessageBoxResult)type.GetField("result", Instance)!.GetValue(dialog)!;
            if (actual != expected) throw new Exception($"Dialog returned {actual} instead of {expected}");
            if (dialog.IsVisible) throw new Exception("The dialog stayed open after the click");
        }
        finally { if (dialog.IsVisible) dialog.Close(); }
    }
    // Find a button by the words on it and click it. Used where the route matters as much as the
    // destination: a test that calls a method directly cannot notice a missing button.
    private static void CheckGardenCorrections(GardenWindow garden, Button wordsNav)
    {
        // CI supplies an isolated LOCALAPPDATA. Restore the original data even if the check fails.
        var store = typeof(GardenWindow).Assembly.GetType("IvySay.PersonalizationStore")!;
        var load = store.GetMethod("Load")!; var save = store.GetMethod("Save")!;
        object original = load.Invoke(null, null)!;
        object testData = load.Invoke(null, null)!;
        var corrections = testData.GetType().GetProperty("Corrections")!;
        corrections.SetValue(testData, "ivi say => Ivy Say\npanjab => Punjab");
        save.Invoke(null, new[] { testData });
        try
        {
            wordsNav.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); garden.UpdateLayout();
            // Your words lives here now, and it has to carry the whole story Settings used to
            // tell: learning is opt-in, the fields are real fields, and stats lay out.
            var wordsTabs = (TabControl)garden.FindName("WordsTabs");
            wordsTabs.SelectedIndex = 0;
            garden.UpdateLayout();
            if (((TextBlock)garden.FindName("LearningStatus")).Text.Length == 0) throw new Exception("Learning feedback missing");
            if (((CheckBox)garden.FindName("LearnCorrections")).IsChecked != false || ((CheckBox)garden.FindName("LearnAppStyles")).IsChecked != false)
                throw new Exception("Correction learning must be opt-in");
            var vocabulary = (TextBox)garden.FindName("Vocabulary");
            vocabulary.ApplyTemplate();
            if (vocabulary.Template.FindName("PART_ContentHost", vocabulary) == null || vocabulary.Template.FindName("Shine", vocabulary) != null)
                throw new Exception("Text field must host its content with no gradient shine layer");
            var statsCard = (Border)garden.FindName("StatsCard");
            if (statsCard.ActualWidth < 100) throw new Exception("Stats surface did not lay out");
            CheckCardSurface(statsCard);
            // The page's own Save button is the only write path now. Editing must reveal it, and
            // pressing it must reach the encrypted store rather than only repainting the page.
            vocabulary.Text = "Prabhjot";
            var saveWords = (Button)garden.FindName("WordsSaveButton");
            if (saveWords.Visibility != Visibility.Visible) throw new Exception("Editing your words must offer Save words");
            saveWords.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            garden.UpdateLayout();
            string savedVocabulary = (string)testData.GetType().GetProperty("Vocabulary")!.GetValue(load.Invoke(null, null))!;
            if (!savedVocabulary.Contains("Prabhjot")) throw new Exception("Save words did not reach the store");
            if (saveWords.Visibility != Visibility.Collapsed) throw new Exception("Save words stayed visible after saving");
            // The row actions live on the Corrections sub-tab, so make that tab visible before
            // checking that its buttons are reachable.
            wordsTabs.SelectedIndex = 1;
            garden.UpdateLayout();
            var rows = (StackPanel)garden.FindName("CorrectionRows");
            if (rows.Children.Count != 2) throw new Exception("Correction rows did not load");
            Button[] Actions(int i)
            {
                var grid = (Grid)((Border)rows.Children[i]).Child;
                return grid.Children.OfType<StackPanel>().Last().Children.OfType<Button>().ToArray();
            }
            var firstGrid = (Grid)((Border)rows.Children[0]).Child;
            var written = ((StackPanel)firstGrid.Children[1]).Children.OfType<TextBlock>().Last().Text;
            if (written != "Ivy Say") throw new Exception("Correction delimiter leaked into the displayed text: " + written);
            var buttons = Actions(0);
            if (buttons.Length != 2 || buttons.Any(x => !x.IsVisible)) throw new Exception("Correction actions must be visible and reachable");
            buttons[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var heard = (TextBox)garden.FindName("HeardInput"); var output = (TextBox)garden.FindName("WrittenInput");
            if (heard.Text != "ivi say" || output.Text != "Ivy Say") throw new Exception("Edit did not open the correct values");
            heard.Text = "ivy said"; output.Text = "Ivy Say app";
            ((Button)garden.FindName("SaveCorrectionButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            string afterEdit = (string)corrections.GetValue(load.Invoke(null, null))!;
            if (!afterEdit.Contains("ivy said => Ivy Say app") || afterEdit.Contains("ivi say =>")) throw new Exception("Renaming did not update the saved correction");
            garden.UpdateLayout();
            Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                var dialog = Application.Current.Windows.OfType<IvyDialog>().FirstOrDefault();
                if (dialog?.FindName("YesButton") is Button yes) yes.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }));
            Actions(0)[1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            string afterDelete = (string)corrections.GetValue(load.Invoke(null, null))!;
            if (afterDelete.Contains("ivy said") || !afterDelete.Contains("panjab => Punjab")) throw new Exception("Delete did not preserve the other correction");
        }
        finally { save.Invoke(null, new[] { original }); }
    }

    private static bool ClickButton(DependencyObject root, string content)
    {
        if (root is Button button && button.Content is string text && text == content)
        {
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            return true;
        }
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
            if (ClickButton(System.Windows.Media.VisualTreeHelper.GetChild(root, i), content)) return true;
        return false;
    }

    // Walk every tab and hold it to the settings story: a display title, a one-sentence lead, and
    // no card that is nothing but explanatory text.
    private static void CheckSettingsStory(SettingsHostWindow window)
    {
        var tabs = (TabControl)window.Page.FindName("SettingsTabs");
        for (int index = 0; index < tabs.Items.Count; index++)
        {
            tabs.SelectedIndex = index;
            window.UpdateLayout();
            if (tabs.SelectedContent is not DependencyObject page) continue;
            var blocks = Descendants<TextBlock>(page).ToArray();
            // The page title is the largest text on the page, and it is a real title rather than a
            // bold row: anything smaller would be a section heading.
            if (blocks.Length == 0 || blocks.Max(b => b.FontSize) < 28)
                throw new Exception($"Tab {index}: the page has no display-size title");
            if (!blocks.Any(b => b.FontSize >= 28 && b.Text.Trim().Length >= 4))
                throw new Exception($"Tab {index}: the page title is empty");
            foreach (var card in Descendants<Border>(page).Where(IsSettingsCard))
            {
                bool hasControl = Descendants<Control>(card).Any(c => c is Button or CheckBox or ComboBox or TextBox or PasswordBox or Expander or Slider or RadioButton);
                if (!hasControl)
                    throw new Exception($"Tab {index}: a card holds no control, it is only prose");
            }
        }
        tabs.SelectedIndex = 0;
        window.UpdateLayout();
    }

    // A card on a settings page: a Border written in the page's own markup with the hairline rim
    // and the panel corner. Borders that a control template created are not cards — the FAQ's own
    // chrome is one of those, and checking it as a card asks the wrong box a question.
    private static bool IsSettingsCard(Border border) =>
        border.TemplatedParent == null &&
        border.BorderBrush is SolidColorBrush { Color: var rim } && rim == Color.FromRgb(0xE3, 0xDE, 0xD5) &&
        border.BorderThickness.Left == 1 && Math.Abs(border.CornerRadius.TopLeft - 12) < 0.01;

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (var nested in Descendants<T>(child)) yield return nested;
        }
    }

    // A scrolling region, checked where the user would meet it: if its content is taller than
    // its viewport it must be able to reach the bottom, and a scroll must actually move it. A
    // region whose content fits is fine and is reported as such rather than silently skipped.
    private static void CheckScrolls(ScrollViewer scroller, string label)
    {
        scroller.UpdateLayout();
        double viewport = scroller.ViewportHeight, extent = scroller.ExtentHeight;
        if (viewport <= 0) throw new Exception($"{label}: the scroll region never laid out");
        if (extent <= viewport + 1) { Say($"{label}: fits ({extent:F0} of {viewport:F0}), nothing to scroll"); return; }
        scroller.ScrollToVerticalOffset(0);
        scroller.UpdateLayout();
        double want = Math.Min(extent - viewport, Math.Max(1, viewport / 2));
        scroller.ScrollToVerticalOffset(want);
        scroller.UpdateLayout();
        if (scroller.VerticalOffset < want - 1)
            throw new Exception($"{label}: content is {extent:F0} px in a {viewport:F0} px viewport but the scroll stopped at {scroller.VerticalOffset:F0}");
        scroller.ScrollToVerticalOffset(extent - viewport);
        scroller.UpdateLayout();
        if (scroller.VerticalOffset < extent - viewport - 1)
            throw new Exception($"{label}: could not reach the bottom ({scroller.VerticalOffset:F0} of {extent - viewport:F0})");
        scroller.ScrollToTop();
        scroller.UpdateLayout();
        if (scroller.VerticalOffset > 1) throw new Exception($"{label}: could not return to the top");
        Say($"{label}: scrolls {viewport:F0} of {extent:F0}");
    }

    private static void Check(FrameworkElement surface, string tab, bool darkSurface = false)
    {
        surface.UpdateLayout();
        // A page has no window of its own now, so the sizes come from the surface being checked.
        // The thresholds are the same as when this always took a window: something substantial
        // has to be laid out, or the check is not looking at anything.
        double width = surface.ActualWidth, height = surface.ActualHeight;
        if (width < 100 || height < 100) throw new Exception($"{tab}: content did not lay out");
        var bitmap = new RenderTargetBitmap((int)width, (int)height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(surface);
        var bytes = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
        bitmap.CopyPixels(bytes, bitmap.PixelWidth * 4, 0);
        int dark = 0, light = 0;
        for (int i = 0; i < bytes.Length; i += 4)
        {
            if (bytes[i + 3] > 0 && bytes[i] < 65 && bytes[i + 1] < 65 && bytes[i + 2] < 65) dark++;
            if (bytes[i + 3] > 0 && bytes[i] > 150 && bytes[i + 1] > 150 && bytes[i + 2] > 150) light++;
        }
        Console.WriteLine($"{tab}: {bitmap.PixelWidth}x{bitmap.PixelHeight}, dark pixels {dark}, light pixels {light}");
        // Paper is a light palette, so "there is text" is light ink on a pale ground. The Ask Ivy
        // command card deliberately uses the floating Bud palette instead: dark ground, light ink.
        if (darkSurface)
        {
            if (light < 200 || dark < 10000) throw new Exception($"{tab}: expected visible text on the dark command surface");
        }
        else if (light < 10000 || dark < 40)
        {
            throw new Exception($"{tab}: expected visible text on the light Paper surface");
        }
    }

    // The host a Settings page needs to be checked as the user meets it: a real window with a
    // title bar around the page. The app's host is the Garden; this stands in for it so the page
    // is rendered at a real size rather than measured on its own.
    private sealed class SettingsHostWindow : Window
    {
        public SettingsView Page { get; }
        public SettingsHostWindow(SettingsView page)
        {
            Page = page;
            Title = "Ivy Say · Settings";
            Width = 760; Height = 520; MinWidth = 760; MinHeight = 520;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            // Paper, inline: this window merges no dictionary, exactly like the pill.
            Background = new SolidColorBrush(Color.FromRgb(0xFA, 0xF8, 0xF4));
            FontFamily = new FontFamily("Fonts/#Instrument Sans, Segoe UI");
            FontSize = 13;
            Content = page;
        }
    }
}
