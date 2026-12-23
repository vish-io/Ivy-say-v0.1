using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using IvySay;
using Xunit;

namespace IvySay.Tests;

/// <summary>
/// A2 — memory-only failed-audio retry. These tests cover the rules a retry has to obey without a
/// window, a microphone or a network: which failures may be retried, what the snapshot keeps, the
/// ten-minute expiry, the one-recording rule, the 64 MiB cap, and the target check that decides
/// between typing and recovery.
/// </summary>
public class FailedDictationTests
{
    private static readonly IntPtr Window = new(42), Control = new(7);
    private static readonly IntPtr OtherWindow = new(43), OtherControl = new(8);
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    // A WAV in the app's capture format: 44-byte header then 16 kHz mono 16-bit PCM at 32 kB/s.
    private static byte[] Wav(int seconds = 1)
    {
        var bytes = new byte[44 + seconds * 32000];
        bytes[0] = (byte)'R'; bytes[1] = (byte)'I'; bytes[2] = (byte)'F'; bytes[3] = (byte)'F';
        return bytes;
    }

    private static Preferences Settings(string language = "en", string? microphone = "mic-a", int kbps = 24, string mode = "clean") => new()
    {
        Language = language,
        Microphone = microphone,
        CompressionKbps = kbps,
        FormattingMode = mode,
        SpellingHints = "Anika"
    };

    private static FailedDictation Failed(byte[]? audio = null, DateTimeOffset? at = null,
        RetryFailureCategory category = RetryFailureCategory.Network, string hints = "Anika", string? appName = "Code") =>
        new(audio ?? Wav(), Settings(), hints, Window, Control, 11, appName, GroqClient.DefaultModel, category, at ?? Now);

    [Fact]
    public void IncompleteCaptureFlagsSurviveInTheMemoryOnlyRetry()
    {
        var failed = new FailedDictation(Wav(), Settings(), "", Window, Control, 11, null,
            GroqClient.DefaultModel, RetryFailureCategory.Network, Now,
            preRollUsed: true, captureLimited: true, captureInterrupted: true);
        var store = new FailedAudioStore();
        Assert.Equal(FailedAudioKeep.Kept, store.Keep(failed));
        var restored = store.Live(Now.AddMinutes(1));
        Assert.NotNull(restored);
        Assert.True(restored.PreRollUsed);
        Assert.True(restored.CaptureLimited);
        Assert.True(restored.CaptureInterrupted);
        Assert.Null(store.Live(Now.AddMinutes(10)));
    }

    [Fact]
    public void RetryRemembersOriginalFieldIdentityAndCommandWithoutHoldingAReferenceToTheInputArray()
    {
        int[] identity = { 4, 12, 91 };
        var failed = new FailedDictation(Wav(), Settings(), "", Window, Control, 11, null,
            GroqClient.DefaultModel, RetryFailureCategory.Network, Now,
            targetRuntimeId: identity, wasCommand: true);
        identity[0] = 99;
        Assert.Equal(new[] { 4, 12, 91 }, failed.TargetRuntimeId);
        Assert.True(failed.WasCommand);
    }

    // --- RT-04: what a retry is allowed to make another attempt at ---------------------------

    [Fact]
    public void TransientFailuresAreRetryable()
    {
        var cases = new (Exception Error, RetryFailureCategory Category)[]
        {
            (new HttpRequestException("offline", null, HttpStatusCode.RequestTimeout), RetryFailureCategory.Http408),
            (new HttpRequestException("offline", null, HttpStatusCode.TooManyRequests), RetryFailureCategory.Http429),
            (new HttpRequestException("offline", null, HttpStatusCode.InternalServerError), RetryFailureCategory.Http5xx),
            (new HttpRequestException("offline", null, HttpStatusCode.ServiceUnavailable), RetryFailureCategory.Http5xx),
            (new HttpRequestException("offline", null, HttpStatusCode.GatewayTimeout), RetryFailureCategory.Http5xx),
            (new HttpRequestException(HttpRequestError.ConnectionError, "offline", null), RetryFailureCategory.Network),
            (new HttpRequestException(HttpRequestError.NameResolutionError, "offline", null), RetryFailureCategory.Network),
            (new TimeoutException(), RetryFailureCategory.Timeout),
            // The provider's own 60-second budget, which cancels the request and not the dictation.
            (new OperationCanceledException(), RetryFailureCategory.Timeout),
            (new JsonException("unreadable"), RetryFailureCategory.UnreadableResponse),
            (new KeyNotFoundException(), RetryFailureCategory.UnreadableResponse),
            (new InvalidDataException("unreadable"), RetryFailureCategory.UnreadableResponse),
            (new IOException("connection reset"), RetryFailureCategory.Network),
            (new InvalidOperationException("A transcription chunk was empty."), RetryFailureCategory.UnreadableResponse),
            (new InvalidOperationException("Groq response was too large."), RetryFailureCategory.UnreadableResponse)
        };
        foreach (var (error, category) in cases)
        {
            var verdict = RetryPolicy.Classify(error, "Transcription");
            Assert.True(verdict.Retryable, $"{error.GetType().Name} / {error.Message} should be retryable");
            Assert.Equal(category, verdict.Category);
        }
    }

