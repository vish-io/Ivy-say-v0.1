namespace IvySay;

// Injected capabilities keep the coordinator independent of a particular provider or input API.
internal interface ITranscriber
{
    // No model argument: which Whisper model answers is the app's decision, including its own
    // fallback from turbo to large v3.
    Task<string> TranscribeAsync(byte[] audio, bool opus, string key, string language, string hints, CancellationToken token);
    Task WarmAsync(string key, CancellationToken token);
}
internal interface IFormatter
{
    Task<string> FormatAsync(string text, string key, string model, Func<string, Task> onDelta, CancellationToken token, string? app, string? vocabulary, string? mode, string? style, string? nearby, string? snippetData = null, string? revoked = null);
    Task<string> FormatEditsAsync(string text, string key, string model, Func<string, Task> onDelta, CancellationToken token, string? app, string? vocabulary, string? mode, string? style, string? nearby, string? revoked = null);
}
internal interface ITextInserter
{
    void Insert(string text, IntPtr window, IntPtr control, Action<char>? accepted = null, Action? validate = null);
}
