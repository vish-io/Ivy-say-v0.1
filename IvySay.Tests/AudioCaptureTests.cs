using IvySay;
using Xunit;

namespace IvySay.Tests;

/// <summary>
/// The microphone must never fail with a shrug. Every fault the audio stack can report has
/// to reach the user as an action they can take, and it must survive the failure-detail
/// whitelist — otherwise the dialog falls back to the generic "Check your microphone, key,
/// and network connection" line that was being shown on every attempt.
/// </summary>
public class AudioCaptureTests
{
    // Mirrors NAudio's MmException, which exposes the WinMM result as `Result`.
    private static Exception WithCode(int code) => new FakeAudioException(code);

    [Fact]
    public void UnpluggedDeviceIsNamedAsSuch()
    {
        var verdict = AudioCapture.Classify(WithCode(2), wasPinned: true); // MMSYSERR_BADDEVICEID
        Assert.Equal(AudioCapture.Fault.DeviceRemoved, verdict.Fault);
        Assert.Equal(2, verdict.Code);
        Assert.Contains("no longer connected", verdict.Explanation);
    }

    [Fact]
    public void BusyDeviceBlamesTheOtherApplication()
    {
        var verdict = AudioCapture.Classify(WithCode(4), wasPinned: true); // MMSYSERR_ALLOCATED
        Assert.Equal(AudioCapture.Fault.DeviceBusy, verdict.Fault);
        Assert.Contains("exclusive mode", verdict.Explanation);
    }

    [Fact]
    public void PrivacyBlockHasItsOwnAdvice()
    {
        var verdict = AudioCapture.Classify(new UnauthorizedAccessException("Access is denied."), wasPinned: false);
        Assert.Equal(AudioCapture.Fault.PermissionDenied, verdict.Fault);
        Assert.Contains("Privacy", verdict.Explanation);
        Assert.DoesNotContain("Access is denied", verdict.Explanation);
    }

    [Fact]
    public void UnsupportedFormatIsExplained()
    {
        var verdict = AudioCapture.Classify(WithCode(32), wasPinned: true); // WAVERR_BADFORMAT
        Assert.Equal(AudioCapture.Fault.UnsupportedFormat, verdict.Fault);
        Assert.Contains("16 kHz", verdict.Explanation);
    }

    [Fact]
    public void UnknownDriverTextNeverReachesTheUser()
    {
        var verdict = AudioCapture.Classify(WithCode(999), wasPinned: true);
        Assert.Equal(AudioCapture.Fault.Unknown, verdict.Fault);
        Assert.Contains("999", verdict.Explanation);
        // The driver's own Message ("Windows audio error 999" here) is never the source.
        Assert.DoesNotContain("Windows audio error 999", verdict.Explanation);
    }

    [Fact]
    public void TimeoutMentionsMuteAndPrivacy()
    {
        var verdict = AudioCapture.Classify(new TimeoutException(), wasPinned: false);
        Assert.Equal(AudioCapture.Fault.Timeout, verdict.Fault);
        Assert.Contains("muted", verdict.Explanation);
        Assert.Contains("microphone access", verdict.Explanation);
    }

    [Fact]
    public void OnlyAPinnedDeviceIsOfferedADefaultRetry()
    {
        Assert.True(AudioCapture.Classify(WithCode(4), wasPinned: true).CanRetryWithDefault);
        Assert.False(AudioCapture.Classify(WithCode(4), wasPinned: false).CanRetryWithDefault);
        // A privacy block would fail identically for any device, so no pointless retry.
        Assert.False(AudioCapture.Classify(new UnauthorizedAccessException(), wasPinned: true).CanRetryWithDefault);
    }

    [Fact]
    public void EveryAdviceSentenceIsForwardedByFailureDetails()
    {
        // The regression that caused the bug: an exception whose message is not whitelisted
        // is replaced by the generic catch-all, so all the specific advice was thrown away.
        foreach (var code in new[] { 1, 2, 3, 4, 5, 6, 7, 8, 32, 33, 34 })
        {
            var verdict = AudioCapture.Classify(WithCode(code), wasPinned: true);
            string shown = FailureDetails.Explain(new InvalidOperationException(verdict.Explanation), "Microphone");
            Assert.Contains(verdict.Explanation, shown);
            Assert.DoesNotContain("Could not complete", shown);
        }
        foreach (var error in new Exception[] { new UnauthorizedAccessException(), new TimeoutException(), WithCode(999) })
        {
            string shown = FailureDetails.Explain(new InvalidOperationException(AudioCapture.Classify(error, true).Explanation), "Microphone");
            Assert.DoesNotContain("Could not complete", shown);
        }
    }

