using IvySay;
using Xunit;

public class ShortcutNamesTests
{
    // WPF's Key enum names: the test passes the same names KeyInterop produces.
    private static string Name(int key) => key switch
    {
        0xC0 => "Oem3",
        0xE2 => "Oem8",
        0x49 => "I",
        0x20 => "Space",
        _ => "Key" + key
    };

    private static string Label(ShortcutBinding binding) =>
        ShortcutNames.Label(binding.Key, binding.Modifiers, Name);

    [Fact]
    public void TheKeyAboveTabReadsAsItsSymbolNotAnOemCode()
    {
        // "Oem3" is WPF's internal name for the key above Tab. Nobody has that key on a keyboard.
        Assert.Equal("`", Label(new ShortcutBinding(0xC0, 0, false)));
        Assert.Equal("Shift + `", Label(new ShortcutBinding(0xC0, 4, false)));
        Assert.Equal("Ctrl + Alt + `", Label(new ShortcutBinding(0xC0, 3, false)));
        Assert.Equal("\\", ShortcutNames.KeyName("Oem8"));
        // Every other key keeps its own short name.
        Assert.Equal("I", ShortcutNames.KeyName("I"));
        Assert.Equal("Space", ShortcutNames.KeyName("Space"));
    }

    [Fact]
    public void ModifiersAlwaysReadInTheSameOrder()
    {
        // Ctrl, Win, Alt, Shift, then the key: the order this label has always written, so a
        // binding the user already chose reads the same way it did before.
        Assert.Equal("Ctrl + Win + Alt + I", Label(new ShortcutBinding(0x49, 11, false)));
        Assert.Equal("Win + Space", Label(new ShortcutBinding(0x20, 8, true)));
    }

    [Fact]
    public void AnUnsetShortcutSaysSoInsteadOfRenderingEmpty()
    {
        Assert.Equal("Not set — click to choose", ShortcutNames.Unset);
    }
}
