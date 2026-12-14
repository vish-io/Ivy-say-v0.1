using System.Windows.Media;

namespace IvySay;

// Single source of colour for anything painted from code.
// Mirrors LivingIvyTheme.xaml token-for-token: if a value changes there, change it here too.
// Keeping code-painted controls on named constants is what stops the Bud and the settings
// window from slowly drifting into different greens.
internal static class Palette
{
    // Moss: the surfaces every window sits on.
    public static readonly Color Background = FromHex(0x10201A);
    public static readonly Color Foreground = FromHex(0xEEF3E6);
    public static readonly Color Card = FromHex(0x172B22);
    public static readonly Color Muted = FromHex(0x1F372C);
    public static readonly Color Secondary = FromHex(0x1F372C);
    public static readonly Color MutedForeground = FromHex(0xA9BCAE);
    public static readonly Color Input = FromHex(0x6F8F7D);
    public static readonly Color Border = FromHex(0x2C4A3B);
    public static readonly Color Ring = FromHex(0xB7E26B);
    // Lime is the one accent: the live state, the bud, the leaf.
    public static readonly Color Primary = FromHex(0xB7E26B);
    public static readonly Color PrimaryForeground = FromHex(0x10201A);
    public static readonly Color Destructive = FromHex(0xFF8A80);
    public static readonly Color Success = FromHex(0xB7E26B);
    public static readonly Color Warning = FromHex(0xF2D35E);

    private static Color FromHex(int rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
    public static SolidColorBrush Brush(Color color) { var brush = new SolidColorBrush(color); brush.Freeze(); return brush; }
}
