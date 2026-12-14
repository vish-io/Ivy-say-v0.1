using System.IO;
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
        instance = new System.Threading.Mutex(true, @"Local\IvySay.SingleInstance", out bool created);
        bool startupLaunch = e.Args.Contains(StartupCommand.Argument, StringComparer.OrdinalIgnoreCase);
        if (!created) { if (!startupLaunch) IvyDialog.Show("Ivy Say is already running.", "Ivy Say"); Shutdown(); return; }
        MainWindow window;
        try { window = new MainWindow(startupLaunch); }
        catch (Exception exception)
        {
            CrashGuard.Report(exception, "a startup error");
            Shutdown(1);
            return;
        }
        MainWindow = window;
        window.Show();
        // A brand-new installation gets one screen with one thing to do. Everything else in
        // Settings can wait until the user has seen the app work once.
        Preferences.TryLoad(out var preferences);
        if (FirstRun.IsWelcomeNeeded(KeyStore.Exists, File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IvySay", "preferences.json")), preferences.WelcomeSeen))
        {
            // Welcome can hand off to Settings, which is a page of the Garden now, so the hand-off
            // is a request to the main window rather than a window being opened behind it.
            WelcomeWindow.SettingsRequested += (_, _) => window.ShowSettingsPage();
            new WelcomeWindow().Show();
        }
    }
    protected override void OnExit(ExitEventArgs e)
    {
        instance?.Dispose();
        base.OnExit(e);
    }
}
