using IvySay;
using Xunit;

/// <summary>
/// Quick undo replaces the last insertion with what was actually said. Every test here is about
/// refusing: an undo that removes the wrong text is worse than no undo at all.
/// </summary>
public class UndoBufferTests
{
    private static readonly IntPtr Window = new(42), Control = new(7);
    private static readonly IntPtr OtherWindow = new(43), OtherControl = new(8);
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static UndoBuffer.Entry Entry(DateTimeOffset at, string inserted = "The tidy sentence.") =>
        new(Window, Control, 11, inserted, "the um tidy sentence", at);

    [Fact] public void UndoIsOfferedInTheSameFieldSoonAfter()
    {
        Assert.True(UndoBuffer.CanUndo(Entry(Now.AddSeconds(-5)), false, false, Window, Control, Now));
    }

    [Fact] public void NothingToUndoIsSilentlyUnavailable()
    {
        Assert.False(UndoBuffer.CanUndo(null, false, false, Window, Control, Now));
    }

    [Fact] public void AnotherWindowOrFieldIsNeverTouched()
    {
        var entry = Entry(Now.AddSeconds(-1));
        Assert.False(UndoBuffer.CanUndo(entry, false, false, OtherWindow, Control, Now));
        // A different field in the same window is a different place to have typed.
        Assert.False(UndoBuffer.CanUndo(entry, false, false, Window, OtherControl, Now));
    }

    [Fact] public void AnUnknownControlFallsBackToTheWindow()
    {
        // Quick Notes and some apps expose no focused control; the window check is all there is.
        var entry = Entry(Now.AddSeconds(-1)) with { Control = IntPtr.Zero };
        Assert.True(UndoBuffer.CanUndo(entry, false, false, Window, OtherControl, Now));
    }

    [Fact] public void UndoExpiresAndWaitsWhileBusy()
    {
        Assert.False(UndoBuffer.CanUndo(Entry(Now.AddSeconds(-61)), false, false, Window, Control, Now));
        Assert.True(UndoBuffer.CanUndo(Entry(Now.AddSeconds(-59)), false, false, Window, Control, Now));
        Assert.False(UndoBuffer.CanUndo(Entry(Now.AddSeconds(-1)), true, false, Window, Control, Now));
        Assert.False(UndoBuffer.CanUndo(Entry(Now.AddSeconds(-1)), false, true, Window, Control, Now));
    }

    [Fact] public void OnlyTheLastDictationIsRemembered()
    {
        var buffer = new UndoBuffer();
        buffer.Remember(Window, Control, 11, "first", "first raw");
        buffer.Remember(Window, Control, 11, "second", "second raw");
        Assert.Equal("second raw", buffer.Peek!.Original);
        buffer.Clear();
        Assert.Null(buffer.Peek);
    }

    [Fact] public void AnInsertionThatMatchedTheRawTextIsNotWorthUndoing()
    {
        // Tidy-up changed nothing, so undo would delete the text and type it back unchanged.
        var buffer = new UndoBuffer();
        buffer.Remember(Window, Control, 11, "same words", "same words");
        Assert.Null(buffer.Peek);
    }

    [Fact] public void AnEmojiCountsAsOneBackspace()
    {
        // "🙂" is a surrogate pair: two chars in memory, one character on screen. Counting it as
        // two backspaces would delete a character that Ivy Say never typed.
        var buffer = new UndoBuffer();
        buffer.Remember(Window, Control, 11, "hi 🙂 ok", "hi smiley ok");
        Assert.Equal(7, buffer.Peek!.InsertedLength);
    }
}
