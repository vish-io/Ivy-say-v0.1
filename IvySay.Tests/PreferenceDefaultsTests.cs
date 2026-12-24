using System.Text.Json;
using IvySay;
using Xunit;
public class PreferenceDefaultsTests
{
    [Fact] public void NewInstallationHasRequestedDefaults()
    {
        var p = new Preferences(); var shortcut = ShortcutBinding.From(p);
        Assert.Equal("en", p.Language);
        Assert.Equal("auto", p.TranscriptionMode);
        Assert.Equal(24, p.CompressionKbps);
        // Speaking-length transcription is fixed on, starting at 14 seconds. The setting and its
        // seconds box left Settings, so these are the product's values, not somebody's file.
        Assert.True(Preferences.TranscribeWhileSpeaking); Assert.Equal(14, Preferences.TranscribeAfterSeconds);
        Assert.True(p.SmartFormatterRouting); Assert.Equal(33, p.FormatterWordThreshold);
        // Standalone defaults start unbound; first-run setup binds a modified dictation shortcut.
        Assert.False(shortcut.Valid);
        Assert.Equal(0x5A, p.UndoShortcutKey); Assert.Equal(3u, p.UndoShortcutModifiers);
        // Ask Ivy is a product feature, so it ships bound; the bubble is on by default.
        Assert.Equal(ShortcutBinding.CommandDefaultKey, p.CommandShortcutKey);
        Assert.Equal(ShortcutBinding.CommandDefaultModifiers, p.CommandShortcutModifiers);
        Assert.True(p.ShowSelectionBubble);
        Assert.Equal("Guarded", p.SecurityLevel); Assert.True(p.UseAppContext); Assert.True(p.StatusSounds);
        Assert.False(p.StreamDirect);
        Assert.False(p.HistoryEnabled); Assert.False(p.HistoryAudioEnabled); Assert.Equal(30, p.HistoryDays);
        Assert.True(p.UseNearbyText); Assert.False(p.ShareNearbyText);
        // Fixed behaviour, not preferences: these used to be switches and now have one answer.
        Assert.False(p.EditBasedFormatting); Assert.True(p.CleanHesitations); Assert.False(p.ShowTestingTools);
        Assert.False(p.StreamDirect); Assert.True(p.StartOnLogin); Assert.False(p.HidePillWhenIdle);
        Assert.False(p.VoiceCommandsEnabled);
        // The microphone is held open by default: a sleeping endpoint was the cause of the
        // "fails after a few minutes" bug, so the fix must not be opt-in.
        Assert.True(p.KeepMicrophoneReady);
        // The pipeline & comparison window is diagnostic, not part of dictating.
        Assert.False(p.ShowComparison);
        Assert.DoesNotContain("WarmConnection", JsonSerializer.Serialize(p));
        // A first launch centres the bar: no remembered position, and no first-run screen for
        // somebody who is not actually on a first run.
        Assert.Null(p.PillAnchorX);
        Assert.False(p.WelcomeSeen);
        Assert.False(p.ReviewOfferSeen);
    }
    [Fact] public void ExistingSavedChoicesArePreservedExceptTheRemovedOnes()
    {
        var p = Preferences.ParseExisting("{\"TranscriptionModel\":\"whisper-large-v3\",\"Language\":\"pa\",\"Shortcut\":\"CtrlShiftSpace\",\"SecurityLevel\":\"Guarded\",\"CompressionKbps\":0,\"EnableChunking\":false,\"FormatterWordThreshold\":120,\"UseAppContext\":false,\"StatusSounds\":false,\"Polish\":false,\"WarmConnection\":false}");
        Assert.Equal("pa", p.Language);
        Assert.Equal(0, p.CompressionKbps);
        // The switch point and the safety level are fixed; app context is a separate privacy
        // choice and now keeps the value the user saved.
        Assert.Equal(33, p.FormatterWordThreshold);
        Assert.False(p.UseAppContext);
        Assert.Equal("Guarded", p.SecurityLevel);
        // Sounds are fixed behaviour now, so a saved false does not survive.
        Assert.True(p.StatusSounds);
        Assert.Equal(new ShortcutBinding(0x20, 6, false), ShortcutBinding.From(p));
    }
    [Fact] public void ThePolishSwitchIsGoneButOldFilesStillParse()
    {
        string json = JsonSerializer.Serialize(new Preferences());
        Assert.DoesNotContain("Polish", json);
        // A legacy field is retained as unknown data by JsonExtensionData, but it has no
        // property and cannot turn the formatter off.
        var legacy = Preferences.ParseExisting("""{"Polish":false}""");
        Assert.Equal("clean", legacy.FormattingMode);
        Assert.True(legacy.SmartFormatterRouting);
    }