    [Fact]
    public void PermanentFailuresAreNotRetryable()
    {
        // RT-03: a rejected key, a bad request, a missing model and an explicit cancellation all
        // stay permanent. Offering a retry that cannot work only wastes the ten minutes.
        var cases = new (Exception Error, string Stage, bool Cancelled)[]
        {
            (new HttpRequestException("refused", null, HttpStatusCode.Unauthorized), "Transcription", false),
            (new HttpRequestException("refused", null, HttpStatusCode.Forbidden), "Transcription", false),
            (new HttpRequestException("refused", null, HttpStatusCode.BadRequest), "Transcription", false),
            (new HttpRequestException("refused", null, HttpStatusCode.NotFound), "Formatting", false),
            (new HttpRequestException("refused", null, HttpStatusCode.RequestEntityTooLarge), "Transcription", false),
            (new HttpRequestException(HttpRequestError.ConnectionError, "offline", null), "Transcription", true),
            (new HttpRequestException(HttpRequestError.ConnectionError, "offline", null), "Microphone", false),
            (new HttpRequestException(HttpRequestError.ConnectionError, "offline", null), "Insertion", false),
            (new InvalidOperationException("Focus changed before Enter; it was not sent."), "Formatting", false),
            (new InvalidOperationException("The target window changed. Text was not inserted; try again in the intended app."), "Formatting", false),
            (new InvalidOperationException("Recording was too short. Please try again."), "Microphone", false)
        };
        foreach (var (error, stage, cancelled) in cases)
        {
            var verdict = RetryPolicy.Classify(error, stage, cancelled);
            Assert.False(verdict.Retryable, $"{error.Message} at {stage} (cancelled: {cancelled}) must not offer a retry");
            Assert.Equal(RetryFailureCategory.None, verdict.Category);
        }
        Assert.False(RetryPolicy.Classify(null, "Transcription").Retryable);
    }

    [Fact]
    public void CancellingADictationIsNotAFailureToRetry()
    {
        // A user who stops a dictation meant to stop it; the audio is not kept.
        Assert.False(RetryPolicy.Classify(new OperationCanceledException(), "Formatting", userCancelled: true).Retryable);
    }

    // --- RT-05, RT-06, RT-08: one snapshot, one recording ------------------------------------

    [Fact]
    public void SnapshotKeepsTheSettingsThatWereInForceWhenItFailed()
    {
        var settings = Settings(language: "hi", microphone: "USB Microphone", kbps: 48, mode: "structured");
        var failed = new FailedDictation(Wav(), settings, "Anika Punjabi", Window, Control, 11, "Code",
            GroqClient.DefaultModel, RetryFailureCategory.Http5xx, Now);

        Assert.Equal("hi", failed.Snapshot.Language);
        Assert.Equal("Anika Punjabi", failed.Snapshot.Hints);
        Assert.Equal("USB Microphone", failed.Snapshot.Microphone);
        Assert.Equal(GroqClient.DefaultModel, failed.Snapshot.Model);
        Assert.Equal(48, failed.Snapshot.CompressionKbps);
        Assert.Equal("structured", failed.Snapshot.FormattingMode);
        Assert.Equal("Code", failed.Snapshot.AppName);
        Assert.Equal(Window, failed.Window);
        Assert.Equal(Control, failed.Control);
        Assert.Equal(11u, failed.ProcessId);

        // The snapshot is a copy, not a view: changing the settings afterwards cannot change what
        // a retry sends.
        settings.Language = "ta";
        settings.CompressionKbps = 0;
        Assert.Equal("hi", failed.Snapshot.Language);
        Assert.Equal(48, failed.Snapshot.CompressionKbps);
    }

