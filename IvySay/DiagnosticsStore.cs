using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace IvySay;

// This schema deliberately has no free-text field for user content, paths, or exception messages.
internal enum DiagnosticKind { WelcomeShown, KeySaved, EngineChanged, ShortcutSet, DictationSucceeded, DictationFailed, MicrophoneOpened, MicrophoneFallback, MicrophoneFailed, TranscriptionComplete, TranscriptionFallback, FormattingComplete, FormattingFailed, FormattingFallback, Crash, StateIdle, StateListening, StateWorking, StateDone, StateProblem, OutputLatency, UpdateSucceeded, UpdateFailed }
internal enum DiagnosticStage { None, Setup, Microphone, Transcription, Formatting, Insertion, Update, Application }
internal enum DiagnosticError { None, Network, Http, Timeout, Cancelled, Microphone, InvalidData, NoSpeech, MissingKey, ReviewRequired, Other }
internal enum DiagnosticModel { Unknown, WhisperTurbo, WhisperLarge, WindowsSpeech, FormattingFast, FormattingQuality, FormattingLastResort }
internal enum DiagnosticMicrophoneFault { None, DeviceRemoved, DeviceBusy, PermissionDenied, UnsupportedFormat, NoDevice, Timeout, Interrupted, Unknown }
internal sealed record DiagnosticEvent(DateTime TimestampUtc, DiagnosticKind Kind, DiagnosticStage Stage = DiagnosticStage.None,
    DiagnosticError Error = DiagnosticError.None, int? HttpStatus = null, long? DurationMs = null,
    string? ExceptionTypes = null, string? StackHash = null, string? AppVersion = null,
    string? Build = null, string? Windows = null, string? Architecture = null,
    DiagnosticModel Model = DiagnosticModel.Unknown, DiagnosticMicrophoneFault MicrophoneFault = DiagnosticMicrophoneFault.None);
internal interface IDiagnosticsSink
{
    void Record(DiagnosticEvent item);
    IReadOnlyList<DiagnosticEvent> Read();
    void Clear();
}

