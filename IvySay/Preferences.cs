using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace IvySay;

// Non-sensitive preferences only. Keys never belong in this file.
internal sealed class Preferences
{
    public string Language { get; set; } = "en";
    // Auto = cloud, then Windows speech; cloud = Groq only; local = Windows speech only.
    public string TranscriptionMode { get; set; } = "auto";
    public List<string> RecentLanguages { get; set; } = new();
    public string SpellingHints { get; set; } = "";
    // Empty means the user has not chosen a dictation shortcut yet. Undo has its own.
    public string Shortcut { get; set; } = "";
    public int UndoShortcutKey { get; set; } = ShortcutBinding.DefaultKey;
    public uint UndoShortcutModifiers { get; set; } = ShortcutBinding.DefaultModifiers;
    // Ask Ivy is bound on a fresh install. A saved zero from an older build means "never set",
    // not "deliberately unbound", so ParseExisting promotes it to the same default.
    public int CommandShortcutKey { get; set; } = ShortcutBinding.CommandDefaultKey;
    public uint CommandShortcutModifiers { get; set; } = ShortcutBinding.CommandDefaultModifiers;
    // The bubble reads the current selection's text locally to decide whether to appear. It never
    // sends or stores it, and this switch turns the probe off completely.
    public bool ShowSelectionBubble { get; set; } = true;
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
    // Earlier versions wrote this setting as true without asking. Never treat that as consent.
    public bool NearbySharingChoiceMade { get; set; }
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
    public bool DiagnosticsEnabled { get; set; }
    public bool HistoryEnabled { get; set; }
    public bool HistoryAudioEnabled { get; set; }
    public int HistoryDays { get; set; } = 30;
    public bool HidePillWhenIdle { get; set; } = ProductDefaults.HidePillWhenIdle;
    // On by default: the microphone sleeping between dictations was the cause of the
    // "fails after a few minutes" bug, and holding it open is what prevents it.
    public bool KeepMicrophoneReady { get; set; } = true;
    public bool PreRollEnabled { get; set; } = false;
    public bool PreRollOfferSeen { get; set; } = false;
    // The growing plant on Home and Garden. On, because it is the app's one picture of progress,
    // and hideable because somebody who finds a plant in their settings strange should not have
    // to keep it.
    public bool ShowVine { get; set; } = true;
    public bool StartOnLogin { get; set; } = ProductDefaults.StartOnLogin;
    // Written the first time the welcome screen is answered. Its only job is to stop the app
    // from re-teaching a first run it has already taught.
    public bool WelcomeSeen { get; set; }
    // Where the bar was left, or null when it has never been moved, so a first launch still
    // centres it. Only horizontal: the pill lives above the taskbar by design.
    public double? PillAnchorX { get; set; }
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
    // Preserve fields written by newer versions when an older version saves preferences.
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalProperties { get; set; }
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
        if (!SpeechLanguages.Supported(value.Language)) value.Language = "auto";
        value.TranscriptionMode = TranscriptionModes.Normalize(value.TranscriptionMode);
        value.RecentLanguages = SpeechLanguages.Remember(value.RecentLanguages, "auto");
        if (value.SpellingHints is null || value.SpellingHints.Length > 160) value.SpellingHints = "";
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
        value.HidePillWhenIdle = ProductDefaults.HidePillWhenIdle;
        value.UseAppContext = ProductDefaults.UseAppContext;
        value.UseNearbyText = ProductDefaults.UseNearbyText;
        value.ShareNearbyText = value.NearbySharingChoiceMade && value.ShareNearbyText;
        value.Polish = ProductDefaults.Polish;
        value.StatusSounds = ProductDefaults.StatusSounds;
        value.VoiceCommandsEnabled = ProductDefaults.VoiceCommandsEnabled;
        value.VoiceCommandsAutoOpen = ProductDefaults.VoiceCommandsAutoOpen;
        value.SecurityLevel = ProductDefaults.SecurityLevel;
        value.SmartFormatterRouting = ProductDefaults.SmartFormatterRouting;
        value.FormatterWordThreshold = ProductDefaults.FormatterWordThreshold;
        if (value.ShortcutKey != 0 && !ShortcutBinding.From(value).Valid) { value.ShortcutKey = 0; value.ShortcutModifiers = 0; value.ShortcutMode = "Toggle"; }
        if (value.CommandShortcutKey == 0 || !new ShortcutBinding(value.CommandShortcutKey, value.CommandShortcutModifiers, false).Valid)
        { value.CommandShortcutKey = ShortcutBinding.CommandDefaultKey; value.CommandShortcutModifiers = ShortcutBinding.CommandDefaultModifiers; }
        // Migrate the old global bare-backtick undo, including persisted defaults.
        if (value.UndoShortcutKey == 0xC0 && value.UndoShortcutModifiers == 0) { value.UndoShortcutKey = ShortcutBinding.DefaultKey; value.UndoShortcutModifiers = ShortcutBinding.DefaultModifiers; }
        if (!new ShortcutBinding(value.UndoShortcutKey, value.UndoShortcutModifiers, false).Valid) { value.UndoShortcutKey = ShortcutBinding.DefaultKey; value.UndoShortcutModifiers = ShortcutBinding.DefaultModifiers; }
        // Three global shortcuts cannot share a binding. A saved command key that collides with
        // dictation or undo falls back to the shipped Ask Ivy key; if that key is the collision,
        // leave Ask Ivy unbound rather than stealing the user's own choice.
        var dictationBinding = ShortcutBinding.From(value);
        var undoBinding = new ShortcutBinding(value.UndoShortcutKey, value.UndoShortcutModifiers, false);
        var commandBinding = new ShortcutBinding(value.CommandShortcutKey, value.CommandShortcutModifiers, false);
        static bool SameKey(ShortcutBinding a, ShortcutBinding b) => a.Valid && b.Valid && a.Key == b.Key && a.Modifiers == b.Modifiers;
        if (commandBinding.Valid && (SameKey(commandBinding, dictationBinding) || SameKey(commandBinding, undoBinding)))
        {
            bool defaultClashes = SameKey(ShortcutBinding.CommandDefault, dictationBinding) || SameKey(ShortcutBinding.CommandDefault, undoBinding);
            value.CommandShortcutKey = defaultClashes ? 0 : ShortcutBinding.CommandDefaultKey;
            value.CommandShortcutModifiers = defaultClashes ? 0 : ShortcutBinding.CommandDefaultModifiers;
        }
        return value;
    }
    // Kept for the audit that reads a file's intent, but it can no longer return anything except
    // the shipped level: the choice was removed, and a legacy "no checks" file must not survive.
    public static string NormalizeSecurityLevel(string? level, bool legacyAlwaysReview) => ProductDefaults.SecurityLevel;
    public void Save()
    {
        // Defaults returned after a read failure must not silently replace the user's file.
        if (!TryLoad(out _)) throw new IOException("Settings are unreadable; restore access or a known backup before saving.");
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        string temp = FilePath + ".tmp";
        try { File.WriteAllText(temp, JsonSerializer.Serialize(this)); File.Move(temp, FilePath, true); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
