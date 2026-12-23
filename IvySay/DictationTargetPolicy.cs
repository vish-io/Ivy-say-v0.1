namespace IvySay;

// Pure policy, so uncertainty about a provider never becomes permission to record.
internal static class DictationTargetPolicy
{
    internal enum Verdict { Editable, NotEditable, Protected, Unavailable, Changed }

    internal static Verdict Decide(bool stable, bool enabled, bool? password, bool? readOnly)
    {
        if (!stable) return Verdict.Changed;
        if (!enabled) return Verdict.NotEditable;
        if (password == true) return Verdict.Protected;
        if (password == null || readOnly == null) return Verdict.Unavailable;
        return readOnly.Value ? Verdict.NotEditable : Verdict.Editable;
    }

    internal static string? Problem(Verdict verdict) => verdict switch
    {
        Verdict.Editable => null,
        Verdict.NotEditable => "Click an editable text box before starting dictation.",
        Verdict.Protected => "This field is protected. Choose a non-password text box.",
        Verdict.Changed => "Focus changed before recording. Click the intended text box and try again.",
        _ => "Ivy Say could not verify this text box. Choose an editable text box and try again."
    };
}
