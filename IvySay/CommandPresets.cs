namespace IvySay;

// The named rewrites the preview offers. They are plain instructions, not model-specific syntax:
// the same provider prompt handles a spoken instruction and a preset, and a preset can be retried
// without touching the original selection.
internal sealed record CommandPreset(string Id, string Label, string Instruction);

internal static class CommandPresets
{
    public const string Shorter = "shorter";
    public const string Formal = "formal";
    public const string Friendly = "friendly";
    public const string Bullets = "bullets";
    public const string Grammar = "grammar";
    public const string Translate = "translate";

    public static readonly IReadOnlyList<CommandPreset> All = new[]
    {
        new CommandPreset(Shorter, "Shorter", "Rewrite the selection to be shorter while keeping its meaning and important details."),
        new CommandPreset(Formal, "More formal", "Rewrite the selection in a clear, formal, professional tone. Keep the meaning."),
        new CommandPreset(Friendly, "Friendly", "Rewrite the selection in a warm, friendly tone. Keep the meaning."),
        new CommandPreset(Bullets, "Bullets", "Rewrite the selection as a concise bulleted list, preserving the meaning and order."),
        new CommandPreset(Grammar, "Fix grammar", "Correct grammar, spelling and punctuation in the selection without changing its meaning or tone.")
    };

    public static readonly IReadOnlyList<string> Languages = new[]
    {
        "Spanish", "French", "German", "Italian", "Portuguese", "Polish",
        "Hindi", "Punjabi", "Arabic", "Japanese", "Korean", "Chinese (Simplified)"
    };

    public static string? Instruction(string id) => All.FirstOrDefault(p => p.Id == id)?.Instruction;

    public static string Translation(string language) =>
        $"Translate the selection into {language}. Preserve the meaning and return only the translation.";
}
