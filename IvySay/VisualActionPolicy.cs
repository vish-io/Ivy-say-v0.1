using System.Text.Json;
using System.Text.RegularExpressions;

namespace IvySay;
internal sealed record VisualClick(int X, int Y, string Intent, string Kind = "click", int EndX = 0, int EndY = 0, string? Direction = null, int Magnitude = 0, string? Text = null, string? Key = null)
{
    internal bool HasPoint => Kind is "click" or "double_click" or "right_click" or "middle_click" or "scroll" or "drag_and_drop";
}
internal static class VisualActionPolicy
{
    internal const int MaximumSteps = 5;
    internal static int StepLimit(bool sequenceConsent) => sequenceConsent ? MaximumSteps : 1;
    internal static bool ScreenChanged(byte[] previous, byte[] current) => !System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(System.Security.Cryptography.SHA256.HashData(previous), System.Security.Cryptography.SHA256.HashData(current));
    private static int? Coord(JsonElement args, string key) => args.TryGetProperty(key, out var e) && e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out int n) && n is >= 0 and <= 999 ? n : null;
    private static string? String(JsonElement args, string key) => args.TryGetProperty(key, out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;
    // Model output is untrusted. Unknown tools, parallel calls, safety decisions, malformed
    // coordinates, model-invented text and implicit Enter are rejected before any execution.
    internal static VisualClick? Parse(string json, string goal = "", bool extended = false)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.TryGetProperty("status", out var status) && (status.ValueKind != JsonValueKind.String || status.GetString() != "completed")) return null;
        if (!doc.RootElement.TryGetProperty("steps", out var steps) || steps.ValueKind != JsonValueKind.Array) return null;
        if (steps.EnumerateArray().Any(s => s.ValueKind != JsonValueKind.Object || !s.TryGetProperty("type", out var t) || t.ValueKind != JsonValueKind.String || t.GetString() is not ("function_call" or "model_output" or "thought"))) return null;
        var calls = steps.EnumerateArray().Where(s => s.GetProperty("type").GetString() == "function_call").ToArray();
        if (calls.Length != 1 || !calls[0].TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String || !calls[0].TryGetProperty("arguments", out var args) || args.ValueKind != JsonValueKind.Object) return null;
        string kind = name.GetString() ?? "";
        if (kind != "click" && !extended) return null;
        if (args.TryGetProperty("safety_decision", out var safety) && (safety.ValueKind != JsonValueKind.Object || !safety.TryGetProperty("decision", out var decision) || decision.ValueKind != JsonValueKind.String || decision.GetString() != "require_confirmation")) return null;
        string intent = String(args, "intent") ?? "";
        if (intent.Length > 120 || intent.Any(char.IsControl)) intent = "";
        if (kind is "click" or "double_click" or "right_click" or "middle_click" or "scroll" or "drag_and_drop")
        {
            int? x = Coord(args, kind == "drag_and_drop" ? "start_x" : "x"), y = Coord(args, kind == "drag_and_drop" ? "start_y" : "y");
            if (x == null || y == null) return null;
            int ex = 0, ey = 0, magnitude = 0; string? direction = null;
            if (kind == "drag_and_drop") { var dx = Coord(args, "end_x"); var dy = Coord(args, "end_y"); if (dx == null || dy == null) return null; ex = dx.Value; ey = dy.Value; }
            if (kind == "scroll")
            {
                direction = String(args, "direction")?.ToLowerInvariant();
                if (direction is not ("up" or "down" or "left" or "right")) return null;
                if (args.TryGetProperty("magnitude_in_pixels", out var m)) { if (m.ValueKind != JsonValueKind.Number || !m.TryGetInt32(out magnitude) || magnitude is < 1 or > 999) return null; }
                else magnitude = 300;
            }
            return new(x.Value, y.Value, intent, kind, ex, ey, direction, magnitude);
        }
        if (kind == "type")
        {
            string? text = String(args, "text");
            if (string.IsNullOrWhiteSpace(text) || text.Length > 250 || text.Any(char.IsControl) || !goal.Contains(text, StringComparison.OrdinalIgnoreCase) || !Regex.IsMatch(goal, @"\b(type|write|enter)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) || Regex.IsMatch(text, @"\b(yes|confirm)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return null;
            if (args.TryGetProperty("press_enter", out var enter) && enter.ValueKind != JsonValueKind.False) return null;
            if (args.TryGetProperty("x", out _) || args.TryGetProperty("y", out _)) return null;
            return new(0, 0, intent, kind, Text: text);
        }
        if (kind == "hotkey")
        {
            if (!args.TryGetProperty("keys", out var keys) || keys.ValueKind != JsonValueKind.Array || keys.GetArrayLength() != 2 || keys[0].ValueKind != JsonValueKind.String || keys[1].ValueKind != JsonValueKind.String) return null;
            string modifier = (keys[0].GetString() ?? "").ToLowerInvariant();
            string key = (keys[1].GetString() ?? "").ToLowerInvariant();
            if (modifier is "control" or "ctrl") modifier = "ctrl";
            string? evidence = (modifier, key) switch {
                ("ctrl", "a") => @"\bselect\s+all\b", ("ctrl", "c") => @"\bcopy\b", ("ctrl", "v") => @"\bpaste\b",
                ("ctrl", "x") => @"\bcut\b", ("ctrl", "s") => @"\bsave\b", ("ctrl", "f") => @"\b(find|search)\b",
                ("ctrl", "z") => @"\bundo\b", ("ctrl", "y") => @"\bredo\b", ("ctrl", "n") => @"\bnew\b",
                ("ctrl", "o") => @"\bopen\b", ("ctrl", "w") => @"\bclose\b", ("ctrl", "p") => @"\bprint\b",
                ("shift", "tab") => @"\b(previous|back|shift\s+tab)\b", _ => null
            };
            if (evidence == null || !Regex.IsMatch(goal, evidence, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return null;
            return new(0, 0, intent, kind, Key: modifier + "+" + key);
        }
        if (kind == "press_key")
        {
            string? key = String(args, "key")?.ToLowerInvariant();
            if (key is not ("tab" or "escape" or "arrowup" or "arrowdown" or "arrowleft" or "arrowright" or "pageup" or "pagedown" or "home" or "end" or "backspace" or "delete" or "space" or "enter")) return null;
            if (key == "enter" && !Regex.IsMatch(goal, @"\b(?:press|send|hit)\s+enter\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return null;
            return new(0, 0, intent, kind, Key: key);
        }
        return null;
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
