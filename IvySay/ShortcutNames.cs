namespace IvySay;

// How a shortcut reads on screen.
//
// WPF names some keys by their internal OEM code: Oem3 is the key above Tab on a US layout,
// Oem8 the extra key beside Enter on some layouts. "Oem3" is not a name anybody recognises on
// a keyboard, so those two get the familiar symbol. Every other key keeps WPF's own short name
// (A, F9, Space, LeftShift). The modifier order is fixed so the same binding always reads the
// same way, in the same order the mock uses.
internal static class ShortcutNames
{
    // The label for WPF's key name (it omits the "Key." prefix). Kept pure, and linked into the
    // tests, so the naming rule is testable without a running WPF dispatcher.
    public static string KeyName(string wpfKeyName) => wpfKeyName switch
    {
        "Oem3" => "`",
        "Oem8" => "\\",
        _ => wpfKeyName
    };

    public const string Unset = "Not set — click to choose";

    // "Ctrl + Win + Alt + I" for a chosen key. Modifier bits are RegisterHotKey's own numbering:
    // Alt = 1, Control = 2, Shift = 4, Win = 8. The order is Ctrl, Win, Alt, Shift, which is how
    // the app has always written them, so an existing binding reads as it did before.
    public static string Label(int virtualKey, uint modifiers, Func<int, string> nameForVirtualKey)
    {
        var parts = new List<string>();
        if ((modifiers & 2) != 0) parts.Add("Ctrl");
        if ((modifiers & 8) != 0) parts.Add("Win");
        if ((modifiers & 1) != 0) parts.Add("Alt");
        if ((modifiers & 4) != 0) parts.Add("Shift");
        parts.Add(KeyName(nameForVirtualKey(virtualKey)));
        return string.Join(" + ", parts);
    }
}
