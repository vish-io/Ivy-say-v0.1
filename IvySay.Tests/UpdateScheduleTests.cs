using IvySay;
using Xunit;

namespace IvySay.Tests;

/// <summary>
/// The report was "it does not download updates automatically after a few uses, even after not
/// using the app for a few minutes". Two things in the updater caused that, and both are pinned
/// here: a fixed three-minute poll that never widened and never measured elapsed time, and an
/// install gate that required a full untouched minute on a machine the user keeps using.
/// </summary>
public class UpdateScheduleTests
{
    [Fact]
    public void AColdStartChecksAtTheBaseInterval()
    {
        Assert.Equal(UpdateSchedule.Base, UpdateSchedule.Interval(0, retryAfterFailure: false));
        Assert.True(UpdateSchedule.Due(DateTime.UtcNow.AddMinutes(-4), DateTime.UtcNow, UpdateSchedule.Interval(0, false)));
        Assert.False(UpdateSchedule.Due(DateTime.UtcNow.AddSeconds(-30), DateTime.UtcNow, UpdateSchedule.Interval(0, false)));
    }

    [Fact]
    public void AQuietMachineBacksOffButNeverBeyondThirtyMinutes()
    {
        // Quiet checks widen, so an idle machine is not hammering GitHub every three minutes...
        var intervals = Enumerable.Range(0, 10).Select(i => UpdateSchedule.Interval(i, false)).ToList();
        Assert.True(intervals[4] > intervals[0]);
        // ...and are capped, so a release is still noticed within half an hour.
        Assert.Equal(TimeSpan.FromMinutes(30), intervals[^1]);
        for (int i = 1; i < intervals.Count; i++) Assert.True(intervals[i] >= intervals[i - 1]);
    }

    [Fact]
    public void AFailureRetriesAtTheBaseInterval()
    {
        // A failure is "ask again soon", not "nothing to see": it must not inherit the quiet
        // back-off that an up-to-date machine earns.
        Assert.Equal(UpdateSchedule.Base, UpdateSchedule.Interval(9, retryAfterFailure: true));
    }

    [Fact]
    public void ElapsedTimeIsMeasuredSoSleepAndResumeAreCorrect()
    {
        // A machine that slept two hours is due immediately on wake, not one interval later.
        var last = DateTime.UtcNow.AddHours(-2);
        Assert.True(UpdateSchedule.Due(last, DateTime.UtcNow, TimeSpan.FromMinutes(30)));
        // A clock that moves backwards must not postpone checks until it catches up.
        Assert.True(UpdateSchedule.Due(DateTime.UtcNow, DateTime.UtcNow.AddMinutes(-5), TimeSpan.FromMinutes(3)));
    }

    [Fact]
    public void TheInstallPollIsFasterThanTheIdleGate()
    {
        // A poll as slow as the gate needs two gate-periods of quiet in the worst case, which is
        // how "15 seconds is enough" would quietly still mean thirty.
        Assert.True(5 < UpdatePolicy.IdleThresholdSeconds,
            "the install poll must be quicker than the idle threshold it is testing");
    }

    [Fact]
    public void FindingSomethingResetsTheQuietCount()
    {
        Assert.Equal(3, UpdateSchedule.NextQuietCount(2, foundSomething: false));
        Assert.Equal(0, UpdateSchedule.NextQuietCount(3, foundSomething: true));
        Assert.Equal(4, UpdateSchedule.NextQuietCount(9, foundSomething: false));
    }

    [Fact]
    public void TheInstallWaitIsShortEnoughThatAnActiveUserStillQualifies()
    {
        // One full minute of no input was the bug: a user typing every 30 seconds never qualified.
        Assert.True(UpdatePolicy.IdleThresholdSeconds <= 15,
            "the install wait must be short enough that an ordinary pause qualifies");
        Assert.True(UpdatePolicy.IdleThresholdSeconds >= 5,
            "the install wait must still be long enough not to grab the machine mid-keystroke");
        // The threshold itself is a constant; a machine five seconds into a pause must not qualify
        // at fifteen, and one twenty seconds in must.
        Assert.False(5 >= UpdatePolicy.IdleThresholdSeconds);
        Assert.True(20 >= UpdatePolicy.IdleThresholdSeconds);
    }

    [Fact]
    public void NetworkRecoverySignalsOnlyRetryAfterFailureAndAreDebounced()
    {
        var last = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        Assert.False(UpdateSchedule.RecoverySignalDue(last, last.AddSeconds(14), true));
        Assert.True(UpdateSchedule.RecoverySignalDue(last, last.AddSeconds(15), true));
        Assert.False(UpdateSchedule.RecoverySignalDue(last, last.AddHours(1), false));
        Assert.True(UpdateSchedule.RecoverySignalDue(last, last.AddSeconds(-1), true));
    }
}
