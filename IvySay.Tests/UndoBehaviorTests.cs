using Xunit;

namespace IvySay.Tests;

public class UndoBehaviorTests
{
    [Fact]
    public void UndoIsAlwaysARemovalAndNeverTypesTheOriginalWords()
    {
        string source = RepositoryFile("IvySay", "MainWindow.xaml.cs");
        int start = source.IndexOf("private async Task UndoLastDictationAsync", StringComparison.Ordinal);
        Assert.True(start >= 0);
        int end = source.IndexOf("private static bool EngineReady", start, StringComparison.Ordinal);
        Assert.True(end > start);
        string undo = source[start..end];
        // Undo takes the insertion back. It does not restore a transcript, and there is no
        // setting that makes it type the sentence it just removed.
        Assert.DoesNotContain("session.Insert", undo);
        Assert.DoesNotContain("UndoBehavior", undo);
        Assert.DoesNotContain("Original words restored", undo);
        Assert.Contains("SetStatus(\"Undone\"", undo);
    }

    [Fact]
    public void RepairNeverRetypesTheInsertionToMakeAFreshTarget()
    {
        string source = RepositoryFile("IvySay", "MainWindow.xaml.cs");
        int start = source.IndexOf("async Task<bool> RestoreAsync", StringComparison.Ordinal);
        Assert.True(start >= 0);
        int end = source.IndexOf("async Task FailSafelyAsync", start, StringComparison.Ordinal);
        Assert.True(end > start);
        string restore = source[start..end];
        // A partial backspace used to type the remembered insertion back from MissingSuffix, which
        // is the sentence the user saw reappear a second or two after undo had removed it.
        Assert.DoesNotContain("MissingSuffix", restore);
        Assert.DoesNotContain("TypeTextBatch(missing", restore);
        Assert.Contains("Only an exact whole-document target may be repaired", restore);
    }

    [Fact]
    public void AFailedRouteStillCreditsARemovalProvenByTheCaret()
    {
        string source = RepositoryFile("IvySay", "MainWindow.xaml.cs");
        int start = source.IndexOf("async Task FailSafelyAsync", StringComparison.Ordinal);
        Assert.True(start >= 0);
        int end = source.IndexOf("        try\n        {", start, StringComparison.Ordinal);
        Assert.True(end > start);
        string failSafely = source[start..end];
        // The old failure path went straight from a failed route to a red "Nothing undone",
        // even when the caret already read exactly the pre-insertion text.
        Assert.Contains("UndoTextEdit.RemovedExactly(expected, atCaret)", failSafely);
        Assert.Contains("Succeed();", failSafely);
    }

    [Fact]
    public void SettingsNoLongerOffersAnUndoModeThatReinsertsText()
    {
        string xaml = RepositoryFile("IvySay", "SettingsView.xaml");
        string code = RepositoryFile("IvySay", "SettingsView.xaml.cs");
        Assert.DoesNotContain("UndoBehavior", xaml);
        Assert.DoesNotContain("UndoBehavior", code);
        Assert.DoesNotContain("Put my original words back", xaml);
    }

    static string RepositoryFile(params string[] parts)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "IvySay", "MainWindow.xaml.cs")))
            directory = directory.Parent;
        Assert.NotNull(directory);
        return File.ReadAllText(Path.Combine(new[] { directory!.FullName }.Concat(parts).ToArray()));
    }
}
