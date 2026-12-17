using System.Windows;
using System.Windows.Controls;

namespace IvySay;

internal sealed class ActionSetupDialog : Window
{
    internal ActionSetupDialog(Window owner)
    {
        Owner = owner; Title = "Hands-free typing"; Width = 490; SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ResizeMode = ResizeMode.NoResize;
        var content = new StackPanel { Margin = new Thickness(20) };
        content.Children.Add(new TextBlock { Text = "Hands-free typing", FontSize = 18, FontWeight = FontWeights.SemiBold });
        content.Children.Add(new TextBlock { Text = "Say Hey Ivy, then say the field and the text, for example: type hello in the search box. Groq transcribes your request; Google receives the request, screen image and field names to choose the field. Requires Groq and Google keys and an English Windows wake recognizer.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 12) });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(new Button { Content = "Cancel", MinWidth = 80, Margin = new Thickness(0, 0, 8, 0), IsCancel = true });
        var enable = new Button { Content = "Turn on", MinWidth = 85, IsDefault = true };
        enable.Click += (_, _) => DialogResult = true;
        buttons.Children.Add(enable); content.Children.Add(buttons); Content = content;
    }
}
