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
        foreach (var code in new[] { 1, 2, 3, 4, 6, 7, 8, 32 })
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

    [Fact]
    public void ShortRecordingsAreExplainedByWhatTheUserDid()
    {
        var tap = ShortRecordingGuide.Explain(120, 64);
        Assert.Equal(ShortRecordingGuide.Cause.StartsAndStopsImmediately, tap.Cause);
        Assert.Contains("a tap", tap.Explanation);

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