    [Fact]
    public void OnlyOneRecordingIsHeldAndANewOneReplacesIt()
    {
        var store = new FailedAudioStore();
        store.Keep(Failed(Wav(1)));
        store.Keep(Failed(Wav(2)));

        var live = store.Live(Now);
        Assert.NotNull(live);
        // Two seconds of audio plus the 44-byte header, so the first recording is gone.
        Assert.Equal(44 + 2 * 32000, store.RetainedBytes);
        Assert.Equal(TimeSpan.FromSeconds(2), live!.CapturedDuration);
    }

    [Fact]
    public void ClearReleasesTheAudioAndTheOffer()
    {
        var store = new FailedAudioStore();
        store.Keep(Failed());
        Assert.True(store.HasAudio);
        Assert.True(store.RetainedBytes > 0);

        store.Clear();

        Assert.False(store.HasAudio);
        Assert.Equal(0, store.RetainedBytes);
        Assert.Null(store.Live(Now));
    }

    [Fact]
    public void RecordingExpiresTenMinutesAfterItFailed()
    {
        Assert.Equal(TimeSpan.FromMinutes(10), FailedDictation.Retention);
        var store = new FailedAudioStore();
        store.Keep(Failed(at: Now));

        Assert.NotNull(store.Live(Now.AddMinutes(9).AddSeconds(59)));
        Assert.NotNull(store.Live(Now.Add(FailedDictation.Retention - TimeSpan.FromTicks(1))));
        Assert.Null(store.Live(Now.AddMinutes(10)));
        // Expiry releases the bytes, not just the reference to them.
        Assert.False(store.HasAudio);
        Assert.Equal(0, store.RetainedBytes);
    }

    // --- RT-06: retrying never extends the ten minutes --------------------------------------

    [Fact]
    public void RetryingCarriesTheOriginalFailureTimeForward()
    {
        var held = Failed(at: Now);
        var atNineMinutes = Now.AddMinutes(9);

        Assert.Equal(RetryRetention.Offer, RetryRetentionPolicy.Decide(false, true, held, atNineMinutes, FailedDictation.Retention));
        // The attempt gets the failure's clock, not its own: one minute left, not a fresh ten.
        DateTimeOffset failedAt = RetryRetentionPolicy.FailedAtFor(true, held, atNineMinutes);
        Assert.Equal(Now, failedAt);
        var rebuilt = new FailedDictation(Wav(), Settings(), "Anika", Window, Control, 11, "Code", GroqClient.DefaultModel,
            RetryFailureCategory.Network, failedAt);
        Assert.Equal(Now + FailedDictation.Retention, rebuilt.ExpiresAt);
        Assert.Equal(RetryRetention.Expired, RetryRetentionPolicy.Decide(false, true, rebuilt, Now.AddMinutes(10), FailedDictation.Retention));
    }

    [Fact]
    public void AFailureAfterTheWindowClosedCannotBringTheAudioBack()
    {
        // The store released the audio, so there is nothing to carry forward.
        Assert.Equal(RetryRetention.Expired, RetryRetentionPolicy.Decide(false, true, null, Now, FailedDictation.Retention));
        // A retry attempt that ends at or after the deadline is refused rather than renewed.
        var held = Failed(at: Now);
        Assert.Equal(RetryRetention.Expired, RetryRetentionPolicy.Decide(false, true, held, Now.AddMinutes(10), FailedDictation.Retention));
        Assert.Equal(RetryRetention.Expired, RetryRetentionPolicy.Decide(false, true, held, Now.AddMinutes(31), FailedDictation.Retention));
        // A retry that fails one second before the deadline still carries the original time, so
        // the offer it makes expires at the original deadline rather than a second later.
        Assert.Equal(Now, RetryRetentionPolicy.FailedAtFor(true, held, Now.AddMinutes(9).AddSeconds(59)));
        // With nothing held, the failure time is the attempt's own - which is what a fresh
        // dictation does - so a released recording cannot be resurrected by borrowing one.
        Assert.Equal(Now, RetryRetentionPolicy.FailedAtFor(false, null, Now));
    }

    [Fact]
    public void AFreshFailureStartsWithItsOwnWindow()
    {
        // A recording left over from an earlier dictation must not lend its clock to a new one.
        var stale = Failed(at: Now.AddMinutes(-9));
        var later = Now.AddMinutes(5);
        Assert.Equal(RetryRetention.Offer, RetryRetentionPolicy.Decide(false, false, stale, later, FailedDictation.Retention));
        Assert.Equal(later, RetryRetentionPolicy.FailedAtFor(false, stale, later));
    }

