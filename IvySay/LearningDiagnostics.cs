namespace IvySay;

// Codes only: never include observed text, application names or exception details in feedback.
internal enum LearningIssue { None, FocusChanged, UnsupportedField, Busy, Timeout, Ambiguous, TooLong, UnsupportedEdit, VerificationFailed }
internal static class LearningDiagnostics
{
    internal static string Message(LearningIssue issue) => issue switch
    {
        LearningIssue.FocusChanged => "Learning skipped: focus changed or the original field is no longer available.",
        LearningIssue.UnsupportedField => "Learning skipped: this field is private, unsupported, or has a selection.",
        LearningIssue.Busy => "Learning skipped: the accessibility reader was busy.",
        LearningIssue.Timeout => "Learning skipped: the accessibility check timed out.",
        LearningIssue.Ambiguous => "Learning skipped: the edited text could not be safely identified.",
        LearningIssue.TooLong => "Learning skipped: the text is too long for this check.",
        LearningIssue.UnsupportedEdit => "Learning skipped: this edit is not a supported single-word spelling change.",
        LearningIssue.VerificationFailed => "Learning skipped: the original insertion could not be verified.",
        _ => "Learning skipped: the accessibility check was unavailable."
    };
}
