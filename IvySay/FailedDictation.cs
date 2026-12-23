using System.IO;
using System.Net.Http;
using System.Text.Json;

namespace IvySay;

// One failed recording, held in memory and nowhere else.
//
// The audio never reaches a file, a history entry, a settings document or a crash report: it is the
// WAV byte array the recorder already produced, plus the settings that were in force while it was
// recorded, so a retry sends the same words the same way. Everything here is released by
// FailedAudioStore.Clear(), and only one recording is ever held.
internal sealed class FailedDictation
{
    // Ten minutes: long enough to reconnect a VPN or paste a key, short enough that a forgotten
    // recording is not kept for a whole session.
    public static readonly TimeSpan Retention = TimeSpan.FromMinutes(10);
    // A retry re-sends the whole recording, so retention is bounded. The capture ceiling is 32
    // minutes, about 59 MiB at 16 kHz mono, so this cap refuses only an unexpectedly large buffer.
    public const long ByteCap = 64L * 1024 * 1024;
    public const int WavHeaderBytes = 44;
    private const int BytesPerSecond = 32000;

    public FailedDictation(byte[] audio, Preferences settings, string hints, IntPtr window, IntPtr control,
        uint processId, string? appName, string model, RetryFailureCategory category, DateTimeOffset failedAt,
        object? personal = null, bool preRollUsed = false, bool captureLimited = false, bool captureInterrupted = false, int[]? targetRuntimeId = null, bool wasCommand = false)
    {
        Audio = audio;
        PreRollUsed = preRollUsed;
        CaptureLimited = captureLimited;
        CaptureInterrupted = captureInterrupted;
        TargetRuntimeId = targetRuntimeId?.ToArray();
        WasCommand = wasCommand;
        Settings = settings;
        Personal = personal;
        Window = window;
        Control = control;
        ProcessId = processId;
        Category = category;
        FailedAt = failedAt;
        Snapshot = new DictationSnapshot(settings.Language, hints, settings.Microphone, model,
            settings.CompressionKbps, settings.FormattingMode, appName);
    }

    // The WAV bytes exactly as the recorder produced them. Never serialized, never copied to disk.
    public byte[] Audio { get; }
    public bool PreRollUsed { get; }
    public bool CaptureLimited { get; }
    public bool CaptureInterrupted { get; }
    public int[]? TargetRuntimeId { get; }
    public bool WasCommand { get; }
    // The settings the failed session used. Held by reference on purpose: Preferences.Load()
    // returns a fresh object every time, so this snapshot cannot change under a retry.
    public Preferences Settings { get; }
    // The app's personalization snapshot (vocabulary, corrections, snippets, app styles), kept so
    // a retry uses the words that were learned when the user spoke. Opaque here: this file must not
    // depend on the encrypted store, and tests pass null.
    public object? Personal { get; }
    // Everything a retry must reuse, in one place, so a settings change cannot alter it (RT-08).
    public DictationSnapshot Snapshot { get; }
    // Where the words were going. A retry re-checks this before typing anything (RT-09).
    public IntPtr Window { get; }
    public IntPtr Control { get; }
    public uint ProcessId { get; }
    public RetryFailureCategory Category { get; }
    public DateTimeOffset FailedAt { get; }
    public DateTimeOffset ExpiresAt => FailedAt + Retention;
    public long Bytes => Audio.LongLength;
    // How much speech this buffer holds, from the WAV header and the 16 kHz mono 16-bit format.
    public TimeSpan CapturedDuration => TimeSpan.FromSeconds(Math.Max(0, Audio.Length - WavHeaderBytes) / (double)BytesPerSecond);
    public bool IsExpired(DateTimeOffset now) => IsExpiredAt(now, Retention);
    // The same question against a stated window, so the retention rule can be exercised at a
    // boundary without waiting ten minutes.
    public bool IsExpiredAt(DateTimeOffset now, TimeSpan retention) => now >= FailedAt + retention;
}

// The values a retry reuses instead of re-reading preferences: language, hints, microphone, model,
// compression, formatting style, and the app the text was going to.
internal sealed record DictationSnapshot(
    string Language,
    string Hints,
    string? Microphone,
    string Model,
    int CompressionKbps,
    string FormattingMode,
    string? AppName);

