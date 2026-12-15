using System.Globalization;
using System.Speech.Recognition;

namespace IvySay;

// Local, opt-in, fixed-grammar wake listener. It never transcribes arbitrary speech or uploads it.
internal sealed class ActionWakeListener : IDisposable
{
    private readonly SpeechRecognitionEngine engine;
    internal ActionWakeListener(Action recognized, params string[] phrases) : this(_ => recognized(), phrases) { }
    internal ActionWakeListener(Action<string> recognized, params string[] phrases)
    {
        var recognizer = SpeechRecognitionEngine.InstalledRecognizers()
            .FirstOrDefault(r => r.Culture.TwoLetterISOLanguageName == "en")
            ?? throw new InvalidOperationException("Install a Windows English speech recognizer to use wake listening.");
        engine = new SpeechRecognitionEngine(recognizer);
        try
        {
            var choices = new Choices(phrases.Length == 0 ? new[] { "hey ivy", "ivy listen" } : phrases);
            var grammar = new Grammar(new GrammarBuilder(choices) { Culture = recognizer.Culture });
            engine.LoadGrammar(grammar);
            engine.SetInputToDefaultAudioDevice();
            engine.SpeechRecognized += (_, e) => { if (e.Result.Confidence >= .85f) recognized(e.Result.Text); };
            engine.RecognizeAsync(RecognizeMode.Multiple);
        }
        catch { engine.Dispose(); throw; }
    }
    public void Dispose() { try { engine.RecognizeAsyncCancel(); } catch { } engine.Dispose(); }
}
