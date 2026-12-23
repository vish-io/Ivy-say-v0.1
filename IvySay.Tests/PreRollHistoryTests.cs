using System.Text.Json;
using IvySay;
using Xunit;

namespace IvySay.Tests;

public class PreRollHistoryTests
{
    [Fact]
    public void OldEntryWithoutReasonDoesNotClaimPreRoll()
    {
        var entry = JsonSerializer.Deserialize<HistoryEntry>("{\"Raw\":\"hello\",\"Result\":\"hello\",\"HasAudio\":false}");
        Assert.NotNull(entry);
        Assert.Null(entry!.AudioOmittedReason);
        Assert.Contains("No audio is available", HistoryEntry.AudioExplanation(entry));
    }

    [Fact]
    public void AudioSavedOrDeletedNeverClaimsPreRoll()
    {
        Assert.Null(HistoryEntry.OmissionReason(true, "PreRoll"));
        var normal = new HistoryEntry { HasAudio = true, Audio = new byte[44], AudioOmittedReason = "PreRoll" };
        normal.MarkAudioDeleted();
        Assert.Null(normal.Audio);
        Assert.False(normal.HasAudio);
        Assert.Null(normal.AudioOmittedReason);
        Assert.Contains("No audio is available", HistoryEntry.AudioExplanation(normal));
    }

    [Fact]
    public void OnlyExplicitPreRollReasonExplainsMissingAudio()
    {
        var entry = new HistoryEntry { HasAudio = false, AudioOmittedReason = "PreRoll" };
        var roundTrip = JsonSerializer.Deserialize<HistoryEntry>(JsonSerializer.Serialize(entry));
        Assert.Equal("Audio was not saved for this dictation because pre-roll was used.", HistoryEntry.AudioExplanation(roundTrip));
        Assert.Contains("No audio is available", HistoryEntry.AudioExplanation(new HistoryEntry { HasAudio = false }));
        Assert.Contains("No audio is available", HistoryEntry.AudioExplanation(new HistoryEntry { HasAudio = false, AudioOmittedReason = "Other" }));
        Assert.Equal("", HistoryEntry.AudioExplanation(new HistoryEntry { HasAudio = true, AudioOmittedReason = "PreRoll" }));
    }
}
