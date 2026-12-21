using System.IO;
using System.Net.Http;

namespace IvySay;

// One route for every dictation. The mode is read per attempt so changing it in Settings applies
// to the next recording without a restart. Auto tries the cloud, then Windows speech; it never
// falls back on a rejected key or a cancelled session, and it never claims the cloud was used
// when the local engine answered.
internal sealed class TranscriptionRouter : ITranscriber, ITranscriptionEngineInfo
{
    private readonly ITranscriber cloud;
    private readonly ITranscriber local;
    private readonly Func<Preferences> loadPreferences;
    private readonly Func<string, bool> canUseLocal;

    public TranscriptionRouter(ITranscriber cloud, ITranscriber local, Func<string, bool> canUseLocal,
        Func<Preferences>? loadPreferences = null)
    {
        this.cloud = cloud;
        this.local = local;
        this.loadPreferences = loadPreferences ?? Preferences.Load;
        this.canUseLocal = canUseLocal;
    }

    public TranscriptionEngine LastEngine { get; private set; }

    public async Task<string> TranscribeAsync(byte[] audio, bool opus, string key, string language, string hints, CancellationToken token)
    {
        LastEngine = TranscriptionEngine.None;
        var preferences = loadPreferences();
        string mode = TranscriptionModes.Normalize(preferences.TranscriptionMode);
        bool localAvailable = canUseLocal(language);

        if (mode == TranscriptionModes.Local)
        {
            if (!localAvailable) throw new LocalSpeechException("Offline speech is not installed for this language. Add it in Windows Settings, or use a Groq key.");
            LastEngine = TranscriptionEngine.WindowsSpeech;
            return await local.TranscribeAsync(audio, opus, key, language, hints, token).ConfigureAwait(false);
        }

        if (string.IsNullOrWhiteSpace(key))
        {
            if (mode == TranscriptionModes.Auto && localAvailable)
            {
                LastEngine = TranscriptionEngine.WindowsSpeech;
                return await local.TranscribeAsync(audio, opus, key, language, hints, token).ConfigureAwait(false);
            }
            throw new InvalidOperationException("A Groq key or offline speech language is needed before dictating.");
        }

        if (mode == TranscriptionModes.Cloud)
        {
            LastEngine = TranscriptionEngine.Cloud;
            return await cloud.TranscribeAsync(audio, opus, key, language, hints, token).ConfigureAwait(false);
        }

        try
        {
            string result = await cloud.TranscribeAsync(audio, opus, key, language, hints, token).ConfigureAwait(false);
            LastEngine = TranscriptionEngine.Cloud;
            return result;
        }
        catch (Exception ex) when (CanFallBack(ex, token, localAvailable))
        {
            Diagnostics.Record(DiagnosticKind.TranscriptionFallback, DiagnosticStage.Transcription, ex, model: DiagnosticModel.WindowsSpeech);
            LastEngine = TranscriptionEngine.WindowsSpeech;
            return await local.TranscribeAsync(audio, opus, key, language, hints, token).ConfigureAwait(false);
        }
    }

    public Task WarmAsync(string key, CancellationToken token)
    {
        var preferences = loadPreferences();
        if (TranscriptionModes.AllowsCloud(preferences.TranscriptionMode) && !string.IsNullOrWhiteSpace(key))
            return cloud.WarmAsync(key, token);
        return Task.CompletedTask;
    }

    private static bool CanFallBack(Exception error, CancellationToken token, bool localAvailable)
    {
        if (!localAvailable || token.IsCancellationRequested) return false;
        // A rejected key is a setup problem the user has to see, not a reason to quietly change
        // engines. Transport failures, timeouts, rate limits and provider errors are the cases
        // where the words can still be captured locally.
        if (error is HttpRequestException { StatusCode: System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden }) return false;
        return error is HttpRequestException or IOException or TimeoutException or OperationCanceledException;
    }
}