    [Fact] public void AppContextAndNearbyReadingAreIndependentPrivacyChoices()
    {
        var off = Preferences.ParseExisting("""{"UseAppContext":false,"UseNearbyText":false,"ShareNearbyText":true,"NearbySharingChoiceMade":true}""");
        Assert.False(off.UseAppContext);
        Assert.False(off.UseNearbyText);
        Assert.False(off.ShareNearbyText); // Sharing cannot survive without reading.

        var localOnly = Preferences.ParseExisting("""{"UseAppContext":false,"UseNearbyText":true,"ShareNearbyText":false,"NearbySharingChoiceMade":true}""");
        Assert.False(localOnly.UseAppContext);
        Assert.True(localOnly.UseNearbyText);
        Assert.False(localOnly.ShareNearbyText);

        var shared = Preferences.ParseExisting("""{"UseAppContext":true,"UseNearbyText":true,"ShareNearbyText":true,"NearbySharingChoiceMade":true}""");
        Assert.True(shared.UseAppContext);
        Assert.True(shared.UseNearbyText);
        Assert.True(shared.ShareNearbyText);
    }

    [Fact] public void TheModelAndStreamingChoicesAreNoLongerSaved()
    {
        // Two questions left the product: which Whisper model, and whether to transcribe while
        // speaking. They must not survive as settings, or a future screen could offer them again.
        string json = JsonSerializer.Serialize(new Preferences());
        Assert.DoesNotContain("TranscriptionModel", json);
        Assert.DoesNotContain("EnableChunking", json);
        Assert.DoesNotContain("ChunkThreshold", json);
        // Retired settings remain inactive but are retained as unknown fields for forward compatibility.
        var p = Preferences.ParseExisting("""{"EnableChunking":false,"ChunkThresholdSeconds":120,"TranscriptionModel":"whisper-large-v3"}""");
        Assert.True(Preferences.TranscribeWhileSpeaking);
        Assert.Equal(14, Preferences.TranscribeAfterSeconds);
        Assert.Contains("TranscriptionModel", JsonSerializer.Serialize(p));
    }

    [Fact] public void ACommandShortcutNeverStealsDictationOrUndo()
    {
        // A saved command key that equals undo (or dictation) must not shadow it. If the shipped
        // Ask Ivy default is the colliding key, leave Ask Ivy unbound instead.
        var undoCollision = Preferences.ParseExisting("""{"UndoShortcutKey":82,"UndoShortcutModifiers":3,"CommandShortcutKey":82,"CommandShortcutModifiers":3}""");
        Assert.Equal(0, undoCollision.CommandShortcutKey);
        Assert.Equal(0u, undoCollision.CommandShortcutModifiers);
        var dictationCollision = Preferences.ParseExisting("""{"ShortcutKey":82,"ShortcutModifiers":3,"CommandShortcutKey":82,"CommandShortcutModifiers":3}""");
        Assert.Equal(0, dictationCollision.CommandShortcutKey);
        // A different saved command key that collides falls back to the shipped default.
        var otherCollision = Preferences.ParseExisting("""{"UndoShortcutKey":90,"UndoShortcutModifiers":3,"CommandShortcutKey":90,"CommandShortcutModifiers":3}""");
        Assert.Equal(ShortcutBinding.CommandDefaultKey, otherCollision.CommandShortcutKey);
        Assert.Equal(ShortcutBinding.CommandDefaultModifiers, otherCollision.CommandShortcutModifiers);
    }

    [Fact] public void OlderMissingValuesKeepOldDefaults()
    {
        var p = Preferences.ParseExisting("{\"AlwaysReview\":true}");
        Assert.Equal("Guarded", p.SecurityLevel); Assert.Equal("auto", p.Language); Assert.Equal(0, p.CompressionKbps);
        Assert.Equal(33, p.FormatterWordThreshold);
        Assert.True(p.UseAppContext); Assert.True(p.StatusSounds);
        // A file with no shortcut at all leaves dictation unbound rather than inventing a key.
        Assert.False(ShortcutBinding.From(p).Valid);
    }
}

/// <summary>
/// The pipeline &amp; comparison window shipped reachable only through the testing-tools panel,
/// so a preference already saved as true kept opening it with nothing visible to turn it off.
/// These pin both halves of the fix: it is off by default, and one inherited true is reset once.
/// </summary>
public class ComparisonWindowPreferenceTests
{
    [Fact]
    public void NewInstallationDoesNotOpenTheComparisonWindow()
    {
        var preferences = new Preferences();
        Assert.False(preferences.ShowComparison);
        Assert.False(preferences.ComparisonSettingMigrated);
    }