    [Fact]
    public void ADiscardOutranksAStillValidRecording()
    {
        var held = Failed(at: Now);
        Assert.Equal(RetryRetention.Discarded, RetryRetentionPolicy.Decide(true, true, held, Now.AddSeconds(1), FailedDictation.Retention));
        Assert.Equal(RetryRetention.Discarded, RetryRetentionPolicy.Decide(true, false, null, Now, FailedDictation.Retention));
    }

    // --- RT-13: the 64 MiB cap ---------------------------------------------------------------

    [Fact]
    public void ARecordingOverTheCapIsRefusedRatherThanTrimmed()
    {
        Assert.Equal(64L * 1024 * 1024, FailedDictation.ByteCap);
        var store = new FailedAudioStore();
        store.Keep(Failed(Wav(1)));

        var tooLarge = new byte[FailedDictation.ByteCap + 1];
        Assert.Equal(FailedAudioKeep.TooLarge, store.Keep(Failed(tooLarge)));
        // Nothing oversized is held, and the previous recording is gone with the new attempt.
        Assert.False(store.HasAudio);
        Assert.Null(store.Live(Now));

        // Exactly at the cap is still worth re-sending.
        var atCap = new byte[FailedDictation.ByteCap];
        Assert.Equal(FailedAudioKeep.Kept, store.Keep(Failed(atCap)));
        Assert.Equal(FailedDictation.ByteCap, store.RetainedBytes);
        Assert.False(RetryPolicy.CanRetain(FailedDictation.ByteCap + 1));
        Assert.True(RetryPolicy.CanRetain(FailedDictation.ByteCap));
        Assert.False(RetryPolicy.CanRetain(0));
    }

    // --- RT-09, RT-10: the target has to be the one that failed ------------------------------

    [Fact]
    public void RetryTypesOnlyIntoTheFieldTheDictationStartedIn()
    {
        Assert.Equal(RetryTarget.SameField, RetryTargetPolicy.Decide(Window, Control, Window, Control));
        Assert.Equal(RetryTarget.Changed, RetryTargetPolicy.Decide(Window, Control, OtherWindow, Control));
        Assert.Equal(RetryTarget.Changed, RetryTargetPolicy.Decide(Window, Control, Window, OtherControl));
        // A session that never had a window (an open note, or the practice box) always reviews.
        Assert.Equal(RetryTarget.Changed, RetryTargetPolicy.Decide(IntPtr.Zero, IntPtr.Zero, Window, Control));
    }

    [Fact]
    public void UnknownControlRequiresRecovery()
    {
        Assert.Equal(RetryTarget.Changed, RetryTargetPolicy.Decide(Window, IntPtr.Zero, Window, OtherControl));
        Assert.Equal(RetryTarget.Changed, RetryTargetPolicy.Decide(Window, IntPtr.Zero, OtherWindow, Control));
    }

    // --- Copy: the product words, so a reword is a deliberate change ------------------------

    [Fact]
    public void RetryCopyMatchesTheAgreedWording()
    {
        Assert.Equal("Couldn't send that", RetryCopy.FailureTitle);
        Assert.Equal("Your recording is still safe here", RetryCopy.FailureDetail);
        Assert.Equal("Still not sent", RetryCopy.RetryFailedTitle);
        Assert.Equal("Retrying…", RetryCopy.RetryingTitle);
        Assert.Equal("Sending the same recording again", RetryCopy.RetryingDetail);
        Assert.Equal("Retry cancelled", RetryCopy.CancelledTitle);
        Assert.Equal("Your recording is still safe here", RetryCopy.CancelledDetail);
        Assert.Equal("Recording removed", RetryCopy.DiscardedTitle);
        Assert.Equal("Nothing was kept", RetryCopy.DiscardedDetail);
        Assert.Equal("Your words are ready", RetryCopy.TargetChangedTitle);
        Assert.Contains("no longer active", RetryCopy.TargetChangedDetail);
        Assert.Equal("Recording too large to retry", RetryCopy.TooLargeTitle);
        Assert.Equal("Recording released", RetryCopy.ExpiredTitle);
        Assert.Equal("Failed recordings are kept for 10 minutes", RetryCopy.ExpiredDetail);
    }
}