    // The dialog in the bug report: "Microphone: Could not complete. Check your microphone,
    // key, and network connection, then try again." That sentence mentions the API key and
    // the network, so it can only come from the catch-all — which means an audio failure
    // escaped classification. These tests pin the guarantee that it cannot happen again.
    [Fact]
    public void AudioFaultsNeverReachTheGenericDialog()
    {
        var errors = new Exception[]
        {
            WithCode(1), WithCode(2), WithCode(3), WithCode(4), WithCode(5), WithCode(6),
            WithCode(7), WithCode(8), WithCode(32), WithCode(33), WithCode(34), WithCode(999),
            new UnauthorizedAccessException(), new TimeoutException(), new TimeoutException(),
            new ObjectDisposedException("waveIn"), new System.IO.IOException("device gone"),
            new System.Runtime.InteropServices.COMException("0x88890008"),
        };
        foreach (var error in errors)
        {
            var verdict = AudioCapture.Classify(error, wasPinned: true);
            string shown = FailureDetails.Explain(new AudioCapture.AudioCaptureException(verdict, error), "Microphone");
            Assert.DoesNotContain("Could not complete", shown);
            Assert.Contains("Microphone", shown);
            // Even unclassified, the microphone stage must never blame the key or the network.
            string bare = FailureDetails.Explain(error, "Microphone");
            Assert.DoesNotContain("Could not complete", bare);
        }
    }

    [Fact]
    public void SleepingEndpointIsRetriedOnceOnAFreshHandle()
    {
        // A device that went to sleep, or was replugged into another port, reports these and
        // recovers with a new handle. A privacy block or bad format does not, and must not be
        // retried, because the retry would fail identically and only delay the message.
        Assert.True(AudioCapture.Classify(new ObjectDisposedException("waveIn"), true) is { Fault: AudioCapture.Fault.DeviceRemoved });
        Assert.True(AudioCapture.Classify(new System.IO.IOException("gone"), true) is { Fault: AudioCapture.Fault.DeviceRemoved });
        Assert.True(AudioCapture.Classify(WithCode(999), true) is { Fault: AudioCapture.Fault.Unknown });
        Assert.True(AudioCapture.Classify(new UnauthorizedAccessException(), true) is { Fault: AudioCapture.Fault.PermissionDenied, CanRetryWithDefault: false });
        Assert.True(AudioCapture.Classify(WithCode(32), true) is { Fault: AudioCapture.Fault.UnsupportedFormat });
    }

    [Fact]
    public void NoDeviceAtAllIsNamedInPlainWords()
    {
        var verdict = AudioCapture.NoDevice();
        Assert.Equal(AudioCapture.Fault.NoDevice, verdict.Fault);
        Assert.False(verdict.CanRetryWithDefault);
        Assert.Contains("No recording device", verdict.Explanation);
        Assert.DoesNotContain("Could not complete", FailureDetails.Explain(new AudioCapture.AudioCaptureException(verdict), "Microphone"));
    }

    [Fact]
    public void ShortRecordingsAreExplainedByWhatTheUserDid()
    {
        var tap = ShortRecordingGuide.Explain(120, 64);
        Assert.Equal(ShortRecordingGuide.Cause.StartsAndStopsImmediately, tap.Cause);
        Assert.Contains("very short", tap.Explanation);
        Assert.DoesNotContain("not a dictation", tap.Explanation);

        var chimeOnly = ShortRecordingGuide.Explain(900, 500);
        Assert.Equal(ShortRecordingGuide.Cause.StopTooSoon, chimeOnly.Cause);

        var noAudio = ShortRecordingGuide.Explain(500, 0);
        Assert.Equal(ShortRecordingGuide.Cause.NothingRecorded, noAudio.Cause);
    }
}

/// <summary>
/// Minimal stand-in for NAudio's MmException: the classifier reads a public `Result`
/// property by reflection, so this proves the mapping without needing an audio device.
/// </summary>
file sealed class FakeAudioException : Exception
{
    public FakeAudioException(int result) : base("Windows audio error " + result) => Result = result;
    public int Result { get; }
}
