namespace IvySay;

internal sealed class GroqDictationProvider : ITranscriber, IFormatter, IDisposable
{
    private readonly GroqClient client = new();
    public Task<string> TranscribeAsync(byte[] audio, bool opus, string key, string language, string hints, CancellationToken token) => client.TranscribeAudioAsync(audio, opus, key, language, hints, token);
    public Task WarmAsync(string key, CancellationToken token) => client.WarmConnectionAsync(key, token);
    public Task<string> FormatAsync(string text, string key, string model, Func<string, Task> onDelta, CancellationToken token, string? app, string? vocabulary, string? mode, string? style, string? nearby, string? snippetData = null, string? revoked = null) => client.PolishStreamingAsync(text, key, model, onDelta, token, app, vocabulary, mode, style, nearby, snippetData, revoked);
    public Task<string> FormatEditsAsync(string text, string key, string model, Func<string, Task> onDelta, CancellationToken token, string? app, string? vocabulary, string? mode, string? style, string? nearby, string? revoked = null) => client.PolishEditsAsync(text, key, model, onDelta, token, app, vocabulary, mode, style, nearby, revoked);
    internal Task<string> RunCommandAsync(string instruction, string? selection, bool search, string key, CancellationToken token, string? appName = null, string? appStyle = null) => client.RunCommandAsync(instruction, selection, search, key, token, appName, appStyle);
    public void Dispose() => client.Dispose();
}
internal sealed class WindowsTextInserter : ITextInserter
{
    public void Insert(string text, IntPtr window, IntPtr control, Action<char>? accepted = null, Action? validate = null)
    {
        // A recognizer can return bidi override characters; those are never typed, even when a
        // target would render them invisibly. The Review and Recovery paths already say no.
        if (InsertionGuard.HasUnsafeCharacters(text))
            throw new InvalidOperationException("Text contained unsafe control characters, so it was not inserted.");
        Native.TypeTextBatch(text, window, control, accepted, validate);
    }
}