// A bounded, allowlisted JSONL history. Never receives arbitrary provider or user strings.
internal sealed class DiagnosticsStore : IDiagnosticsSink
{
    internal const int MaxEvents = 200;
    internal const int MaxBytes = 1024 * 1024;
    private readonly string directory;
    private readonly object gate = new();
    internal DiagnosticsStore(string directory) => this.directory = directory;
    private string FilePath => Path.Combine(directory, "events.jsonl");
    private static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };
    private static bool SafeVersion(string? value) => value == null || (value.Length is > 0 and <= 32 && value.All(c => char.IsAsciiDigit(c) || c == '.'));
    private static bool SafeBuild(string? value) => value == null || (value.Length <= 8 && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F'));
    private static bool SafeArchitecture(string? value) => value == null || (Enum.TryParse<System.Runtime.InteropServices.Architecture>(value, out var architecture) && Enum.IsDefined(architecture) && architecture.ToString() == value);
    private static readonly HashSet<string> ExceptionNames = new(StringComparer.Ordinal) { "Exception", "OtherException", "InvalidOperationException", "ArgumentException", "ArgumentNullException", "IOException", "UnauthorizedAccessException", "TimeoutException", "OperationCanceledException", "TaskCanceledException", "HttpRequestException", "JsonException", "InvalidDataException", "AudioCaptureException", "COMException", "ObjectDisposedException", "NotSupportedException", "NullReferenceException", "OutOfMemoryException" };
    private static bool Valid(DiagnosticEvent e) => SafeVersion(e.AppVersion) && SafeBuild(e.Build) && SafeVersion(e.Windows) && SafeArchitecture(e.Architecture) && e.TimestampUtc.Year is >= 2000 and <= 9999 &&
        Enum.IsDefined(e.Kind) && Enum.IsDefined(e.Stage) && Enum.IsDefined(e.Error) && Enum.IsDefined(e.Model) && Enum.IsDefined(e.MicrophoneFault) &&
        (e.HttpStatus == null || e.HttpStatus is >= 100 and <= 599) &&
        (e.DurationMs == null || e.DurationMs is >= 0 and <= 3600000) &&
        (e.ExceptionTypes == null || (e.ExceptionTypes.Length <= 200 && e.ExceptionTypes.Split(',').Length <= 3 && e.ExceptionTypes.Split(',').All(ExceptionNames.Contains))) &&
        (e.StackHash == null || (e.StackHash.Length == 16 && e.StackHash.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f')));
    internal static bool IsAllowedException(string name) => ExceptionNames.Contains(name);
    public void Record(DiagnosticEvent item)
    {
        if (!Valid(item)) return;
        lock (gate)
        {
            var events = ReadCore().ToList(); events.Add(item);
            if (events.Count > MaxEvents) events.RemoveRange(0, events.Count - MaxEvents);
            string text = string.Join('\n', events.Select(e => JsonSerializer.Serialize(e, Json))) + "\n";
            while (Encoding.UTF8.GetByteCount(text) > MaxBytes && events.Count > 1)
            { events.RemoveAt(0); text = string.Join('\n', events.Select(e => JsonSerializer.Serialize(e, Json))) + "\n"; }
            Directory.CreateDirectory(directory);
            string temp = FilePath + ".tmp";
            try { File.WriteAllText(temp, text, new UTF8Encoding(false)); File.Move(temp, FilePath, true); }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
    private List<DiagnosticEvent> ReadCore()
    {
        if (!File.Exists(FilePath)) return new();
        if (new FileInfo(FilePath).Length > MaxBytes) return new();
        var result = new List<DiagnosticEvent>();
        foreach (var line in File.ReadLines(FilePath).Take(MaxEvents))
        {
            try { var item = JsonSerializer.Deserialize<DiagnosticEvent>(line, Json); if (item != null && Valid(item)) result.Add(item); }
            catch (JsonException) { }
        }
        return result;
    }
    public IReadOnlyList<DiagnosticEvent> Read() { lock (gate) return ReadCore(); }
    public void Clear() { lock (gate) { if (File.Exists(FilePath)) File.Delete(FilePath); } }
}

// The write gate is separate from the store so it can be tested without touching user data.
internal sealed class OptInDiagnosticsSink : IDiagnosticsSink
{
    private readonly IDiagnosticsSink inner;
    private readonly Func<bool> enabled;
    internal OptInDiagnosticsSink(IDiagnosticsSink inner, Func<bool> enabled) { this.inner = inner; this.enabled = enabled; }
    public void Record(DiagnosticEvent item) { if (enabled()) inner.Record(item); }
    public IReadOnlyList<DiagnosticEvent> Read() => inner.Read();
    public void Clear() => inner.Clear();
}

internal static class Diagnostics
{
    internal static string DirectoryPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IvySay", "diagnostics");
    private static readonly IDiagnosticsSink sink = new OptInDiagnosticsSink(new DiagnosticsStore(DirectoryPath),
        () => Preferences.TryLoad(out var preferences) && preferences.DiagnosticsEnabled);
    private static readonly object recentGate = new();
    private static readonly Queue<DiagnosticEvent> sessionFailures = new();
    private static readonly Queue<DiagnosticEvent> sessionTransitions = new();
    private static DiagnosticEvent? lastDictation, lastMicrophone;
    internal static DiagnosticEvent? LastDictation => lastDictation ?? Recent().LastOrDefault(e => e.Kind is DiagnosticKind.DictationSucceeded or DiagnosticKind.DictationFailed);
    internal static DiagnosticEvent? LastMicrophone => lastMicrophone ?? Recent().LastOrDefault(e => e.Kind is DiagnosticKind.MicrophoneOpened or DiagnosticKind.MicrophoneFallback or DiagnosticKind.MicrophoneFailed);
    internal static void Record(DiagnosticKind kind, DiagnosticStage stage = DiagnosticStage.None, Exception? error = null, long? durationMs = null, DiagnosticModel model = DiagnosticModel.Unknown, DiagnosticError? categoryOverride = null)
    {
        try
        {
            var category = error switch { null => DiagnosticError.None, HttpRequestException { StatusCode: not null } => DiagnosticError.Http,
                HttpRequestException => DiagnosticError.Network, TimeoutException => DiagnosticError.Timeout,
                OperationCanceledException => DiagnosticError.Cancelled, AudioCapture.AudioCaptureException => DiagnosticError.Microphone,
                InvalidDataException or JsonException => DiagnosticError.InvalidData, _ => DiagnosticError.Other };
            int? http = error is HttpRequestException h && h.StatusCode is { } code && (int)code is >= 100 and <= 599 ? (int)code : null;
            var item = new DiagnosticEvent(DateTime.UtcNow, kind, stage, categoryOverride ?? category, http, durationMs is >= 0 and <= 3600000 ? durationMs : null,
                kind == DiagnosticKind.Crash && error != null ? ExceptionChain(error) : null,
                kind == DiagnosticKind.Crash && error != null ? StackFingerprint(error) : null,
                AppVersion.Short, AppVersion.Build, Environment.OSVersion.Version.ToString(), System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString(), model,
                error is AudioCapture.AudioCaptureException microphone ? (DiagnosticMicrophoneFault)((int)microphone.Verdict.Fault + 1) : DiagnosticMicrophoneFault.None);
            if (kind is DiagnosticKind.DictationSucceeded or DiagnosticKind.DictationFailed) lastDictation = item;
            if (kind is DiagnosticKind.MicrophoneOpened or DiagnosticKind.MicrophoneFallback or DiagnosticKind.MicrophoneFailed) lastMicrophone = item;
            if (IsTransition(item)) lock (recentGate)
            {
                sessionTransitions.Enqueue(item);
                while (sessionTransitions.Count > 20) sessionTransitions.Dequeue();
            }
            if (IsFailure(item)) lock (recentGate)
            {
                sessionFailures.Enqueue(item);
                while (sessionFailures.Count > 5) sessionFailures.Dequeue();
            }
            sink.Record(item);
        }
        catch { /* Diagnostics must never interrupt the app. */ }
    }
    private static string ExceptionChain(Exception error)
    {
        var result = new List<string>();
        for (Exception? e = error; e != null && result.Count < 3; e = e.InnerException)
        {
            var t = e.GetType();
            string name = t.Assembly == typeof(Exception).Assembly || t.Assembly == typeof(Diagnostics).Assembly ? t.Name : "OtherException";
            result.Add(DiagnosticsStore.IsAllowedException(name) ? name : "OtherException");
        }
        return string.Join(',', result);
    }
    private static string? StackFingerprint(Exception error)
    {
        try
        {
            var frames = new StackTrace(error, false).GetFrames();
            if (frames == null || frames.Length == 0) return null;
            string signature = string.Join('|', frames.Take(32).Select(f => { var m = f.GetMethod(); return m == null ? "?" : m.Module.ModuleVersionId + ":" + m.MetadataToken; }));
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(signature)))[..16].ToLowerInvariant();
        }
        catch { return null; }
    }
    private static bool IsTransition(DiagnosticEvent e) => e.Kind is DiagnosticKind.StateIdle or DiagnosticKind.StateListening or DiagnosticKind.StateWorking or DiagnosticKind.StateDone or DiagnosticKind.StateProblem;
    internal static IReadOnlyList<DiagnosticEvent> RecentTransitions()
    {
        lock (recentGate) return Recent().Where(IsTransition).Concat(sessionTransitions).Distinct().OrderBy(e => e.TimestampUtc).TakeLast(20).ToArray();
    }
    private static bool IsFailure(DiagnosticEvent e) => e.Kind is DiagnosticKind.Crash or DiagnosticKind.DictationFailed or DiagnosticKind.MicrophoneFailed or DiagnosticKind.FormattingFailed or DiagnosticKind.UpdateFailed;
    internal static IReadOnlyList<DiagnosticEvent> Recent() { try { return sink.Read(); } catch { return Array.Empty<DiagnosticEvent>(); } }
    internal static IReadOnlyList<DiagnosticEvent> RecentFailures()
    {
        lock (recentGate) return Recent().Where(IsFailure).Concat(sessionFailures).Distinct().OrderBy(e => e.TimestampUtc).TakeLast(5).ToArray();
    }
    internal static void Clear()
    {
        sink.Clear();
        LocalActivation.Clear();
        lock (recentGate) { sessionFailures.Clear(); sessionTransitions.Clear(); }
        lastDictation = null; lastMicrophone = null;
    }
}
