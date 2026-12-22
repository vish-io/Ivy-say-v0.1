using System.Windows.Media;

namespace IvySay;

// Single source of colour for anything painted from code.
// Mirrors LivingIvyTheme.xaml token-for-token: if a value changes there, change it here too.
// Keeping code-painted controls on named constants is what stops the Bud and the settings
// window from slowly drifting into different greens.
//
// Two palettes, one rule: every *window* is Paper (warm paper, white cards, amber actions, leaf
// green for growth), and the *Bud* is reserved for the pill and the tray, which float over other
// people's applications. Mixing them is the bug this split exists to prevent.
internal static class Palette
{
    // Mirrors LivingIvyTheme.xaml token-for-token. Amber is your voice, green is growth, paper is
    // the page. Names match the dictionary 1:1 so nothing has to translate between the two.

    // Paper: every window surface.
    public static readonly Color Background = FromHex(0xFAF8F4);
    public static readonly Color Surface = FromHex(0xFFFFFF);
    public static readonly Color Raised = FromHex(0xF2EFE9);
    public static readonly Color Foreground = FromHex(0x17181B);
    public static readonly Color Card = FromHex(0xFFFFFF);
    public static readonly Color Muted = FromHex(0xF2EFE9);
    public static readonly Color Secondary = FromHex(0xF2EFE9);
    public static readonly Color MutedForeground = FromHex(0x5C5F66);
    public static readonly Color Input = FromHex(0x85827B);
    public static readonly Color Border = FromHex(0xE3DED5);
    public static readonly Color Ring = FromHex(0xA25700);
    // The one filled action: burnt amber, the colour of a voice.
    public static readonly Color Primary = FromHex(0xA25700);
    public static readonly Color PrimaryForeground = FromHex(0xFFFFFF);
    // Growth: the vine, the leaves, and the one thing that went right.
    public static readonly Color Leaf = FromHex(0x18794E);
    // The logo's two inks, used only by the brand mark (Assets/Brand/ivy-say-logo.svg).
    public static readonly Color LogoGreen = FromHex(0x01652B);
    public static readonly Color LogoAmber = FromHex(0xB3661C);
    public static readonly Color Destructive = FromHex(0xC62F3B);
    public static readonly Color Success = FromHex(0x18794E);
    public static readonly Color Warning = FromHex(0x7A5B00);

    // The floating pill, and only the pill. It sits over other people's applications, so it is
    // always the dark set, on a white document and on a black canvas alike.
    public static readonly Color BudSurface = FromHex(0x1A1C20);
    public static readonly Color BudBorder = FromHex(0x6B7078);
    public static readonly Color BudText = FromHex(0xF4F2EE);
    public static readonly Color BudAccent = FromHex(0xFFB454);
    public static readonly Color BudVoice = FromHex(0x8EC5C0);
    public static readonly Color BudRaised = FromHex(0x23262B);
    public static readonly Color BudMutedForeground = FromHex(0xA6A9B0);
    public static readonly Color BudLeaf = FromHex(0x5FD39A);
    public static readonly Color BudDanger = FromHex(0xFF6B6B);
    public static readonly Color BudWarning = FromHex(0xF2D35E);

    private static Color FromHex(int rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
    public static SolidColorBrush Brush(Color color) { var brush = new SolidColorBrush(color); brush.Freeze(); return brush; }
}
