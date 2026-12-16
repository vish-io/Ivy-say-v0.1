using IvySay;
using System.Speech.Recognition;
using Xunit;
using Xunit.Abstractions;

public class LocalActionSpeechIntegrationTests
{
    private readonly ITestOutputHelper output;
    public LocalActionSpeechIntegrationTests(ITestOutputHelper output) => this.output = output;

    [Fact]
    public async Task InstalledDictationEngineAcceptsAndFinishesLivePcmWhenAvailable()
    {
        if (!OperatingSystem.IsWindows()) { output.WriteLine("No Windows recognizer on this platform; integration not exercised."); return; }
        var selected = SpeechRecognitionEngine.InstalledRecognizers().FirstOrDefault(r => r.Culture.TwoLetterISOLanguageName == "en");
        if (selected == null) { output.WriteLine("No English recognizer installed; integration not exercised."); return; }
        try
        {
            using var probe = new SpeechRecognitionEngine(selected);
            probe.LoadGrammar(new DictationGrammar());
        }
        catch (Exception ex) { output.WriteLine($"Installed recognizer has no usable dictation grammar ({ex.GetType().Name}); integration not exercised."); return; }

        // A bounded startup catches deadlocks from waiting on PCM before the producer starts.
        var opening = Task.Run(() => new LocalActionSpeech());
        LocalActionSpeech local;
        try { local = await opening.WaitAsync(TimeSpan.FromSeconds(10)); }
        catch (Exception ex) { _ = opening.ContinueWith(t => { if (t.IsCompletedSuccessfully) t.Result.Dispose(); }); throw new InvalidOperationException("error local startup: " + ex.ToString().Replace("\r", " ").Replace("\n", " | "), ex); }
        using (local)
        {
            byte[] silence = new byte[32000];
            local.Feed(silence);
            try
            {
                string text = await local.FinishAsync(silence, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(15));
                Assert.NotNull(text);
            }
            catch (Exception ex) { throw new InvalidOperationException("error local finish: " + ex.ToString().Replace("\r", " ").Replace("\n", " | "), ex); }
        }
    }
}
