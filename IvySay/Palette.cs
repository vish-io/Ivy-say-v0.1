using System.Windows.Media;

namespace IvySay;

// Single source of colour for anything painted from code.
// Mirrors LivingIvyTheme.xaml token-for-token: if a value changes there, change it here too.
// Keeping code-painted controls on named constants is what stops the Bud and the settings
// window from slowly drifting into different greens.
//
// Two palettes, one rule: the *windows* are Paper (the light palette the v3 mocks are drawn
// on), and *Moss* is reserved for the Bud, the Tendril and the tray, which float over other
// people's applications. Mixing them is the bug this split exists to prevent.
internal static class Palette
{
    // Paper: every window surface. Names match the theme dictionary 1:1.
    public static readonly Color Background = FromHex(0xF3F6EC);
    public static readonly Color Surface = FromHex(0xFFFFFF);
    public static readonly Color Raised = FromHex(0xE8EEDD);
    public static readonly Color Foreground = FromHex(0x14221B);
    public static readonly Color Card = FromHex(0xFFFFFF);
    public static readonly Color Muted = FromHex(0xE8EEDD);
    public static readonly Color Secondary = FromHex(0xE8EEDD);
    public static readonly Color MutedForeground = FromHex(0x4D6155);
    public static readonly Color Input = FromHex(0x718270);
    public static readonly Color Border = FromHex(0xD5DEC8);
    public static readonly Color Ring = FromHex(0x2F6B3A);
    // The one accent: a sentence-case green used for the live state and the selected page.
    public static readonly Color Primary = FromHex(0x2F6B3A);
    public static readonly Color PrimaryForeground = FromHex(0xFFFFFF);
    public static readonly Color Destructive = FromHex(0xB3261E);
    public static readonly Color Success = FromHex(0x2F6B3A);
    public static readonly Color Warning = FromHex(0x725400);

    // Moss: the floating Bud and its menu only. Never used for a window surface.
    public static readonly Color BudSurface = FromHex(0x10201A);
    public static readonly Color BudBorder = FromHex(0x2C4A3B);
    public static readonly Color BudText = FromHex(0xEEF3E6);
    public static readonly Color BudAccent = FromHex(0xB7E26B);
    public static readonly Color BudRaised = FromHex(0x1F372C);
    public static readonly Color BudMutedForeground = FromHex(0xA9BCAE);
    public static readonly Color BudDanger = FromHex(0xFF8A80);
    public static readonly Color BudWarning = FromHex(0xF2D35E);

    private static Color FromHex(int rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
    public static SolidColorBrush Brush(Color color) { var brush = new SolidColorBrush(color); brush.Freeze(); return brush; }
}
