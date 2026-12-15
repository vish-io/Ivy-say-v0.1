using System.IO;
using System.Speech.Recognition;
namespace IvySay;

// Examines short in-memory copies of the *existing* recorder's audio. It never opens a second
// microphone or sends its audio anywhere; unavailable recognition fails closed to the time cap.
internal static class ActionAudioControl
{
    internal static ActionVoiceControl.Command Recognize(byte[] pcm)
    {
        var recognizer = SpeechRecognitionEngine.InstalledRecognizers().FirstOrDefault(r => r.Culture.TwoLetterISOLanguageName == "en");
        if (recognizer == null) throw new InvalidOperationException("No English Windows speech recognizer is installed.");
        if (pcm.Length < 16000) return ActionVoiceControl.Command.None;
        using var engine = new SpeechRecognitionEngine(recognizer);
        var choices = new Choices("ivy stop", "stop ivy", "ivy cancel", "cancel ivy", "ivy done", "ivy finish", "ivy go quiet");
        engine.LoadGrammar(new Grammar(new GrammarBuilder(choices) { Culture = recognizer.Culture }));
        using var wav = new MemoryStream(WavEncoder.Encode16KhzMono(pcm));
        engine.SetInputToWaveStream(wav);
        var result = engine.Recognize(TimeSpan.FromSeconds(2));
        return result != null && result.Confidence >= .85f ? ActionVoiceControl.Parse(result.Text) : ActionVoiceControl.Command.None;
    }
}
