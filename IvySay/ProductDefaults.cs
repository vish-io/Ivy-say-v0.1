namespace IvySay;

// Behaviour that is no longer a choice. Ivy Say is a product, not a lab bench: these used to be
// switches in Advanced, and every one of them has a single answer that is right for everybody.
// They stay as properties so saved files, the pipeline and the tests keep one source of truth,
// but ParseExisting pins them, Settings cannot change them, and no screen offers them.
internal static class ProductDefaults
{
    // Tidy-up: hesitations are removed on this device, and the sharper model takes over at a
    // length where punctuation actually starts to matter. Both were verified on real dictation
    // and both are simply correct.
    public const bool CleanHesitations = true;
    public const bool SmartFormatterRouting = true;
    public const int FormatterWordThreshold = 33;
    // Propose edits to the exact words rather than re-writing them. Off: it is marked
    // experimental, and the writing path the product ships is the rewrite.
    public const bool EditBasedFormatting = false;
    // Tidy-up is the product. Switching it off did not merely skip the formatter: it also stopped
    // the negation and retraction checks, which is why it is no longer offered.
    public const bool Polish = true;
    // How text is delivered. This was the last thing on the Writing tab and is now fixed too.
    // ReviewReason reads this constant directly, so "every dictation is auto-typed" holds by
    // construction rather than by a preference that a file could contradict.
    public const string SecurityLevel = "Guarded";
    // Typing while words appear can leave half-written text in somebody's document. Waiting for
    // the whole result is the only answer a product can give, so there is no longer a choice.
    public const bool StreamDirect = false;
    // The one cue that the microphone is live, played as listening starts. Always on: it is the
    // only signal that the mic is open when the pill is out of sight. Nothing plays when listening
    // stops or a result lands — an "off" tone can read as a failure when the text was typed.
    public const bool StatusSounds = true;
    // Voice commands are gone entirely, not just switched off: the shell route could open cmd.exe
    // and run a spoken command, and a product should not ship that as a setting.
    public const bool VoiceCommandsEnabled = false;
    public const bool VoiceCommandsAutoOpen = false;
    // Windows sign-in start and a bar that is always there. Hiding the bar is a support surface,
    // not a preference; the tray icon and Ctrl+Alt+Win+I both remain.
    public const bool StartOnLogin = true;
    public const bool HidePillWhenIdle = false;
    // Context: which app you are typing in, and the words around the cursor. Both make the text
    // better and both are disclosed in plain words where they are described. Sharing the nearby
    // excerpt is the one that leaves the machine, and it is disclosed rather than switched off.
    public const bool UseAppContext = true;
    public const bool UseNearbyText = true;
    public const bool ShareNearbyText = true;
}
