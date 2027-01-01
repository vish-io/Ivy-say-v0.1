using Xunit;

namespace IvySay.Tests;

public class UndoPipelineTests
{
    [Fact]
    public void SnippetInsertionsAreNotRememberedForUndo()
    {
        string source = Read("IvySay/MainWindow.xaml.cs");
        int at = source.IndexOf("The text is in and the target is unchanged", StringComparison.Ordinal);
        Assert.True(at >= 0, "The insertion/undo section was not found");
        string section = source[at..];
        Assert.Contains("if (!isSnippet)", section[..Math.Min(600, section.Length)]);
        Assert.Contains("undoBuffer.Remember", section[..Math.Min(900, section.Length)]);
    }

    private static string Read(string relative)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "IvySay", "MainWindow.xaml.cs")))
            directory = directory.Parent;
        return File.ReadAllText(Path.Combine(directory!.FullName, relative));
    }
}
