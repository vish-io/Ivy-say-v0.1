using System.Globalization;
using System.Speech.Recognition;

namespace IvySay;

// Local, opt-in, fixed-grammar wake listener. It never transcribes arbitrary speech or uploads it.
internal sealed class ActionWakeListener : IDisposable
{
    private readonly SpeechRecognitionEngine engine;
    internal ActionWakeListener(Action recognized)
    {
        var recognizer = SpeechRecognitionEngine.InstalledRecognizers()
            .FirstOrDefault(r => r.Culture.TwoLetterISOLanguageName == "en")
            ?? throw new InvalidOperationException("Install a Windows English speech recognizer to use wake listening.");
        engine = new SpeechRecognitionEngine(recognizer);
        try
        {
            var choices = new Choices("hey ivy", "ivy listen");
            var grammar = new Grammar(new GrammarBuilder(choices) { Culture = recognizer.Culture });
            engine.LoadGrammar(grammar);
            engine.SetInputToDefaultAudioDevice();
            engine.SpeechRecognized += (_, e) => { if (e.Result.Confidence >= .85f) recognized(); };
            engine.RecognizeAsync(RecognizeMode.Multiple);
        }
        catch { engine.Dispose(); throw; }
    }
    public void Dispose() { try { engine.RecognizeAsyncCancel(); } catch { } engine.Dispose(); }
}
