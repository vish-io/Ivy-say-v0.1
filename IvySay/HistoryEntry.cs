namespace IvySay;

internal sealed class HistoryEntry
{
    internal const string PreRollReason = "PreRoll";
    public Guid Id { get; set; }
    public DateTimeOffset CreatedUtc { get; set; }
    public string Raw { get; set; } = "";
    public string Result { get; set; } = "";
    public byte[]? Audio { get; set; }
    public bool HasAudio { get; set; }
    // Older entries have no reason and must not be described as pre-roll.
    public string? AudioOmittedReason { get; set; }
    public string? App { get; set; }

    internal static string? OmissionReason(bool includeAudio, string? reason) => includeAudio ? null : reason;
    internal void MarkAudioDeleted() { Audio = null; HasAudio = false; AudioOmittedReason = null; }

    internal static string AudioExplanation(HistoryEntry? entry) =>
        entry is { HasAudio: false, AudioOmittedReason: PreRollReason }
            ? "Audio was not saved for this dictation because pre-roll was used."
            : entry is { HasAudio: false } ? "No audio is available for this entry; it was not saved or was deleted." : "";
}
