namespace IvySay;

// UI-thread-owned lifecycle. No session data or platform calls are retained here.
internal sealed class SessionCoordinator
{
    private readonly ITranscriber transcriber;
    private readonly IFormatter formatter;
    private readonly ITextInserter inserter;
    public SessionCoordinator(ITranscriber transcriber, IFormatter formatter, ITextInserter inserter)
    { this.transcriber = transcriber; this.formatter = formatter; this.inserter = inserter; }
    public Task<string> TranscribeAsync(byte[] audio, bool opus, string key, string language, string hints, CancellationToken token) => transcriber.TranscribeAsync(audio, opus, key, language, hints, token);
    public Task WarmAsync(string key, CancellationToken token) => transcriber.WarmAsync(key, token);
    public TranscriptionEngine LastEngine => (transcriber as ITranscriptionEngineInfo)?.LastEngine ?? TranscriptionEngine.None;
    public Task<string> FormatAsync(string text, string key, string model, Func<string, Task> onDelta, CancellationToken token, string? app, string? vocabulary, string? mode, string? style, string? nearby, string? snippetData = null, string? revoked = null) => formatter.FormatAsync(text, key, model, onDelta, token, app, vocabulary, mode, style, nearby, snippetData, revoked);
    public Task<string> FormatEditsAsync(string text, string key, string model, Func<string, Task> onDelta, CancellationToken token, string? app, string? vocabulary, string? mode, string? style, string? nearby, string? revoked = null) => formatter.FormatEditsAsync(text, key, model, onDelta, token, app, vocabulary, mode, style, nearby, revoked);
    public void Insert(string text, IntPtr window, IntPtr control, Action<char>? accepted = null, Action? validate = null) => inserter.Insert(text, window, control, accepted, validate);
    internal enum Phase { Idle, Preparing, Recording, Processing }
    public Phase State { get; private set; } = Phase.Idle;
    public bool Busy => State is Phase.Preparing or Phase.Processing;
    public bool TryBegin() { if (State != Phase.Idle) return false; State = Phase.Preparing; return true; }
    public void Prepared(bool recording) { if (State != Phase.Preparing) throw new InvalidOperationException("Invalid session transition."); State = recording ? Phase.Recording : Phase.Idle; }
    public void BeginProcessing() { if (State != Phase.Recording) throw new InvalidOperationException("Invalid session transition."); State = Phase.Processing; }
    public void Complete() { State = Phase.Idle; }
}
