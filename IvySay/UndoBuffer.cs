namespace IvySay;

// The field UI Automation saw when the text was inserted. Runtime id is stable while the page
// is open, and the bounds are a last-resort way back if the accessibility tree is rebuilt.
internal sealed record UndoFocusSnapshot(int[] RuntimeId, int ControlType, string Name, int Left, int Top, int Width, int Height);

// What a quick undo may take back, and what it may not. The one recent dictation stays in memory.
internal sealed class UndoBuffer
{
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(60);
    public const int AutomaticUndoLimit = 1000;
    // Renderers can acknowledge an injected Backspace before the caret has actually moved.
    // Undo waits this long before deciding that a deletion landed.
    public const int SettleMilliseconds = 350;

    public sealed record Entry(IntPtr Window, IntPtr Control, uint ProcessId, string Inserted, string Original, DateTimeOffset InsertedAt, UndoFocusSnapshot? Focus = null)
    {
        public int InsertedLength => new System.Globalization.StringInfo(Inserted).LengthInTextElements;
    }

    private Entry? entry;
    public void Remember(IntPtr window, IntPtr control, uint processId, string inserted, string original, UndoFocusSnapshot? focus = null)
    {
        if (string.IsNullOrEmpty(inserted) || string.IsNullOrEmpty(original))
        { entry = null; return; }
        entry = new Entry(window, control, processId, inserted, original, DateTimeOffset.UtcNow, focus);
    }
    public void Clear() => entry = null;
    public Entry? Peek => entry;
}

// Small, testable rules for proving that a deletion removed exactly the remembered insertion.
// Undo must not report success on a hopeful guess: a field that ignored the deletion would keep
// the tidy sentence in place and the button would look broken.
internal static class UndoTextEdit
{
    // Read a suffix of the field that is long enough to include a paragraph of context on both
    // sides of the insertion. Reading only a few characters around the insert made the remembered
    // prefix shorter than the text left after a correct removal, so verification failed and the
    // pill reported a problem for an undo that had actually worked.
    public const int ReadWindow = 4096;
    public static bool TryExpected(string before, string inserted, out string expected)
    {
        expected = "";
        if (inserted.Length == 0) return false;
        if (before.EndsWith(inserted, StringComparison.Ordinal))
        {
            expected = before[..^inserted.Length];
            return true;
        }
        string trimmed = inserted.TrimEnd();
        if (trimmed.Length != inserted.Length && before.EndsWith(trimmed, StringComparison.Ordinal))
        {
            expected = before[..^trimmed.Length];
            return true;
        }
        return false;
    }

    public static bool RemovedExactly(string expected, string? after) =>
        after != null && (after == expected || (expected.EndsWith(' ') && after == expected.TrimEnd()));

    // A partial deletion or a browser undo that went one character too far leaves the field as a
    // prefix of what it held before. The caller can type that missing suffix back to restore the
    // original insertion before trying another removal route.
    public static string? MissingSuffix(string before, string? after) =>
        after != null && after.Length < before.Length && before.StartsWith(after, StringComparison.Ordinal)
            ? before[after.Length..]
            : null;

    // A target can process only part of a Backspace batch. What is left is the remembered prefix
    // followed by the opening characters of the insertion. When the caret reader keeps only its
    // fixed window, a long prefix makes that window slide as text is removed, so the remainder is
    // matched against the end of the prefix as well as the simple short-field shape. Null means
    // the field is not in a recognizable state and must be repaired before another route is tried.
    public static int? RemainingInsertionElements(string expected, string inserted, string? after)
    {
        if (string.IsNullOrEmpty(inserted) || after == null) return null;
        if (after == expected || after == expected.TrimEnd() ||
            after.Length > expected.Length + inserted.Length) return null;
        for (int length = inserted.Length; length >= 1; length--)
        {
            if (after.Length < length ||
                !after.EndsWith(inserted[..length], StringComparison.Ordinal)) continue;
            string head = after[..^length];
            if (head == expected ||
                (length <= expected.Length && head == expected[length..]))
                return new System.Globalization.StringInfo(inserted[..length]).LengthInTextElements;
        }
        return null;
    }
}

internal static class AtomicCommitPolicy
{
    // Saved preferences cannot enable this compile-time-disabled streaming path.
    public const bool StreamDirect = false;
}

internal enum UndoAction { None, Undo, Copy }
internal sealed record UndoDecision(UndoAction Action, string Reason);

// What the undo shortcut does after proving that it can remove the remembered insertion.
// Remove is the original behaviour; RestoreOriginal replaces the tidy text with the words the
// transcriber heard before the formatter saw them.
internal static class UndoBehaviors
{
    public const string Remove = "Remove";
    public const string RestoreOriginal = "RestoreOriginal";

    public static string Normalize(string? value) =>
        value == RestoreOriginal ? RestoreOriginal : Remove;

    public static bool RestoresOriginal(string? value) => Normalize(value) == RestoreOriginal;
}

// Central policy for both the pill and tray, so they never advertise an action the global path
// would refuse. Reasons are intentionally one sentence and user-facing.
internal static class UndoPolicy
{
    public const string KeyboardShortcut = "Ctrl+Alt+Z";
    public static string ActionLabel(UndoAction action) => action == UndoAction.Copy ? "Copy original words" : "Undo last dictation";

    // A click on the pill can move focus just enough to fail the same-window/same-field guard.
    // An explicit Undo click is a request to act on the recorded field, so put the recorded
    // window and field back in front whenever they are not already the exact foreground/focus.
    // The global shortcut never calls this: it still refuses rather than taking focus from another
    // application.
    public static bool ShouldRestoreTarget(IntPtr foreground, IntPtr target, bool focusMatches) =>
        target != IntPtr.Zero && !(foreground == target && focusMatches);

    public static UndoDecision Evaluate(UndoBuffer.Entry? entry, bool busy, bool recording,
        IntPtr foreground, IntPtr focus, DateTimeOffset now)
    {
        if (entry == null) return new(UndoAction.None, "Nothing to undo yet");
        if (busy || recording) return new(UndoAction.None, "Finish, then undo");
        if (now - entry.InsertedAt > UndoBuffer.Window) return new(UndoAction.None, "Too long ago to undo");
        if (foreground != entry.Window || (entry.Control != IntPtr.Zero && focus != entry.Control))
            return new(UndoAction.None, "Click back where the text went, then undo.");
        return entry.InsertedLength <= UndoBuffer.AutomaticUndoLimit
            ? new(UndoAction.Undo, "Undo last dictation")
            : new(UndoAction.Copy, "Copy original words");
    }
}
