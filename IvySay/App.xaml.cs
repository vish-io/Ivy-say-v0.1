using System.Windows;

namespace IvySay;
public partial class App : Application
{
    private System.Threading.Mutex? instance;
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Before any window exists: a failed menu or tray action must not look like a quit.
        CrashGuard.Install(this);
        // Windows high contrast is a user choice, not a theme variant. Apply it to every window
        // as it loads and again when the setting changes while Ivy Say is running.
        HighContrastPalette.Install(this);
        instance = new System.Threading.Mutex(true, @"Local\IvySay.SingleInstance", out bool created);
        bool startupLaunch = e.Args.Contains(StartupCommand.Argument, StringComparer.OrdinalIgnoreCase);
        if (!created)
        {
            // The installer can launch the app and the user can click the executable moments
            // later. That is not an error to dismiss; it is a request for the running copy.
            if (!startupLaunch)
            {
                bool running = false;
                // A first copy that is still constructing its window has not set the ready event
                // yet; give it a moment rather than falling back to an "already running" dialog.
                for (int attempt = 0; attempt < 15 && !running; attempt++)
                {
                    running = AppLaunchSignal.ExistingIsReady();
                    if (!running) System.Threading.Thread.Sleep(100);
                }
                if (running) AppLaunchSignal.RequestShowGarden();
                else IvyDialog.Show("Ivy Say is already running.", "Ivy Say");
            }
            Shutdown();
            return;
        }
        MainWindow window;
        try
        {
            // Decide and persist first-run state before MainWindow can write preferences.
            bool onboarding = FirstRunSession.Prepare();
            LocalActivation.Observe(TranscriptionSetup.IsReady(Preferences.Load(), KeyStore.Exists));
            window = new MainWindow(startupLaunch, onboarding);
        }
        catch (Exception exception)
        {
            CrashGuard.Report(exception, "a startup error");
            Shutdown(1);
            return;
        }
        MainWindow = window;
        window.Show();
        AppLaunchSignal.MarkReady();

    }
    protected override void OnExit(ExitEventArgs e)
    {
        AppLaunchSignal.DisposeReady();
        instance?.Dispose();
        base.OnExit(e);
    }
}
