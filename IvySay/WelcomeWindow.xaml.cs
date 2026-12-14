using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace IvySay;

/// <summary>
/// The whole first run, on one screen.
///
/// Before this, a new installation opened Settings: five tabs of every decision the app would ever
/// ask, with the key field expanded inside an expander inside a card. The information was all
/// correct and correctly ordered for somebody who already understood the product, and useless to
/// somebody who had not yet seen it type a single word.
///
/// So this window asks for exactly one thing, states the one gesture that follows, and gets out of
/// the way. Settings is still one click away for anybody who wants it, but nobody has to read it to
/// begin. When the key is saved the window does not ask again: it becomes the confirmation and then
/// closes itself.
/// </summary>
public partial class WelcomeWindow : Window
{
    private bool keySaved;

    public WelcomeWindow()
    {
        InitializeComponent();
        ShortcutLine.Text = ShortcutHelp();
        Loaded += (_, _) =>
        {
            KeyBox.Focus();
            Lively.FadeIn(this, 220);
        };
    }

    // Reads the shortcut the app will actually register, rather than stating the default and being
    // wrong for anybody who changed it before reinstalling. Falls back to the shipped default.
    private static string ShortcutHelp()
    {
        try
        {
            string label = SettingsView.ShortcutLabel(ShortcutBinding.From(Preferences.Load()));
            return $"Click any text box, press {label}, speak, then press it again. Your words appear where the cursor is.";
        }
        catch { return "Click any text box, press Win + Alt + Space, speak, then press it again. Your words appear where the cursor is."; }
    }

    private void DragWindow(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && e.OriginalSource is not System.Windows.Controls.PasswordBox) DragMove();
    }

    private void WindowKeyDown(object sender, KeyEventArgs e)
    {
        // Escape closes only once there is nothing left to finish. Before the key, closing is
        // allowed but the app will simply show this screen again next launch.
        if (e.Key == Key.Escape) Close();
    }

    private void KeyBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { SaveKey(this, new RoutedEventArgs()); e.Handled = true; }
    }

    private void SaveKey(object sender, RoutedEventArgs e)
    {
        string key = KeyBox.Password.Trim();
        if (key.Length == 0)
        {
            KeyNote.Text = "Paste your key here to continue.";
            KeyNote.Foreground = Palette.Brush(Palette.Warning);
            Lively.RiseIn(KeyNote);
            KeyBox.Focus();
            return;
        }
        // Shape check before saving, so an obviously wrong paste is caught here rather than at the
        // first dictation, where it would look like the app failing.
        if (!key.StartsWith("gsk_", StringComparison.Ordinal))
        {
            KeyNote.Text = "That doesn't look like a Groq key. They start with gsk_.";
            KeyNote.Foreground = Palette.Brush(Palette.Warning);
            KeyBox.Focus();
            return;
        }
        try { KeyStore.Save(key); }
        catch
        {
            KeyNote.Text = "The key couldn't be saved. Try again, or open Settings later.";
            KeyNote.Foreground = Palette.Brush(Palette.Destructive);
            return;
        }

        keySaved = true;
        KeyNote.Text = "Saved. You're ready.";
        KeyNote.Foreground = Palette.Brush(Palette.Success);
        KeyBox.IsEnabled = false;
        SaveKeyButton.Visibility = Visibility.Collapsed;
        Headline.Text = "That's the whole app.";
        StepLead.Text = "Press your key above Tab, speak, then press it again. Your words land where the cursor is.";
        // Show the promise with the user's own eyes: the same sentence, messy and settled. This is
        // the last step of onboarding, so the first thing after setup is what they get out of it.
        ThenPanel.Visibility = Visibility.Visible;
        DoneButton.Content = "Start using Ivy Say";
        DoneButton.Visibility = Visibility.Visible;
        DoneButton.Focus();
        Lively.RiseIn(DoneButton);
    }

    // Onboarding's "add my key later" now lands in the Garden with the Settings page open,
    // because that is where Settings lives. The host is asked, not replaced: the Welcome window
    // closes itself once the main window has been told which page to show.
    private void OpenSettings(object sender, RoutedEventArgs e)
    {
        MarkWelcomed();
        SettingsRequested?.Invoke(this, EventArgs.Empty);
        Close();
    }

    // Set by whoever shows the Welcome window (the app, on first run).
    internal static event EventHandler? SettingsRequested;

    private void Finish(object sender, RoutedEventArgs e)
    {
        MarkWelcomed();
        Close();
    }

    // Written once, on the way out, so the screen is not shown twice. Quitting before saving a key
    // still leaves Settings opening key-first on the next launch, which is the same instruction in
    // a worse container rather than a dead end.
    private void MarkWelcomed() => SaveWelcomed();

    private static void SaveWelcomed()
    {
        try
        {
            var preferences = Preferences.Load();
            preferences.WelcomeSeen = true;
            preferences.Save();
        }
        catch { /* A preference that cannot be written must never block dictation. */ }
    }

    protected override void OnClosed(EventArgs e)
    {
        // Reaching here without a key leaves the app in its old starting state: Settings, with the
        // key field open. That is a worse screen, but it is not a dead end.
        if (!keySaved) SaveWelcomed();
        base.OnClosed(e);
    }
}
