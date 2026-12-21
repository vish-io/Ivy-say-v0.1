namespace IvySay;

// Windows virtual key and RegisterHotKey modifier flags. Legacy options map here unchanged.
internal readonly record struct ShortcutBinding(int Key, uint Modifiers, bool Hold)
{
    // Undo uses a modified key; onboarding tries a modified dictation shortcut and reports
    // registration conflicts. Modifier bits: Alt = 1, Control = 2, Shift = 4, Win = 8.
    public const int DefaultKey = 0x5A; // Z
    public const uint DefaultModifiers = 3; // Ctrl + Alt
    // Ask Ivy is the differentiator, not an empty settings row. Ctrl + Alt + R is intentionally
    // separate from the dictation shortcut and from Ctrl + Alt + Z undo.
    public const int CommandDefaultKey = 0x52; // R
    public const uint CommandDefaultModifiers = 3; // Ctrl + Alt
    public static ShortcutBinding OnboardingDefault => new(0x20, 9, false); // Win + Alt + Space
    public static ShortcutBinding Default => new(DefaultKey, DefaultModifiers, false);
    public static ShortcutBinding CommandDefault => new(CommandDefaultKey, CommandDefaultModifiers, false);
    // Key 0 means "not chosen yet". It is not a valid binding, and every path that registers a
    // hotkey checks Valid first, so an unbound shortcut is simply never registered.
    public static ShortcutBinding None => new(0, 0, false);
    public bool Valid => Key is >= 1 and <= 254 && (Modifiers & ~15u) == 0 && !(Key is >= 0x10 and <= 0x12 or >= 0x5B and <= 0x5C or >= 0xA0 and <= 0xA5);
    public static ShortcutBinding From(Preferences p) => p.ShortcutKey > 0
        ? new(p.ShortcutKey, p.ShortcutModifiers, p.ShortcutMode == "Hold")
        // Legacy names are still honoured so an existing choice is not silently changed. A file
        // with no shortcut at all gets None: the user picks their own dictation key.
        : p.Shortcut switch
        {
            "Oem3" => new(0xC0, 0, false),
            "AltWinSpace" => new(0x20, 9, false),
            "CtrlWinSpace" => new(0x20, 10, false),
            "CtrlShiftSpace" => new(0x20, 6, false),
            "AltShiftSpace" => new(0x20, 5, false),
            _ => None
        };
}
