using System.Windows;
using System.Windows.Controls;

namespace IvySay;

// Existing per-window permissions never imply consent to desktop capture or automatic sharing.
internal sealed class ActionSetupDialog : Window
{
    private readonly CheckBox capture;
    private readonly CheckBox share;
    private readonly CheckBox visual;
    private readonly CheckBox routing;
    private readonly CheckBox candidates;
    private readonly CheckBox decisionsOnly;
    private readonly CheckBox generative;
    private readonly CheckBox controlCandidates;
    private readonly CheckBox crossApp;
    private readonly CheckBox localSpeech;
    internal bool LocalSpeech => localSpeech.IsChecked == true;
    internal bool CaptureConsent => capture.IsChecked == true;
    internal bool ShareConsent => share.IsChecked == true;
    internal bool ControlCandidateConsent => controlCandidates.IsChecked == true;
    internal bool DecisionsOnly => decisionsOnly.IsChecked == true;
    internal bool GenerativeConsent => generative.IsChecked == true;
    internal bool CrossAppConsent => crossApp.IsChecked == true;
    internal bool CandidateConsent => candidates.IsChecked == true;
    internal bool RoutingConsent => routing.IsChecked == true;
    internal bool VisualConsent => visual.IsChecked == true;
    internal bool ControlConsent => true; // Granted explicitly by Turn on Actions after the disclosure below.

