using System.Windows.Media;

namespace IvySay;

// Single source of colour for anything painted from code.
// Mirrors ObsidianTheme.xaml token-for-token: if a value changes there, change it here too.
// Keeping code-painted controls on named constants is what stops the pill and the settings
// window from slowly drifting into different shades of black.
internal static class Palette
{
    public static readonly Color Background = FromHex(0x000000);
    public static readonly Color Foreground = FromHex(0xFAFAFA);
    public static readonly Color Card = FromHex(0x09090B);
    public static readonly Color Muted = FromHex(0x18181B);
    public static readonly Color Secondary = FromHex(0x27272A);
    public static readonly Color MutedForeground = FromHex(0xA1A1AA);
    public static readonly Color Input = FromHex(0x3F3F46);
    public static readonly Color Ring = FromHex(0x52525B);
    public static readonly Color Destructive = FromHex(0xF87171);
    public static readonly Color Success = FromHex(0x4ADE80);
    public static readonly Color Warning = FromHex(0xFBBF24);

    private static Color FromHex(int rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
    public static SolidColorBrush Brush(Color color) { var brush = new SolidColorBrush(color); brush.Freeze(); return brush; }
}
