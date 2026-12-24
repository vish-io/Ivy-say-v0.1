using Xunit;

namespace IvySay.Tests;

public class LocalFormattingPipelineTests
{
    [Fact]
    public void LocalLayoutDoesNotDependOnTheRemovedPolishSwitch()
    {
        string source = Read("IvySay/MainWindow.xaml.cs");
        Assert.Contains("SpeechCommands.Parse(raw)", source);
        Assert.DoesNotContain("preferences.Polish", source);
        Assert.DoesNotContain("SpeechCommands.Parse(raw,", source);
    }

    [Fact]
    public void CloudFormattingFollowsTheEngineThatActuallyAnswered()
    {
        string source = Read("IvySay/MainWindow.xaml.cs");
        Assert.Contains("session.LastEngine == TranscriptionEngine.Cloud", source);
        Assert.Contains("bool cloudFormatting", source);
        Assert.DoesNotContain("cloudText", source);
    }

    [Fact]
    public void TheFinalTextGoesThroughLocalTypographyAndTheMeaningGuards()
    {
        string source = Read("IvySay/MainWindow.xaml.cs");
        Assert.Contains("LocalTypography.Apply(resultText)", source);
        Assert.Contains("FormattingFidelity.Review(corrected, resultText", source);
    }

    private static string Read(string relative)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "IvySay", "MainWindow.xaml.cs")))
            directory = directory.Parent;
        return File.ReadAllText(Path.Combine(directory!.FullName, relative));
    }
}