    internal ActionSetupDialog(Window owner)
    {
        Owner = owner; Title = "Set up Ivy Actions"; Width = 520; SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ResizeMode = ResizeMode.NoResize;
        MaxHeight = Math.Max(350, SystemParameters.WorkArea.Height - 40);
        ShowInTaskbar = false;
        var content = new StackPanel { Margin = new Thickness(20) };
        content.Children.Add(new TextBlock { Text = "Turn on Actions and hands-free wake listening", FontSize = 18, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        content.Children.Add(new TextBlock { Margin = new Thickness(0, 12, 0, 8), TextWrapping = TextWrapping.Wrap, Text = "Ivy listens locally for Hey Ivy on the Windows default microphone. Other people or audio may trigger it. Choose local Windows speech for your request and approvals, or Groq transcription. Local speech requires an installed English Windows recognizer with dictation support. With separate permission, Groq may also receive the request as text to plan an action and Google may suggest visual steps. Local voice stop also listens during processing. Groq planning needs a Groq key; wake listening needs an English Windows recognizer." });
        content.Children.Add(new TextBlock { Margin = new Thickness(0, 4, 0, 8), TextWrapping = TextWrapping.Wrap, Text = "Optional visual assistance: when you ask Ivy to perform a task or check something, the entire visible desktop, including all monitors and sensitive information, may be captured without another prompt. It is not automatically redacted. Protected or secure content may be missing. Turn off Actions to revoke these permissions." });
        localSpeech = new CheckBox { Content = "Use local Windows speech for Actions and approvals", IsChecked = true, Margin = new Thickness(0, 4, 0, 10) };
        content.Children.Add(localSpeech);
        capture = new CheckBox { Content = "Allow capture of the entire visible desktop", Margin = new Thickness(0, 4, 0, 6) };
        share = new CheckBox { Content = "Allow sending the desktop image and my request to Google", Margin = new Thickness(0, 4, 0, 10) };
        visual = new CheckBox { Content = "Allow Google-assisted visual input", Margin = new Thickness(0, 4, 0, 10) };
        routing = new CheckBox { Content = "Allow sending each Actions request to Google for routing", Margin = new Thickness(0, 4, 0, 10) };
        candidates = new CheckBox { Content = "Allow taskbar app names to be sent to Google", Margin = new Thickness(0, 4, 0, 10) };
        controlCandidates = new CheckBox { Content = "Allow visible app control names to be sent to Google", Margin = new Thickness(0, 4, 0, 10) };
        generative = new CheckBox { Content = "Allow generative planning when Decisions cannot resolve a request", Margin = new Thickness(0, 4, 0, 10) };
        crossApp = new CheckBox { Content = "Allow visual tasks to continue in another foreground app", Margin = new Thickness(0, 4, 0, 10) };
        decisionsOnly = new CheckBox { Content = "Decisions-only action planning (experimental)", Margin = new Thickness(0, 4, 0, 10) };
        content.Children.Add(capture); content.Children.Add(share); content.Children.Add(visual); content.Children.Add(routing); content.Children.Add(candidates); content.Children.Add(controlCandidates); content.Children.Add(generative); content.Children.Add(crossApp); content.Children.Add(decisionsOnly);
        content.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10), Text = "Generative planning is optional and stays off unless selected; it may send the request to Groq and, with visual permissions, images and requests to Google. Decisions-only takes precedence even when generative planning is allowed. Decisions-only currently supports yes/no screen questions, window actions, named taskbar apps, some named app controls, text-field replacements and explicitly spoken keys. Other requests stop without a generative planner. Speech and approvals use the selected speech option. Requires desktop capture, Google sharing and routing; taskbar apps also require visual input and taskbar-name sharing; app controls and text fields need control-name sharing. Text replacement overwrites the field and may be spoken aloud; it does not send Enter. Key actions need visual input permission and may send Enter only when explicitly spoken." });
        content.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, Text = "With routing enabled, Ivy may send each Actions request to Google for routing, in addition to Groq. With taskbar names allowed, Ivy may send visible taskbar button names and positions to Google along with the request and screenshot. Names can reveal running apps and window titles. If control-name sharing is allowed, names, actions and positions of visible controls in the focused app may also be sent and can contain sensitive information. For dense screens Ivy may send the same desktop image and request up to four times in parallel with separate groups of controls. Visual assistance also repeatedly sends the whole desktop, marked previews and requests to Google for suggestions and checks. Decisions visual clicks may additionally send magnified numbered regions and the desktop several times. If cross-app continuation is allowed, Ivy may continue in another eligible foreground application after an input. The new app may contain sensitive information; each step still needs a preview and approval. Google also receives a short, transient history of action types, not the text typed. Google suggests mouse, keyboard and typing actions; Ivy checks Windows accessibility where available and can use weaker native window hit-testing for visual pointer actions. You approve each action. If a taskbar app is missing, Ivy may look through installed Windows apps locally and ask to open a unique match. Screen content may be sensitive or misleading. Ivy cannot guarantee the result. Visual assistance needs both screen permissions above and a Google key." });
        content.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, Text = "Accessible app controls also need desktop capture: Ivy shows a local marked screenshot before acting. Accessible control previews are not sent to Google unless visual assistance is used. Typing replaces the whole field and Ivy may speak the text aloud. Controls may submit or change data. Ivy cannot determine every consequence; confirm only actions you understand." });
        content.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, Text = "Both screen choices are needed for screen questions, along with a Google key. Existing window-only permissions do not grant desktop access. Other actions still ask for confirmation." });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        var cancel = new Button { Content = "Cancel", MinWidth = 85, Margin = new Thickness(0, 0, 8, 0), IsCancel = true };
        var enable = new Button { Content = "Turn on Actions", MinWidth = 115, IsDefault = true };
        enable.Click += (_, _) => {
            if (CrossAppConsent && (!VisualConsent || !CaptureConsent || !ShareConsent || !GenerativeConsent || DecisionsOnly))
            {
                IvyDialog.Show("Cross-app visual tasks require generative planning, visual input, desktop capture and Google sharing, with Decisions-only off.", "Ivy Actions");
                return;
            }
            if (DecisionsOnly && (!CaptureConsent || !ShareConsent || !RoutingConsent))
            {
                IvyDialog.Show("Decisions-only planning needs desktop capture, Google sharing and request routing. Select those permissions or turn off Decisions-only planning.", "Ivy Actions");
                return;
            }
            // Require a selected planning path, but never opt the user in automatically.
            if (!ActionPlanningPolicy.HasPlanner(DecisionsOnly, GenerativeConsent, CaptureConsent, ShareConsent, RoutingConsent, true))
            {
                IvyDialog.Show("Choose a planning path: allow generative planning, or allow desktop capture, Google sharing and request routing. Google routing also needs a Google key in Settings.", "Ivy Actions");
                return;
            }
            DialogResult = true;
        };
        buttons.Children.Add(cancel); buttons.Children.Add(enable); content.Children.Add(buttons);
        Content = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    }
}
