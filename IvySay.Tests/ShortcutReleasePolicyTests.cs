using IvySay;
using Xunit;

public class ShortcutReleasePolicyTests
{
    [Fact] public void ConsumedHoldTriggerUsesHookStateNotStaleOsState()
    {
        Assert.True(ShortcutReleasePolicy.IsHeld(true, true, false, false));
        Assert.False(ShortcutReleasePolicy.IsHeld(true, false, true, false));
        Assert.True(ShortcutReleasePolicy.IsHeld(true, false, true, true));
        Assert.True(ShortcutReleasePolicy.IsHeld(true, null, true, false));
    }
    [Fact] public void ToggleStillChecksOsAndModifiers()
    {
        Assert.True(ShortcutReleasePolicy.IsHeld(false, false, true, false));
        Assert.True(ShortcutReleasePolicy.IsHeld(false, false, false, true));
        Assert.False(ShortcutReleasePolicy.IsHeld(false, true, false, false));
    }
    [Fact] public void LearningFeedbackReportsProgressWithoutText()
    {
        LearningFeedback.Start(); Assert.Contains("25 seconds", LearningFeedback.Message);
        LearningFeedback.Cancel("Stopped before check"); Assert.Equal("Stopped before check", LearningFeedback.Message);
        LearningFeedback.Finish("A word was saved."); LearningFeedback.Cancel("Should not replace completion");
        Assert.Equal("A word was saved.", LearningFeedback.Message);
    }
    [Fact] public void LearningSkipReasonsAreDistinctAndContainNoObservedText()
    {
        Assert.Contains("focus", LearningDiagnostics.Message(LearningIssue.FocusChanged), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("unsupported", LearningDiagnostics.Message(LearningIssue.UnsupportedField), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("timed out", LearningDiagnostics.Message(LearningIssue.Timeout), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("too long", LearningDiagnostics.Message(LearningIssue.TooLong), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("spelling", LearningDiagnostics.Message(LearningIssue.UnsupportedEdit), StringComparison.OrdinalIgnoreCase);
        Assert.NotEqual(LearningDiagnostics.Message(LearningIssue.Busy), LearningDiagnostics.Message(LearningIssue.Ambiguous));
    }
    [Fact] public void LearningFeedbackNotifiesSubscribers()
    {
        int changes = 0;
        void Changed() => changes++;
        LearningFeedback.Changed += Changed;
        try { LearningFeedback.Start(); LearningFeedback.Finish("Finished."); Assert.Equal(2, changes); }
        finally { LearningFeedback.Changed -= Changed; }
    }
}
