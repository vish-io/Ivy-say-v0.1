using System.Windows;

namespace IvySay;

// The pill is the app's only permanent window, so an unhandled exception there used to look
// exactly like the app quitting for no reason when the user right-clicked it. The menu open
// handler and the tray callbacks are the most common place for a stray exception, because
// they touch preferences, the session state and Win32 screens. These guard rails keep a
// single failed action from taking the whole app down.
internal static class CrashGuard
{
    private static int reported;

    public static void Install(Application app)
    {
        app.DispatcherUnhandledException += (_, e) =>
        {
            // Once per run: never stack dialogs if something fails repeatedly.
            Report(e.Exception, "an unexpected error");
            e.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception exception) Report(exception, "an unexpected error");
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            // Background failures must never terminate the app.
            e.SetObserved();
        };
    }

    public static void Report(Exception exception, string context)
    {
        Diagnostics.Record(DiagnosticKind.Crash, DiagnosticStage.Application, exception);
        if (Interlocked.Exchange(ref reported, 1) == 1) return;
        try
        {
            var message = $"Ivy Say hit {context} and kept running. Your settings, key and dictation are unaffected.\n\n{Describe(exception)}\n\nIf the pill misbehaves, press Ctrl + Alt + Win + I for the menu, or quit and restart Ivy Say.";
            IvyDialog.Show(message, "Ivy Say · recovered");
        }
        catch
        {
            // Never let the reporter itself be the thing that kills the process.
        }
    }

    // A short description: the exception TYPE only. Exception messages routinely carry
    // file paths, target window titles, provider payloads and driver strings — none of which
    // belong in a dialog that may be screenshotted into a bug report. A type name is enough
    // to identify the failing subsystem.
    internal static string Describe(Exception exception)
    {
        var chain = new List<string>();
        for (Exception? current = exception; current != null && chain.Count < 3; current = current.InnerException)
            chain.Add(current.GetType().Name);
        string text = string.Join(" ← ", chain);
        return text.Length > 400 ? text[..400] + "…" : text;
    }
}
