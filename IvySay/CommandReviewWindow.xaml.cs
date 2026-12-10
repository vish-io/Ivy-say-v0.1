using System.Windows;

namespace IvySay;
public partial class CommandReviewWindow : Window
{
    public string? ApprovedCommand { get; private set; }
    public CommandReviewWindow(string command)
    {
        InitializeComponent(); CommandText.Text = command;
    }
    private void Cancel(object sender, RoutedEventArgs e) => Close();
    private void Run(object sender, RoutedEventArgs e)
    {
        string value = CommandText.Text.Trim();
        if (!VoiceCommand.ValidShell(value)) { ErrorText.Text = "Use a single command line of up to 160 characters without hidden or control characters."; return; }
        ApprovedCommand = value; DialogResult = true;
    }
}
