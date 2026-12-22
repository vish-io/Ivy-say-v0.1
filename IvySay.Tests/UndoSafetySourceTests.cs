using Xunit;

public class UndoSafetySourceTests
{
    private static string Source(string file)
    {
        var path = new DirectoryInfo(AppContext.BaseDirectory);
        while (path != null && !File.Exists(Path.Combine(path.FullName, "IvySay", file))) path = path.Parent;
        return File.ReadAllText(Path.Combine(path?.FullName ?? throw new InvalidOperationException("Source root missing"), "IvySay", file));
    }

    [Fact]
    public void UndoWaitsForItsOwnShortcutAndNeverUsesBlindBackspaces()
    {
        string source = Source("MainWindow.xaml.cs");
        int start = source.IndexOf("private async void UndoLastDictation()", StringComparison.Ordinal);
        int end = source.IndexOf("private static bool EngineReady()", start, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start);
        string undo = source[start..end];
        Assert.Contains("ShortcutReleaseWait.WaitAsync(() => Native.ShortcutHeld(undoShortcut)", undo);
        Assert.Contains("UndoSelection.SelectVerified", undo);
        Assert.Contains("UndoSelection.SelectedMatches", undo);
        Assert.Contains("InsertionGuard.HasUnsafeCharacters", undo);
        Assert.DoesNotContain("SendBackspace", undo);
    }

    [Fact]
    public void GuardRejectsUnknownFieldsAndChecksTheExactRange()
    {
        string source = Source("UndoSelection.cs");
        Assert.Contains("control == IntPtr.Zero", source);
        Assert.Contains("AutomationElement.IsPasswordProperty", source);
        Assert.Contains("GetRuntimeId().SequenceEqual", source);
        Assert.Contains("snapshot.Inserted, StringComparison.Ordinal", source);
        Assert.Contains("TextPatternRangeEndpoint.End", source);
    }
}
