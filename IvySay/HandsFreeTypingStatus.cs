namespace IvySay;

// Error messages identify a stage, never include provider responses or recognized text.
internal static class HandsFreeTypingStatus
{
    internal enum Stage { Target, Fields, Screenshot, Google, Input }
    internal static (string Title, string Detail) Failure(Stage stage) => stage switch {
        Stage.Target => ("App changed", "Ivy could not focus the original app. No text was sent."),
        Stage.Fields => ("Box unavailable", "Ivy could not inspect text boxes in the original app. Windows taskbar search is not supported."),
        Stage.Screenshot => ("Capture failed", "Ivy could not capture the screen or the original app changed. No text was sent."),
        Stage.Google => ("Google unavailable", "Google could not select a text box. Check the Google key, connection, model access and quota. No text was sent."),
        _ => ("Check the field", "Typing stopped while focusing or sending text. Some text may have been inserted; check the app before retrying.")
    };
}
