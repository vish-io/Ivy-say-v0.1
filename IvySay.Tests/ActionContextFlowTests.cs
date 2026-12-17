using Xunit;

public class ActionContextFlowTests
{
    [Fact]
    public void WakeTypingRoutesOnlyToDecisionFieldSelectionAndDirectTyping()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "IvySay", "MainWindow.xaml.cs"))) directory = directory.Parent;
        string source = File.ReadAllText(Path.Combine(directory!.FullName, "IvySay", "MainWindow.xaml.cs"));
        int start = source.IndexOf("private async Task RunAiActionAsync(", StringComparison.Ordinal);
        int end = source.IndexOf("private static bool GenerativeActionsAllowed(", start, StringComparison.Ordinal);
        string route = source[start..end];
        Assert.Contains("DecisionTypingSelection.SelectAsync", route);
        Assert.Contains("AccessibleControlActions.InsertIntoField", route);
        Assert.DoesNotContain("RunVisualAssistanceAsync", route);
        Assert.DoesNotContain("RunTaskbarAppAsync", route);
        Assert.DoesNotContain("ActionPlanner.PlanAsync", route);
        Assert.Contains("IvyHandsFreeTypingEnabled", route);
    }
}
