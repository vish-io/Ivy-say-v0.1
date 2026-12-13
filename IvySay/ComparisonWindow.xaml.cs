using System.Windows;
using System.IO;
using NAudio.Wave;
namespace IvySay;
public partial class ComparisonWindow : Window
{
    private byte[]? capturedWav;
    private WaveOutEvent? player;
    private WaveFileReader? reader;
    private static string StreamReasoningNote() =>
        "\nFormatter reasoning: " + (StreamingCompletion.ReasoningSeen
            ? "on (the model reasoned before editing; the reasoning text is discarded and never inserted)."
            : "off or absent for this response. A model that answers in one pass is more likely to miss small edits such as a dropped \"not\" on a long dictation.");

    public ComparisonWindow(string raw, string corrected, string? polished, string model, TimeSpan transcriptionTime, TimeSpan? formattingTime, TimeSpan? firstDeltaTime, string? error, string formattingModel, bool usedFallback, bool polishEnabled, bool personalized, byte[] wav, string microphone, string routingReason, string? snippetOutput = null)
    {
        InitializeComponent();
        capturedWav = wav;
        Closed += (_, _) => { StopPlayback(); capturedWav = null; };
        RawText.Text = raw;
        PersonalText.Text = corrected;
        PersonalLabel.Text = personalized ? "2 · After your local corrections" : "2 · Local corrections disabled";
        if (snippetOutput != null)
        {
            OutputLabel.Text = "3 · Snippet expansion (sent to app)";
            OutputText.Text = snippetOutput;
            Summary.Text = $"{model}: {transcriptionTime.TotalSeconds:F2}s · An exact spoken phrase matched a saved snippet. AI formatting was skipped.";
        }
        else if (polished != null)
        {
            OutputLabel.Text = "3 · AI formatter output (sent to app)";
            OutputText.Text = polished;
            Summary.Text = $"{model}: {transcriptionTime.TotalSeconds:F2}s · {formattingModel}{(usedFallback ? " (fallback; times include first attempt)" : " (selected)")}: first text: {firstDeltaTime!.Value.TotalSeconds:F2}s · AI total: {formattingTime!.Value.TotalSeconds:F2}s · routing: {routingReason}. The model may return text unchanged when no edit is needed.";
        }
        else
        {
            OutputLabel.Text = "3 · No AI output (stage 2 sent to app)";
            OutputText.Text = corrected;
            Summary.Text = $"{model}: {transcriptionTime.TotalSeconds:F2}s · " + (polishEnabled ? $"{formattingModel}{(usedFallback ? " (fallback attempted)" : " (selected)")} · routing: {routingReason} · Formatting not used: {error ?? "unknown error"}." : "AI formatting is disabled in settings.");
        }
        // Whether the formatter reasoned is the first thing to check when a long dictation came
        // back with the wrong edit: it usually means the model skipped reasoning, not that it
        // could not do the edit. Reported from the stream, not guessed.
        Summary.Text += StreamReasoningNote();
        Summary.Text += "\nCompare this output with the target app; Windows accepting input does not guarantee it was entered correctly.";
        Summary.Text += $"\nInput: {microphone} · {AudioSignal.Measure(wav.AsSpan(44)).Description}. Playback is the original WAV, before any optional compression.";
    }
    private void ArrangeStages(object sender, SizeChangedEventArgs e)
    {
        if (StageGrid == null) return;
        bool wide = e.NewSize.Width >= 800;
        for (int i = 0; i < 3; i++)
        {
            StageGrid.ColumnDefinitions[i].Width = wide || i == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            StageGrid.RowDefinitions[i].Height = !wide || i == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        }
        var cards = new[] { RawCard, PersonalCard, OutputCard };
        for (int i = 0; i < cards.Length; i++)
        {
            System.Windows.Controls.Grid.SetColumn(cards[i], wide ? i : 0);
            System.Windows.Controls.Grid.SetRow(cards[i], wide ? 0 : i);
            cards[i].Margin = wide ? new Thickness(i == 0 ? 0 : 5, 0, i == 2 ? 0 : 5, 0) : new Thickness(0, 0, 0, i == 2 ? 0 : 8);
        }
    }
    private void PlayAudio(object sender, RoutedEventArgs e)
    {
        StopPlayback();
        try
        {
            reader = new WaveFileReader(new MemoryStream(capturedWav!, writable: false));
            player = new WaveOutEvent();
            player.Init(reader);
            player.Play();
        }
        catch { StopPlayback(); IvyDialog.Show("Could not play the captured audio. Check your Windows output device.", "Ivy Say"); }
    }
    private void StopAudio(object sender, RoutedEventArgs e) => StopPlayback();
    private void StopPlayback() { player?.Stop(); player?.Dispose(); player = null; reader?.Dispose(); reader = null; }
    private void CloseWindow(object sender, RoutedEventArgs e) => Close();
}
