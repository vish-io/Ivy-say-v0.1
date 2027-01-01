using IvySay;
using Xunit;

public class UndoBufferTests
{
    private static readonly IntPtr Window = new(42), Control = new(7);
    private static readonly IntPtr OtherWindow = new(43), OtherControl = new(8);
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static UndoBuffer.Entry Entry(string inserted = "The tidy sentence.", string original = "the um tidy sentence", DateTimeOffset? at = null) =>
        new(Window, Control, 11, inserted, original, at ?? Now.AddSeconds(-1));
    private static UndoDecision Decide(UndoBuffer.Entry? entry, bool busy = false, bool recording = false,
        IntPtr? window = null, IntPtr? focus = null, DateTimeOffset? now = null) =>
        UndoPolicy.Evaluate(entry, busy, recording, window ?? Window, focus ?? Control, now ?? Now);

    [Fact] public void SavedPreferencesCanNeverEnableDirectStreaming() => Assert.False(AtomicCommitPolicy.StreamDirect);
    [Fact] public void ActionLabelsMatchTheAvailableAction()
    {
        Assert.Equal("Undo last dictation", UndoPolicy.ActionLabel(UndoAction.Undo));
        Assert.Equal("Copy original words", UndoPolicy.ActionLabel(UndoAction.Copy));
        Assert.Equal("Ctrl+Alt+Z", UndoPolicy.KeyboardShortcut);
    }
    [Fact] public void NoEntryReportsReason() { var d = Decide(null); Assert.Equal(UndoAction.None, d.Action); Assert.Equal("Nothing to undo yet", d.Reason); }
    [Fact] public void BusyAndRecordingRefuseUndo()
    {
        Assert.Equal(UndoAction.None, Decide(Entry(), busy: true).Action);
        Assert.Equal("Finish, then undo", Decide(Entry(), recording: true).Reason);
    }
    [Fact] public void ExpiryAtSixtySecondsIsAllowedButAfterIsNot()
    {
        Assert.Equal(UndoAction.Undo, Decide(Entry(at: Now.AddSeconds(-60))).Action);
        Assert.Equal("Too long ago to undo", Decide(Entry(at: Now.AddSeconds(-60).AddTicks(-1))).Reason);
    }
    [Fact] public void WrongWindowAndControlRefuseWithoutTouchingText()
    {
        Assert.Equal(UndoAction.None, Decide(Entry(), window: OtherWindow).Action);
        Assert.Equal("Click back where the text went, then undo.", Decide(Entry(), focus: OtherControl).Reason);
    }
    [Fact] public void UnknownControlUsesWindowAsTheOnlyAvailableFocusGuard()
    {
        var unknownControl = Entry() with { Control = IntPtr.Zero };
        Assert.Equal(UndoAction.Undo, Decide(unknownControl, focus: OtherControl).Action);
        Assert.Equal(UndoAction.None, Decide(unknownControl, window: OtherWindow).Action);
    }
    [Fact] public void UnchangedTidyTextCanStillBeRemoved()
    {
        var buffer = new UndoBuffer(); buffer.Remember(Window, Control, 11, "same words", "same words");
        Assert.NotNull(buffer.Peek); Assert.Equal(UndoAction.Undo, Decide(buffer.Peek).Action);
    }
    [Fact] public void ExactlyOneThousandElementsCanBeAutomaticallyUndone()
    {
        Assert.Equal(1000, UndoBuffer.AutomaticUndoLimit);
        Assert.Equal(UndoAction.Undo, Decide(Entry(new string('a', 1000))).Action);
    }
    [Fact] public void MoreThanOneThousandElementsOnlyAllowsCopy()
    {
        var d = Decide(Entry(new string('a', 1001)));
        Assert.Equal(UndoAction.Copy, d.Action); Assert.Equal("Copy original words", d.Reason);
    }
    [Fact] public void EmojiSurrogatePairCountsAsOneTextElement()
    {
        var entry = Entry("a🙂b");
        Assert.Equal(3, entry.InsertedLength); Assert.Equal(UndoAction.Undo, Decide(entry).Action);
    }
    [Fact] public void OneRecentEntryOnlyAndClear()
    {
        var buffer = new UndoBuffer(); buffer.Remember(Window, Control, 11, "first", "first raw");
        buffer.Remember(Window, Control, 11, "second", "second raw");
        Assert.Equal("second raw", buffer.Peek!.Original); buffer.Clear(); Assert.Null(buffer.Peek);
    }
    [Fact] public void ClickingUndoRestoresTheRecordedFieldUnlessItAlreadyHasExactFocus()
    {
        Assert.False(UndoPolicy.ShouldRestoreTarget(Window, Window, focusMatches: true));
        Assert.True(UndoPolicy.ShouldRestoreTarget(Window, Window, focusMatches: false));
        Assert.True(UndoPolicy.ShouldRestoreTarget(OtherWindow, Window, focusMatches: false));
        Assert.True(UndoPolicy.ShouldRestoreTarget(OtherWindow, Window, focusMatches: true));
        Assert.False(UndoPolicy.ShouldRestoreTarget(OtherWindow, IntPtr.Zero, focusMatches: false));
    }
    [Fact] public void UndoGivesTheTargetTimeToApplyDeletionsBeforeReportingSuccess()
    {
        Assert.InRange(UndoBuffer.SettleMilliseconds, 50, 1000);
    }
    [Fact] public void ClearingAtNewRecordingStartCannotRestoreThePreviousOffer()
    {
        var buffer = new UndoBuffer(); buffer.Remember(Window, Control, 11, "polished", "raw words");
        buffer.Clear();
        Assert.Equal(UndoAction.None, Decide(buffer.Peek).Action);
    }

