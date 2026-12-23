using IvySay;
using Xunit;

public class DiagnosticsStoreTests
{
    [Fact]
    public void LocalActivationOnlyObservesActionsAfterConsentAndDaySeven()
    {
        DateTime start = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var initial = new ActivationProgress(start);
        var key = initial.Observe(start.AddDays(1), true, false);
        Assert.NotNull(key.KeyReadyUtc);
        Assert.Null(key.FirstDictationUtc);
        Assert.Null(key.ReturnedDay7Utc);
        var first = key.Observe(start.AddDays(2), true, true);
        Assert.NotNull(first.FirstDictationUtc);
        Assert.Null(first.Observe(start.AddDays(6), true, false).ReturnedDay7Utc);
        Assert.NotNull(first.Observe(start.AddDays(7), true, false).ReturnedDay7Utc);
        Assert.Equal(first, first.Observe(start.AddDays(-1), true, true));
    }

    [Fact]
    public void DefaultsOff() => Assert.False(new Preferences().DiagnosticsEnabled);

    [Fact]
    public void StateTransitionsUseAllowlistedKindsAndBoundedTimings()
    {
        string dir = Path.Combine(Path.GetTempPath(), "ivy-diagnostics-test-" + Guid.NewGuid());
        try
        {
            var store = new DiagnosticsStore(dir);
            store.Record(new DiagnosticEvent(DateTime.UtcNow, DiagnosticKind.StateListening, DurationMs: 125));
            store.Record(new DiagnosticEvent(DateTime.UtcNow, DiagnosticKind.StateWorking, DurationMs: 3610000));
            var item = Assert.Single(store.Read());
            Assert.Equal(DiagnosticKind.StateListening, item.Kind);
            Assert.Equal(125, item.DurationMs);
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    [Fact]
    public void BoundedHistoryIgnoresCorruptionAndClears()
    {
        string dir = Path.Combine(Path.GetTempPath(), "ivy-diagnostics-test-" + Guid.NewGuid());
        try
        {
            var store = new DiagnosticsStore(dir);
            for (int i = 0; i < 210; i++)
                store.Record(new DiagnosticEvent(DateTime.UtcNow, DiagnosticKind.TranscriptionComplete, DiagnosticStage.Transcription, DurationMs: i));
            Assert.Equal(200, store.Read().Count);
            Assert.Equal(10, store.Read()[0].DurationMs);
            Assert.True(new FileInfo(Path.Combine(dir, "events.jsonl")).Length <= DiagnosticsStore.MaxBytes);
            File.AppendAllText(Path.Combine(dir, "events.jsonl"), "not json\n");
            Assert.Equal(200, store.Read().Count);
            store.Clear();
            Assert.Empty(store.Read());
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    [Fact]
    public void RejectsUntrustedStringsAndInvalidValues()
    {
        string dir = Path.Combine(Path.GetTempPath(), "ivy-diagnostics-test-" + Guid.NewGuid());
        try
        {
            var store = new DiagnosticsStore(dir);
            store.Record(new DiagnosticEvent(DateTime.UtcNow, DiagnosticKind.Crash, ExceptionTypes: "secret-path"));
            store.Record(new DiagnosticEvent(DateTime.UtcNow, DiagnosticKind.Crash, StackHash: "private data"));
            store.Record(new DiagnosticEvent(DateTime.UtcNow, DiagnosticKind.Crash, AppVersion: "C:\\private\\file"));
            store.Record(new DiagnosticEvent(DateTime.UtcNow, DiagnosticKind.Crash, Build: "gsk_abc"));
            store.Record(new DiagnosticEvent(DateTime.UtcNow, DiagnosticKind.Crash, Architecture: "private"));
            Assert.Empty(store.Read());
            Assert.False(Directory.Exists(dir));
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }
    [Fact]
    public void OptInGateOnlyWritesWhileEnabledAndRetainsHistoryUntilClear()
    {
        string dir = Path.Combine(Path.GetTempPath(), "ivy-diagnostics-test-" + Guid.NewGuid());
        try
        {
            bool enabled = false;
            var sink = new OptInDiagnosticsSink(new DiagnosticsStore(dir), () => enabled);
            var item = new DiagnosticEvent(DateTime.UtcNow, DiagnosticKind.WelcomeShown);
            sink.Record(item);
            Assert.False(Directory.Exists(dir));
            enabled = true;
            sink.Record(item);
            enabled = false;
            sink.Record(item);
            Assert.Single(sink.Read());
            sink.Clear();
            Assert.Empty(sink.Read());
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    [Fact]
    public void CorruptAndUnknownFieldsCannotEnterExportedEvents()
    {
        string dir = Path.Combine(Path.GetTempPath(), "ivy-diagnostics-test-" + Guid.NewGuid());
        try
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "events.jsonl"), "bad json\n" +
                "{\"TimestampUtc\":\"2025-01-01T00:00:00Z\",\"Kind\":\"Crash\",\"Secret\":\"private transcript\"}\n");
            var store = new DiagnosticsStore(dir);
            var item = Assert.Single(store.Read());
            Assert.DoesNotContain("private", System.Text.Json.JsonSerializer.Serialize(item));
            store.Record(new DiagnosticEvent(DateTime.UtcNow, DiagnosticKind.UpdateSucceeded));
            Assert.DoesNotContain("private", File.ReadAllText(Path.Combine(dir, "events.jsonl")));
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }
}
