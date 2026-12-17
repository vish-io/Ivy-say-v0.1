using System.IO;
using System.Text.Json;

namespace IvySay;

// Non-sensitive preferences only. Keys never belong in this file.
internal sealed class Preferences
{
    public string Language { get; set; } = "en";
    public string SpellingHints { get; set; } = "";
    // Empty means the user has not chosen a dictation shortcut yet. Undo has its own.
    public string Shortcut { get; set; } = "";
    public int UndoShortcutKey { get; set; } = ShortcutBinding.DefaultKey;
    public uint UndoShortcutModifiers { get; set; } = ShortcutBinding.DefaultModifiers;
    public int CommandShortcutKey { get; set; }
    public uint CommandShortcutModifiers { get; set; }
    public int ShortcutKey { get; set; }
    public uint ShortcutModifiers { get; set; }
    public string ShortcutMode { get; set; } = "Toggle";
    public string? Microphone { get; set; }
    // Legacy field retained for migrating existing settings.
    public bool AlwaysReview { get; set; }
    // Pinned by ProductDefaults: safety checks are always on, and tidy-up always runs.
    public string? SecurityLevel { get; set; } = ProductDefaults.SecurityLevel;
    public bool LearnCorrections { get; set; }
    public bool LearnAppStyles { get; set; }
    public bool UsePersonalization { get; set; }
    public bool UseSnippets { get; set; }
    public bool SmartSnippets { get; set; }
    // Pinned by ProductDefaults. Kept as properties so one file describes the shipped behaviour.
    public bool EditBasedFormatting { get; set; } = ProductDefaults.EditBasedFormatting;
    public bool CleanHesitations { get; set; } = ProductDefaults.CleanHesitations;
    public string FormattingMode { get; set; } = "clean";
    // Retained only so an old file loads; both are pinned off and nothing reads them.
    public bool VoiceCommandsEnabled { get; set; } = ProductDefaults.VoiceCommandsEnabled;
    public bool VoiceCommandsAutoOpen { get; set; } = ProductDefaults.VoiceCommandsAutoOpen;
    // Retired: the separate Quick Note recording lost its only entry point, so the switch would
    // have enabled something unreachable. Kept in the file shape so old settings still parse.
    public bool QuickNotesEnabled { get; set; }
    public string QuickNotesFolder { get; set; } = "";
    public bool StatusSounds { get; set; } = ProductDefaults.StatusSounds;
    public bool UseAppContext { get; set; } = ProductDefaults.UseAppContext;
    public bool UseNearbyText { get; set; } = ProductDefaults.UseNearbyText;
    public bool ShareNearbyText { get; set; } = ProductDefaults.ShareNearbyText;
    public bool StreamDirect { get; set; } = ProductDefaults.StreamDirect;
    // The pipeline & comparison window is a diagnostic surface, not part of dictating. Off
    // unless asked for; the switch lives in Advanced and is reachable without opening the
    // testing panel.
    public bool ShowComparison { get; set; }
    // Written once when this setting moved out of the testing panel. Files older than that
    // cannot tell "the user chose this" from "a build shipped it on", so an inherited true is
    // reset to the intended default exactly once and never again after that.
    public bool ComparisonSettingMigrated { get; set; }
    // Test-only surfaces stay hidden for ordinary users unless they opt in.
    public bool ShowTestingTools { get; set; }
    public bool HistoryEnabled { get; set; }
    public bool HistoryAudioEnabled { get; set; }
    public int HistoryDays { get; set; } = 30;
    public bool HidePillWhenIdle { get; set; } = ProductDefaults.HidePillWhenIdle;
    // On by default: the microphone sleeping between dictations was the cause of the
    // "fails after a few minutes" bug, and holding it open is what prevents it.
    public bool KeepMicrophoneReady { get; set; } = true;
    // The growing plant on Home and Garden. On, because it is the app's one picture of progress,
    // and hideable because somebody who finds a plant in their settings strange should not have
    // to keep it.
    public bool ShowVine { get; set; } = true;
    public bool IvyHandsFreeTypingEnabled { get; set; }
    public bool IvyActionsEnabled { get; set; }
    public bool IvyWakeEnabled { get; set; }
    // Legacy marker: when true, Actions must be set up again before audio is sent to Groq.
    public bool IvyActionsLocalSpeech { get; set; }
    // New desktop-wide, ongoing permissions; never inferred from legacy window-only choices.
    public bool IvyDesktopCaptureConsent { get; set; }
    public bool IvyDesktopGoogleConsent { get; set; }
    public bool IvyDecisionRoutingConsent { get; set; }
    // Restricts action planning only; speech provider is chosen separately.
    public bool IvyDecisionsOnly { get; set; }
    // A new opt-in; legacy Actions settings never imply generative planning consent.
    public bool IvyGenerativePlanningConsent { get; set; }
    public bool IvyTaskbarCandidateConsent { get; set; }
    public bool IvyControlCandidateConsent { get; set; }
    public bool IvyControlConsent { get; set; }
    public bool IvyVisualControlConsent { get; set; }
    // Separate versioned consent for repeated screen capture and transmission.
    public bool IvyVisualSequenceConsent { get; set; }
    // Explicitly permits continuing visual tasks in another foreground app.
    public bool IvyVisualCrossAppConsent { get; set; }
    public bool IvyVisualInputConsent { get; set; }
    public bool IvyTypingConsent { get; set; }
    public int ActionsShortcutKey { get; set; }
    public uint ActionsShortcutModifiers { get; set; }
    public bool IvyScreenEnabled { get; set; }
    public bool IvyGoogleEnabled { get; set; }
    public bool IvyVoiceEnabled { get; set; }
    public bool IvyVoiceInteractions { get; set; } = true;
    public bool IvyVoiceHover { get; set; }
    public bool IvyVoiceIdle { get; set; }
    public bool IvyVoiceQuiet { get; set; }
    public int IvyVoiceVolume { get; set; } = 45;
    public bool StartOnLogin { get; set; } = ProductDefaults.StartOnLogin;
    // Written the first time the welcome screen is answered. Its only job is to stop the app
    // from re-teaching a first run it has already taught.
    public bool WelcomeSeen { get; set; }
    // Where the bar was left, or null when it has never been moved, so a first launch still
    // centres it. The bottom-edge anchor is in WPF device-independent screen coordinates.
    public double? PillAnchorX { get; set; }
    public double? PillAnchorY { get; set; }
    // Set the first time the safer review mode is offered after a recovery. Offered once, so it
    // cannot become a prompt the user has to keep dismissing.
    public bool ReviewOfferSeen { get; set; }
    public int CompressionKbps { get; set; } = 24;
    // Whether the first part of a dictation is transcribed while the user is still speaking.
    // Not a setting any more: the switch and its "start after N seconds" box are gone from
    // Settings. Two fixed values are kept as properties because the pipeline and the tests read
    // them and one source of truth is better than a constant in three places.
    // Recordings shorter than the threshold are never split; this is what makes "14 seconds"
    // disappear from the product without disappearing from the code.
    public const bool TranscribeWhileSpeaking = true;
    public const int TranscribeAfterSeconds = 14;
    // Pinned by ProductDefaults: the switch point is a property of the product, not a knob.
    public bool SmartFormatterRouting { get; set; } = ProductDefaults.SmartFormatterRouting;
    public int FormatterWordThreshold { get; set; } = ProductDefaults.FormatterWordThreshold;
    public bool Polish { get; set; } = true;
    private static readonly string FilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IvySay", "preferences.json");
    public static Preferences Load() { TryLoad(out var preferences); return preferences; }
    public static bool TryLoad(out Preferences preferences)
    {
        try
        {
            preferences = !File.Exists(FilePath) ? new Preferences() : ParseExisting(File.ReadAllText(FilePath));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            // An unreadable file falls back to the shipped behaviour, not to the least safe one.
            preferences = new Preferences();
            return false;
        }
    }
    internal static Preferences ParseExisting(string json)
    {
        using var document = JsonDocument.Parse(json);
        var value = JsonSerializer.Deserialize<Preferences>(json) ?? new Preferences();
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new JsonException("Preferences must be a JSON object.");
        // Missing properties in older preference files retain the earlier defaults.
        if (!root.TryGetProperty(nameof(Language), out _)) value.Language = "auto";
        if (!root.TryGetProperty(nameof(Shortcut), out _)) value.Shortcut = "";
        if (!root.TryGetProperty(nameof(SecurityLevel), out _)) value.SecurityLevel = null;
        if (!root.TryGetProperty(nameof(CompressionKbps), out _)) value.CompressionKbps = 0;
        if (!root.TryGetProperty(nameof(FormatterWordThreshold), out _)) value.FormatterWordThreshold = ProductDefaults.FormatterWordThreshold;
        if (!root.TryGetProperty(nameof(UseAppContext), out _)) value.UseAppContext = true;
        value.FormattingMode = FormattingModes.Normalize(value.FormattingMode);
        value.HistoryDays = HistoryPolicy.Days(value.HistoryDays);
        value.QuickNotesFolder ??= "";
        if (value.Language is not ("auto" or "en" or "hi" or "pa")) value.Language = "auto";
        if (value.SpellingHints is null || value.SpellingHints.Length > 160) value.SpellingHints = "";
        value.IvyVoiceVolume = Math.Clamp(value.IvyVoiceVolume, 0, 100);
        if (value.CompressionKbps is not (0 or 24 or 32 or 48)) value.CompressionKbps = 0;
        if (value.FormatterWordThreshold is < 20 or > 500) value.FormatterWordThreshold = ProductDefaults.FormatterWordThreshold;
        if (!value.ComparisonSettingMigrated)
        {
            value.ShowComparison = false;
            value.ComparisonSettingMigrated = true;
        }
        value.SecurityLevel = NormalizeSecurityLevel(value.SecurityLevel, value.AlwaysReview);
        value.AlwaysReview = false;
        if (value.Shortcut is not ("" or "AltWinSpace" or "Oem3" or "CtrlWinSpace" or "CtrlShiftSpace" or "AltShiftSpace")) value.Shortcut = "";
        if (value.ShortcutMode is not ("Toggle" or "Hold")) value.ShortcutMode = "Toggle";
        // Fixed behaviour. Anything a settings file saved while these were switches is ignored:
        // there is one answer for everyone now, and no screen left to change it.
        value.EditBasedFormatting = ProductDefaults.EditBasedFormatting;
        value.CleanHesitations = ProductDefaults.CleanHesitations;
        value.StreamDirect = ProductDefaults.StreamDirect;
        value.StartOnLogin = ProductDefaults.StartOnLogin;
        value.HidePillWhenIdle = ProductDefaults.HidePillWhenIdle;
        value.UseAppContext = ProductDefaults.UseAppContext;
        value.UseNearbyText = ProductDefaults.UseNearbyText;
        value.ShareNearbyText = ProductDefaults.ShareNearbyText;
        value.Polish = ProductDefaults.Polish;
        value.StatusSounds = ProductDefaults.StatusSounds;
        value.VoiceCommandsEnabled = ProductDefaults.VoiceCommandsEnabled;
        value.VoiceCommandsAutoOpen = ProductDefaults.VoiceCommandsAutoOpen;
        value.SecurityLevel = ProductDefaults.SecurityLevel;
        value.SmartFormatterRouting = ProductDefaults.SmartFormatterRouting;
        value.FormatterWordThreshold = ProductDefaults.FormatterWordThreshold;
        if (value.ShortcutKey != 0 && !ShortcutBinding.From(value).Valid) { value.ShortcutKey = 0; value.ShortcutModifiers = 0; value.ShortcutMode = "Toggle"; }
        if (value.ActionsShortcutKey != 0 && !new ShortcutBinding(value.ActionsShortcutKey, value.ActionsShortcutModifiers, false).Valid) { value.ActionsShortcutKey = 0; value.ActionsShortcutModifiers = 0; }
        if (value.CommandShortcutKey != 0 && !new ShortcutBinding(value.CommandShortcutKey, value.CommandShortcutModifiers, false).Valid) { value.CommandShortcutKey = 0; value.CommandShortcutModifiers = 0; }
        if (!new ShortcutBinding(value.UndoShortcutKey, value.UndoShortcutModifiers, false).Valid) { value.UndoShortcutKey = ShortcutBinding.DefaultKey; value.UndoShortcutModifiers = ShortcutBinding.DefaultModifiers; }
        return value;
    }
    // Kept for the audit that reads a file's intent, but it can no longer return anything except
    // the shipped level: the choice was removed, and a legacy "no checks" file must not survive.
    public static string NormalizeSecurityLevel(string? level, bool legacyAlwaysReview) => ProductDefaults.SecurityLevel;
    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        string temp = FilePath + ".tmp";
        try { File.WriteAllText(temp, JsonSerializer.Serialize(this)); File.Move(temp, FilePath, true); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