    [Fact] public void UndoOnlyAcceptsTheDeletionItCanProve()
    {
        Assert.True(UndoTextEdit.TryExpected("we Hello world ", "Hello world ", out string expected));
        Assert.Equal("we ", expected);
        Assert.True(UndoTextEdit.RemovedExactly(expected, "we "));
        Assert.False(UndoTextEdit.RemovedExactly(expected, "we Hello world "));
        Assert.False(UndoTextEdit.RemovedExactly(expected, "we Hello"));
    }

    [Fact] public void UndoToleratesAFieldThatDroppedTheTrailingSeparator()
    {
        Assert.True(UndoTextEdit.TryExpected("we Hello world", "Hello world ", out string expected));
        Assert.Equal("we ", expected);
        Assert.True(UndoTextEdit.RemovedExactly(expected, "we "));
        Assert.True(UndoTextEdit.RemovedExactly(expected, "we"));
    }

    [Fact] public void PartialDeletionCanBeRepairedBeforeAnotherRemovalRoute()
    {
        Assert.Equal("Hello world ", UndoTextEdit.MissingSuffix("we Hello world ", "we "));
        Assert.Equal("world ", UndoTextEdit.MissingSuffix("we Hello world ", "we Hello "));
        Assert.Null(UndoTextEdit.MissingSuffix("we Hello world ", "we other "));
        Assert.Null(UndoTextEdit.MissingSuffix("we Hello world ", "we Hello world "));
    }

    [Fact] public void ACaseChangeInWhatTheFieldAcceptedDoesNotBlockUndo()
    {
        Assert.True(UndoTextEdit.TryExpected("print Hello world ", "hello world ", out string expected));
        Assert.Equal("print ", expected);
        Assert.True(UndoTextEdit.RemovedExactly(expected, "print "));
        Assert.True(UndoTextEdit.TryExpected("print Hello world", "hello world ", out expected));
        Assert.Equal("print ", expected);
        Assert.False(UndoTextEdit.TryExpected("print HELLO world ", "hello world ", out _));
    }

    [Fact] public void TheWholeDocumentGivesAnExactRemovalTarget()
    {
        Assert.Equal("print ", UndoTextEdit.TargetDocument("print hello world ", "print hello world ", "print "));
        Assert.Equal("", UndoTextEdit.TargetDocument("hello world ", "hello world ", ""));
        Assert.Null(UndoTextEdit.TargetDocument("print hello world after", "print hello world ", "print "));
        Assert.Null(UndoTextEdit.TargetDocument("unrelated", "print hello world ", "print "));
    }
}
