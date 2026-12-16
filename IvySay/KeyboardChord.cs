using System.Globalization;

namespace IvySay;

// A shortcut is a bounded sequence of Windows virtual keys, not a list of permitted tasks.
// VK_XX permits valid virtual key codes which do not have one of the common aliases below.
internal static class KeyboardChord
{
    internal readonly record struct Key(ushort Vk, bool Extended, string Name);
    internal static Key[]? Parse(IEnumerable<string> names)
    {
        var result = new List<Key>();
        foreach (string raw in names)
        {
            if (raw == null || raw.Length is < 1 or > 24 || result.Count >= 8) return null;
            string name = raw.Trim().ToLowerInvariant().Replace("_", "").Replace(" ", "");
            ushort code;
            if (name.Length == 1 && char.IsAsciiLetterOrDigit(name[0])) code = (ushort)char.ToUpperInvariant(name[0]);
            else if (name.Length >= 2 && name[0] == 'f' && int.TryParse(name[1..], NumberStyles.None, CultureInfo.InvariantCulture, out int f) && f is >= 1 and <= 24) code = (ushort)(0x70 + f - 1);
            else if (name.StartsWith("vk", StringComparison.Ordinal) && ushort.TryParse(name.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort vk) && vk is >= 1 and <= 254) code = vk;
            else code = name switch {
                "ctrl" or "control" => 0x11, "shift" => 0x10, "alt" or "option" => 0x12, "win" or "windows" or "meta" or "super" => 0x5B,
                "leftctrl" or "leftcontrol" or "lctrl" => 0xA2, "rightctrl" or "rightcontrol" or "rctrl" => 0xA3, "leftshift" or "lshift" => 0xA0, "rightshift" or "rshift" => 0xA1, "leftalt" or "lalt" => 0xA4, "rightalt" or "ralt" or "altgr" => 0xA5, "rightwin" or "rwin" => 0x5C,
                "enter" or "return" => 0x0D, "tab" => 0x09, "escape" or "esc" => 0x1B, "space" or "spacebar" => 0x20, "backspace" => 0x08, "delete" or "del" => 0x2E, "insert" or "ins" => 0x2D,
                "arrowup" or "up" => 0x26, "arrowdown" or "down" => 0x28, "arrowleft" or "left" => 0x25, "arrowright" or "right" => 0x27, "pageup" or "pgup" => 0x21, "pagedown" or "pgdn" => 0x22, "home" => 0x24, "end" => 0x23,
                "capslock" => 0x14, "numlock" => 0x90, "scrolllock" => 0x91, "printscreen" or "prtsc" => 0x2C, "pause" or "break" => 0x13, "apps" or "menu" => 0x5D,
                "numpad0" => 0x60, "numpad1" => 0x61, "numpad2" => 0x62, "numpad3" => 0x63, "numpad4" => 0x64, "numpad5" => 0x65, "numpad6" => 0x66, "numpad7" => 0x67, "numpad8" => 0x68, "numpad9" => 0x69,
                "multiply" => 0x6A, "add" or "numpadplus" => 0x6B, "subtract" or "numpadminus" => 0x6D, "decimal" => 0x6E, "divide" => 0x6F,
                "semicolon" or ";" => 0xBA, "equals" or "=" or "plus" or "+" => 0xBB, "comma" or "," => 0xBC, "minus" or "-" => 0xBD, "period" or "." => 0xBE, "slash" or "/" => 0xBF, "backquote" or "`" => 0xC0, "leftbracket" or "[" => 0xDB, "backslash" or "\\" => 0xDC, "rightbracket" or "]" => 0xDD, "quote" or "'" => 0xDE,
                _ => 0
            };
            if (code == 0 || result.Any(k => k.Vk == code)) return null;
            bool extended = code is 0x21 or 0x22 or 0x23 or 0x24 or 0x25 or 0x26 or 0x27 or 0x28 or 0x2D or 0x2E or 0x5B or 0x5C or 0x5D or 0x6F or 0x90 or 0xA3 or 0xA5;
            result.Add(new Key(code, extended, name));
        }
        return result.Count > 0 ? result.ToArray() : null;
    }
    // Only parsed names survive; there is no arbitrary model text in the spoken label.
    internal static string Label(Key[] keys) => string.Join(" plus ", keys.Select(k => k.Name));
    internal static string Encode(Key[] keys) => string.Join("|", keys.Select(k => k.Vk.ToString("X2", CultureInfo.InvariantCulture)));
    internal static Key[]? Decode(string? encoded) => encoded == null ? null : Parse(encoded.Split('|').Select(s => "vk" + s));
}
