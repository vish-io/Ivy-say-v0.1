namespace IvySay;

// What a quick undo may replace, and what it may not.
//
// Undo means "that came out wrong, put the raw words in instead". It can only be honest about that
// if it knows three things: which window and field the text went into, how long the dictation ran,
// and what was originally said. Everything it needs is held here, in memory, for the last
// dictation only -- there is no undo history, because a second undo would have to guess which
// earlier insertion in the same field to remove.
internal sealed class UndoBuffer
{
    // How long an undo stays available. Long enough that a user who re-reads a sentence can still
    // fix it; short enough that the cursor is unlikely to have moved far away.
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(60);

    public sealed record Entry(IntPtr Window, IntPtr Control, uint ProcessId, string Inserted, string Original, DateTimeOffset InsertedAt)
    {
        // How many backspaces take the insertion away again. Counted in text elements, not UTF-16
        // units: an emoji is two chars in memory but one press of the key, and counting it as two
        // would eat a character that was never ours.
        public int InsertedLength => new System.Globalization.StringInfo(Inserted).LengthInTextElements;
    }

    private Entry? entry;

    // Only ever called after a complete automatic insertion that we know landed.
    public void Remember(IntPtr window, IntPtr control, uint processId, string inserted, string original)
    {
        if (string.IsNullOrEmpty(inserted) || string.IsNullOrEmpty(original)) { entry = null; return; }
        // If tidy-up changed nothing, the inserted text already *is* the raw words; undoing it would
        // delete the sentence and type the same sentence back. Nothing to offer, so offer nothing.
        entry = string.Equals(inserted, original, StringComparison.Ordinal)
            ? null
            : new Entry(window, control, processId, inserted, original, DateTimeOffset.UtcNow);
    }

    public void Clear() => entry = null;

    public Entry? Peek => entry;

    // Undo is offered only while it can still be done safely: same window, same field, still
    // focused, and not so long ago that the text is no longer where it was left.
    public static bool CanUndo(Entry? entry, bool busy, bool recording, IntPtr foreground, IntPtr focus, DateTimeOffset now) =>
        entry != null && !busy && !recording
        && now - entry.InsertedAt <= Window
        && foreground == entry.Window
        && (entry.Control == IntPtr.Zero || focus == entry.Control);
}