internal enum FailedAudioKeep { Kept, TooLarge }

// Exactly one failed recording, with its own expiry. Nothing is written and nothing is serialized,
// which is why there is no file path, no JSON and no cleanup timer in this class: the caller owns
// the clock, and Clear() drops the byte array.
internal sealed class FailedAudioStore
{
    private FailedDictation? held;
    public bool HasAudio => held != null;
    public int RetainedBytes => held?.Audio.Length ?? 0;
    // The recording a retry may still use, or null. An expired recording is released here, so no
    // other part of the app has to remember that ten minutes passed.
    public FailedDictation? Live(DateTimeOffset now)
    {
        if (held != null && held.IsExpired(now)) held = null;
        return held;
    }
    // RT-05 and RT-13: one recording only, and a recording over the cap is refused rather than
    // held. A refusal also drops the previous one: a new recording is a new session either way.
    public FailedAudioKeep Keep(FailedDictation failed)
    {
        if (failed.Bytes > FailedDictation.ByteCap) { held = null; return FailedAudioKeep.TooLarge; }
        held = failed;
        return FailedAudioKeep.Kept;
    }
    // Releases the audio. Called on success, discard, a new recording, expiry and app exit.
    public void Clear() => held = null;
}

internal enum RetryFailureCategory { None, Network, Timeout, Http408, Http429, Http5xx, UnreadableResponse }

internal sealed record RetryVerdict(bool Retryable, RetryFailureCategory Category)
{
    public static readonly RetryVerdict Permanent = new(false, RetryFailureCategory.None);
    public static RetryVerdict Transient(RetryFailureCategory category) => new(true, category);
}

// Which failures are worth another attempt with the same audio, and which are not (RT-02 to RT-04).
// The rule is deliberately narrow: a rejected key or a malformed request will be rejected again,
// and a retry that cannot succeed only wastes the user's ten minutes.
internal static class RetryPolicy
{
    public static RetryVerdict Classify(Exception? error, string stage, bool userCancelled = false)
    {
        if (error == null) return RetryVerdict.Permanent;
        // Capture never finished, or text may already be in the target: there is nothing safe to
        // re-send. A microphone fault and a partial insertion both belong here.
        if (stage is "Microphone" or "Insertion") return RetryVerdict.Permanent;
        if (userCancelled) return RetryVerdict.Permanent;
        if (error is HttpRequestException http)
        {
            // No status means the request never reached an answer: DNS, TLS, proxy, or a dropped
            // connection. That is the case this feature exists for.
            if (http.StatusCode is not { } status) return RetryVerdict.Transient(RetryFailureCategory.Network);
            int code = (int)status;
            if (code == 408) return RetryVerdict.Transient(RetryFailureCategory.Http408);
            if (code == 429) return RetryVerdict.Transient(RetryFailureCategory.Http429);
            if (code >= 500) return RetryVerdict.Transient(RetryFailureCategory.Http5xx);
            // 400, 401, 403, 404, 413 and the rest: the request or the key was refused.
            return RetryVerdict.Permanent;
        }
        if (error is TimeoutException) return RetryVerdict.Transient(RetryFailureCategory.Timeout);
        // A cancellation of the request itself (the provider budget running out, a dropped
        // socket) rather than of the dictation; the caller reports a user cancellation separately.
        if (error is OperationCanceledException) return RetryVerdict.Transient(RetryFailureCategory.Timeout);
        if (error is JsonException or KeyNotFoundException or InvalidDataException) return RetryVerdict.Transient(RetryFailureCategory.UnreadableResponse);
        if (error is IOException) return RetryVerdict.Transient(RetryFailureCategory.Network);
        if (error is InvalidOperationException && IsUnreadableResponse(error.Message)) return RetryVerdict.Transient(RetryFailureCategory.UnreadableResponse);
        return RetryVerdict.Permanent;
    }

    // The provider answered with something that could not be read: an empty chunk, an oversized
    // body, an empty formatting result, an edit list that did not parse. A second attempt can
    // plausibly answer properly, so these are transient; every other InvalidOperationException in
    // the pipeline is a target or settings problem that a retry cannot fix.
    private static bool IsUnreadableResponse(string message) => message is
        "A transcription chunk was empty." or
        "Groq response was too large." or
        "Formatting returned an empty result." or
        "The formatter returned an invalid edit list.";

