using System.Text.Json;
using System.Text.RegularExpressions;

namespace IvySay;
internal sealed record VisualClick(int X, int Y, string Intent);
internal static class VisualActionPolicy
{
    internal const int MaximumSteps = 5;
    internal static int StepLimit(bool sequenceConsent) => sequenceConsent ? MaximumSteps : 1;
    // A changed screenshot is only a reason to continue, not proof of task success.
    internal static bool ScreenChanged(byte[] previous, byte[] current) => !System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(System.Security.Cryptography.SHA256.HashData(previous), System.Security.Cryptography.SHA256.HashData(current));
    // Reject unknown actions, multiple simultaneous calls and unknown safety states. Screen text
    // and model output are untrusted; this method never executes a model response.
    internal static VisualClick? Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.TryGetProperty("status", out var status) && (status.ValueKind != JsonValueKind.String || status.GetString() != "completed")) return null;
        if (!doc.RootElement.TryGetProperty("steps", out var steps) || steps.ValueKind != JsonValueKind.Array) return null;
        if (steps.EnumerateArray().Any(s => s.ValueKind != JsonValueKind.Object || !s.TryGetProperty("type", out var t) || t.ValueKind != JsonValueKind.String || t.GetString() is not ("function_call" or "model_output" or "thought"))) return null;
        var calls = steps.EnumerateArray().Where(s => s.ValueKind == JsonValueKind.Object && s.TryGetProperty("type", out var t) && t.GetString() == "function_call").ToArray();
        if (calls.Length != 1 || !calls[0].TryGetProperty("name", out var name) || name.GetString() != "click" || !calls[0].TryGetProperty("arguments", out var args) || args.ValueKind != JsonValueKind.Object) return null;
        if (!args.TryGetProperty("x", out var x) || !x.TryGetInt32(out int px) || px is < 0 or > 999 || !args.TryGetProperty("y", out var y) || !y.TryGetInt32(out int py) || py is < 0 or > 999) return null;
        if (args.TryGetProperty("safety_decision", out var safety))
        {
            if (safety.ValueKind != JsonValueKind.Object || !safety.TryGetProperty("decision", out var decision) || decision.ValueKind != JsonValueKind.String || decision.GetString() != "require_confirmation") return null;
        }
        string intent = args.TryGetProperty("intent", out var explanation) && explanation.ValueKind == JsonValueKind.String ? explanation.GetString() ?? "" : "";
        // Never let untrusted model wording become spoken approval. Its purpose is displayed only.
        if (intent.Length > 120 || intent.Any(char.IsControl)) intent = "";
        return new(px, py, intent);
    }
    internal static string? Goal(string? request)
    {
        var match = Regex.Match((request ?? "").Trim(), @"^help me (.{1,300})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return match.Success && !match.Groups[1].Value.Any(char.IsControl) ? match.Groups[1].Value.Trim() : null;
    }
    internal static (int X, int Y) Point(VisualClick click, int left, int top, int width, int height)
    {
        if (width <= 0 || height <= 0 || click.X is < 0 or > 999 || click.Y is < 0 or > 999) throw new ArgumentOutOfRangeException();
        return (checked(left + (int)((long)click.X * width / 1000)), checked(top + (int)((long)click.Y * height / 1000)));
    }
}
