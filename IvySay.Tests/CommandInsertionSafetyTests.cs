using Xunit;

// Wiring checks only: an actual Windows desktop test is needed for cross-process UIA and SendInput.
public class CommandInsertionSafetyTests
{
    private static string Source(string file)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "IvySay", file))) root = root.Parent;
        return File.ReadAllText(Path.Combine(root?.FullName ?? throw new InvalidOperationException("Source root missing"), "IvySay", file));
    }

    [Fact]
    public void AcceptWaitsForKeysAndVerifiesExactSelectionBeforeInsertion()
    {
        var source = Source("MainWindow.xaml.cs");
        int start = source.IndexOf("private async Task<CommandAcceptResult> InsertCommandResultAsync", StringComparison.Ordinal);
        int end = source.IndexOf("private async Task PollSelectionBubbleAsync", start, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start);
        string method = source[start..end];
        Assert.Contains("ShortcutReleaseWait.WaitAsync", method);
        Assert.Contains("Native.KeyHeld(0x0D)", method);
        Assert.Contains("Native.ActivateWindow(target);", method);
        Assert.DoesNotContain("Native.ActivateWindow(target, targetControl)", method);
        Assert.Contains("CommandSelection.Verify(target, targetProcessId, selection)", method);
        Assert.Contains("attempt >= 1 && attempt % 2 == 1", method);
        Assert.Contains("if (!verified || Native.AssessTarget(target).risky)", method);
        Assert.True(method.IndexOf("if (!verified ||", StringComparison.Ordinal) < method.IndexOf("session.Insert(", StringComparison.Ordinal));
        Assert.Contains("SaveRecovery(text,", method);
        Assert.Contains("InsertionUnconfirmed: true", method);
    }

    [Fact]
    public void VerificationChecksSameFieldTextAndBothRangeEndpoints()
    {
        string source = Source("CommandSelection.cs");
        Assert.Contains("Native.GetForegroundWindow() != window", source);
        Assert.Contains("snapshot.Element.SetFocus()", source);
        Assert.Contains("focused.GetRuntimeId().SequenceEqual(snapshot.RuntimeId)", source);
        Assert.Contains("if (knownWritable || editControl) return;", source);
        Assert.Contains("current.RuntimeId.SequenceEqual(original.RuntimeId)", source);
        Assert.Contains("current.Text == original.Text", source);
        Assert.Contains("TextPatternRangeEndpoint.Start, original.Range, TextPatternRangeEndpoint.Start", source);
        Assert.Contains("TextPatternRangeEndpoint.End, original.Range, TextPatternRangeEndpoint.End", source);
    }

    [Fact]
    public void ClipboardFallbackIsExplicitAndUsesTheCurrentCandidate()
    {
        string source = Source("CommandPreviewWindow.xaml.cs");
        Assert.Contains("private void CopyResult(", source);
        Assert.Contains("Clipboard.SetText(result)", source);
        Assert.Contains("InsertionGuard.HasUnsafeCharacters(result)", source);
        string xaml = Source("CommandPreviewWindow.xaml");
        Assert.Contains("Click=\"CopyResult\"", xaml);
        Assert.Contains("clipboard history", xaml);
    }

    [Fact]
    public void RecoveryUsesThePreviewCandidateAndUncertainInsertionIsNotCountedAsSuccess()
    {
        string source = Source("MainWindow.xaml.cs");
        Assert.Contains("preview.CurrentResult", source);
        Assert.Contains("SaveRecovery(reviewed.RecoveryText ?? output", source);
        Assert.Contains("if (reviewed.InsertionUnconfirmed)", source);
    }
}