    [Fact]
    public void AnInheritedTrueIsResetOnceAndOnlyOnce()
    {
        // A file from a build that enabled it: no migration marker, ShowComparison true.
        var legacy = Preferences.ParseExisting("{\"ShowComparison\":true}");
        Assert.False(legacy.ShowComparison);
        Assert.True(legacy.ComparisonSettingMigrated);

        // The user then turns it on deliberately; the marker is now written, so their choice
        // survives every later load.
        string chosen = "{\"ShowComparison\":true,\"ComparisonSettingMigrated\":true}";
        Assert.True(Preferences.ParseExisting(chosen).ShowComparison);
        Assert.True(Preferences.ParseExisting(chosen).ShowComparison);

        // And turning it off stays off.
        Assert.False(Preferences.ParseExisting("{\"ShowComparison\":false,\"ComparisonSettingMigrated\":true}").ShowComparison);
    }
}

/// <summary>
/// These settings left Settings because a product does not ask. The half that matters is the
/// file: a preferences.json written while the switches existed must not be able to keep a
/// different answer alive after the upgrade.
/// </summary>
public class RemovedOptionsCannotBeRestoredFromDiskTests
{
    [Fact]
    public void FixedBehaviourSurvivesAnOldFileThatDisagrees()
    {
        var p = Preferences.ParseExisting("""
            {"EditBasedFormatting":true,"CleanHesitations":false,"StreamDirect":true,"StartOnLogin":false,
             "HidePillWhenIdle":true,"UseAppContext":false,"UseNearbyText":false,"ShareNearbyText":false,
             "SmartFormatterRouting":false,"FormatterWordThreshold":120,"Polish":false,"SecurityLevel":"Unrestricted"}
            """);
        Assert.False(p.EditBasedFormatting);
        Assert.True(p.CleanHesitations);
        Assert.False(p.StreamDirect);
        Assert.False(p.StartOnLogin);
        Assert.False(p.HidePillWhenIdle);
        Assert.False(p.UseAppContext);
        Assert.False(p.UseNearbyText);
        Assert.False(p.ShareNearbyText);
        Assert.True(p.SmartFormatterRouting);
        Assert.Equal(33, p.FormatterWordThreshold);
        Assert.Equal("Guarded", p.SecurityLevel);
    }

    [Fact]
    public void AnUnusableUndoShortcutFallsBackToTheShippedOne()
    {
        // Key 0 is "unbound", and a modifier-only key can never be registered. Both must be
        // repaired on load rather than left to fail silently at startup.
        var none = Preferences.ParseExisting("""{"UndoShortcutKey":0,"UndoShortcutModifiers":0}""");
        Assert.Equal(0x5A, none.UndoShortcutKey);
        var modifier = Preferences.ParseExisting("""{"UndoShortcutKey":17,"UndoShortcutModifiers":2}""");
        Assert.Equal(0x5A, modifier.UndoShortcutKey);
        // The old global bare backtick is migrated; a modified custom binding is retained.
        var legacy = Preferences.ParseExisting("""{"UndoShortcutKey":192,"UndoShortcutModifiers":0}""");
        Assert.Equal(0x5A, legacy.UndoShortcutKey); Assert.Equal(3u, legacy.UndoShortcutModifiers);
        var custom = Preferences.ParseExisting("""{"UndoShortcutKey":192,"UndoShortcutModifiers":2}""");
        Assert.Equal(0xC0, custom.UndoShortcutKey); Assert.Equal(2u, custom.UndoShortcutModifiers);
        var chosen = Preferences.ParseExisting("""{"UndoShortcutKey":90,"UndoShortcutModifiers":3}""");
        Assert.Equal(90, chosen.UndoShortcutKey); Assert.Equal(3u, chosen.UndoShortcutModifiers);
    }

    [Fact]
    public void ChoosableSettingsAreStillHonoured()
    {
        // The line this change must not cross: only the removed options are pinned.
        var p = Preferences.ParseExisting("""{"HistoryDays":7,"FormattingMode":"concise","CompressionKbps":48,"KeepMicrophoneReady":false}""");
        Assert.Equal(7, p.HistoryDays);
        Assert.Equal("concise", p.FormattingMode);
        Assert.Equal(48, p.CompressionKbps);
        Assert.False(p.KeepMicrophoneReady);
    }
}

public class ForwardCompatiblePreferencesTests
{
    [Fact]
    public void UnknownFieldsSurviveLoadAndSerialization()
    {
        const string json = """{"PillAnchorX":412.5,"ReviewOfferSeen":true,"WelcomeSeen":true,"futureSetting":{"enabled":true,"count":42}}""";
        var preferences = Preferences.ParseExisting(json);
        preferences.ShowVine = false;
        var roundTrip = Preferences.ParseExisting(JsonSerializer.Serialize(preferences));
        Assert.Equal(412.5, roundTrip.PillAnchorX);
        Assert.True(roundTrip.ReviewOfferSeen);
        Assert.True(roundTrip.WelcomeSeen);
        Assert.False(roundTrip.ShowVine);
        Assert.Equal(42, roundTrip.AdditionalProperties!["futureSetting"].GetProperty("count").GetInt32());
    }
}