    // RT-13: retention is refused rather than truncated. A trimmed recording would transcribe as
    // a different dictation, which is worse than saying it is too large.
    public static bool CanRetain(long bytes) => bytes > 0 && bytes <= FailedDictation.ByteCap;
}

internal enum RetryRetention { Offer, Expired, Discarded }

// Whether a recording may still be held after a failure, and with which failure time (RT-06).
// The ten minutes belong to the failure that produced the recording, not to the attempt: a retry
// carries the original failure time forward, so repeated attempts cannot extend the window, and an
// attempt that ends after the window closed cannot bring back audio the app already released.
internal static class RetryRetentionPolicy
{
    public static RetryRetention Decide(bool discarded, bool retrying, FailedDictation? previous,
        DateTimeOffset now, TimeSpan retention)
    {
        if (discarded) return RetryRetention.Discarded;
        if (!retrying) return RetryRetention.Offer;
        if (previous == null) return RetryRetention.Expired;
        return previous.IsExpiredAt(now, retention) ? RetryRetention.Expired : RetryRetention.Offer;
    }

    public static DateTimeOffset FailedAtFor(bool retrying, FailedDictation? previous, DateTimeOffset now) =>
        retrying && previous != null ? previous.FailedAt : now;
}

internal enum RetryTarget { SameField, Changed }

internal static class RetryTargetPolicy
{
    // RT-09 and RT-10. A retry types only into the field the failed dictation started in. Anything
    // else - a different window, a different control, or a session that never had a target such as
    // a note - hands the words to recovery instead of choosing a new home for them.
    public static RetryTarget Decide(IntPtr window, IntPtr control, IntPtr foreground, IntPtr focus)
    {
        if (window == IntPtr.Zero || control == IntPtr.Zero) return RetryTarget.Changed;
        if (foreground != window) return RetryTarget.Changed;
        if (control != IntPtr.Zero && focus != control) return RetryTarget.Changed;
        return RetryTarget.SameField;
    }
}

// The words for every state in the retry flow, in one place so the pill and the tray cannot
// disagree. English literals, because the localization layer lands later (Group B).
internal static class RetryCopy
{
    public static string Reason(RetryFailureCategory category) => category switch
    {
        RetryFailureCategory.Network => "Connection failed",
        RetryFailureCategory.Timeout or RetryFailureCategory.Http408 => "Request timed out",
        RetryFailureCategory.Http429 => "Groq limit reached",
        RetryFailureCategory.Http5xx => "Groq is unavailable",
        RetryFailureCategory.UnreadableResponse => "Groq returned an unreadable response",
        _ => "Could not transcribe"
    };
    public static string Detail(RetryFailureCategory category, DateTimeOffset expiresAt) =>
        $"{Reason(category)}. Audio stays in memory until {expiresAt.ToLocalTime():t}. Retry sends it again.";
    public const string FailureTitle = "Couldn't send that";
    public const string FailureDetail = "Your recording is still safe here";
    public const string RetryFailedTitle = "Still not sent";
    public const string RetryingTitle = "Retrying…";
    public const string RetryingDetail = "Sending the same recording again";
    public const string CancelledTitle = "Retry cancelled";
    public const string CancelledDetail = "Your recording is still safe here";
    public const string TargetChangedTitle = "Your words are ready";
    public const string TargetChangedDetail = "The app you started in is no longer active. Review before pasting.";
    public const string TooLargeTitle = "Recording too large to retry";
    public const string TooLargeDetail = "This recording is over the retry limit. Nothing was saved.";
    public const string ExpiredTitle = "Recording released";
    public const string ExpiredDetail = "Failed recordings are kept for 10 minutes";
    public const string RetryAction = "Retry failed dictation";
    public const string DiscardAction = "Discard failed recording";
    public const string DiscardedTitle = "Recording removed";
    public const string DiscardedDetail = "Nothing was kept";
    public const string MissingKeyTitle = "Add your key first";
    public const string MissingKeyDetail = "A retry needs the key that was missing";
}
