using System.IO;
using System.Speech.Recognition;
using System.Text;

namespace IvySay;

internal sealed record LocalSpeechModel(string Id, string Name, string Culture, RecognizerInfo Info)
{
    public string Display => Name + " · " + Culture;
}

// The model manager for the engine Windows already ships. It does not download or pretend to
// download a model: a language pack the user installed for Windows speech is the model, and an
// absent pack is shown as absent.
internal static class LocalSpeechModels
{
    private static readonly object Gate = new();
    private static IReadOnlyList<LocalSpeechModel>? cached;

    public static IReadOnlyList<LocalSpeechModel> Installed()
    {
        var value = cached;
        if (value != null) return value;
        lock (Gate)
        {
            if (cached != null) return cached;
            cached = Load();
            return cached;
        }
    }

    public static void Refresh()
    {
        lock (Gate) cached = null;
    }

    public static bool Any => Installed().Count > 0;

    public static bool CanHandle(string? language)
    {
        var models = Installed();
        if (models.Count == 0) return false;
        if (string.IsNullOrEmpty(language) || language == "auto") return true;
        string? culture = SpeechLanguages.CultureFor(language);
        if (culture == null) return false;
        string prefix = culture[..2] + "-";
        return models.Any(model => model.Culture.Equals(culture, StringComparison.OrdinalIgnoreCase)
            || model.Culture.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
    }

    public static LocalSpeechModel? Find(string? language)
    {
        var models = Installed();
        if (models.Count == 0) return null;
        if (string.IsNullOrEmpty(language) || language == "auto") return models[0];
        string? culture = SpeechLanguages.CultureFor(language);
        if (culture == null) return null;
        string prefix = culture[..2] + "-";
        return models.FirstOrDefault(model => model.Culture.Equals(culture, StringComparison.OrdinalIgnoreCase))
            ?? models.FirstOrDefault(model => model.Culture.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
    }

    private static IReadOnlyList<LocalSpeechModel> Load()
    {
        if (!OperatingSystem.IsWindows()) return Array.Empty<LocalSpeechModel>();
        try
        {
            var usable = new List<LocalSpeechModel>();
            foreach (var info in SpeechRecognitionEngine.InstalledRecognizers())
            {
                try
                {
                    // A culture can be listed while its recognizer is unusable; opening it once is
                    // the only reliable check, and an unusable one is not offered as installed.
                    using (var probe = new SpeechRecognitionEngine(info)) { }
                    usable.Add(new LocalSpeechModel(info.Id, info.Name, info.Culture.Name, info));
                }
                catch (Exception) { }
            }
            return usable;
        }
        catch (Exception) { return Array.Empty<LocalSpeechModel>(); }
    }
}

internal sealed class WindowsSpeechTranscriber : ITranscriber
{
    public Task<string> TranscribeAsync(byte[] audio, bool opus, string key, string language, string hints, CancellationToken token)
    {
        if (opus) throw new LocalSpeechException("Offline speech needs uncompressed audio. Choose a cloud engine for compressed audio.");
        return Task.Run(() => Recognize(audio, language, token), token);
    }

    public Task WarmAsync(string key, CancellationToken token) => Task.CompletedTask;

    private static string Recognize(byte[] wav, string language, CancellationToken token)
    {
        var model = LocalSpeechModels.Find(language)
            ?? throw new LocalSpeechException("Offline speech is not installed for this language. Add it in Windows Settings, or use a Groq key.");
        try
        {
            using var engine = new SpeechRecognitionEngine(model.Info);
            engine.LoadGrammar(new DictationGrammar());
            var text = new StringBuilder();
            Exception? error = null;
            using var completed = new ManualResetEventSlim();
            engine.SpeechRecognized += (_, e) =>
            {
                string heard = e.Result?.Text?.Trim() ?? "";
                if (heard.Length == 0) return;
                lock (text) { if (text.Length > 0) text.Append(' '); text.Append(heard); }
            };
            engine.RecognizeCompleted += (_, e) => { error = e.Error; completed.Set(); };
            using var stream = new MemoryStream(wav, false);
            engine.SetInputToWaveStream(stream);
            engine.RecognizeAsync(RecognizeMode.Multiple);
            using (token.Register(() => { try { engine.RecognizeAsyncCancel(); } catch (Exception) { } }))
                completed.Wait(token);
            if (error != null) throw new LocalSpeechException("Windows speech could not read this recording. Try again, or use a Groq key.");
            string result;
            lock (text) result = text.ToString().Trim();
            if (result.Length == 0) throw new LocalSpeechException("Windows speech heard no words. Try again, or use a Groq key.");
            return result;
        }
        catch (OperationCanceledException) { throw; }
        catch (LocalSpeechException) { throw; }
        catch (Exception) { throw new LocalSpeechException("Windows speech could not read this recording. Try again, or use a Groq key."); }
    }
}
