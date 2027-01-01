using Xunit;

namespace IvySay.Tests;

public class UndoBehaviorTests
{
    [Fact]
    public void RemoveIsTheDefaultAndUnknownValuesNormalizeToIt()
    {
        Assert.Equal(UndoBehaviors.Remove, new Preferences().UndoBehavior);
        Assert.Equal(UndoBehaviors.Remove, Preferences.ParseExisting("{}").UndoBehavior);
        Assert.Equal(UndoBehaviors.Remove, Preferences.ParseExisting("""{"UndoBehavior":"Bogus"}""").UndoBehavior);
        Assert.False(UndoBehaviors.RestoresOriginal(null));
        Assert.False(UndoBehaviors.RestoresOriginal("Bogus"));
    }

    [Fact]
    public void RestoreOriginalRoundTripsThroughPreferences()
    {
        var preferences = Preferences.ParseExisting("""{"UndoBehavior":"RestoreOriginal"}""");
        Assert.Equal(UndoBehaviors.RestoreOriginal, preferences.UndoBehavior);
        Assert.True(UndoBehaviors.RestoresOriginal(preferences.UndoBehavior));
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
    public void AfailedRouteStillCreditsARemovalProvenByTheCaret()
    {
        string source = RepositoryFile("IvySay", "MainWindow.xaml.cs");
        int start = source.IndexOf("async Task FailSafelyAsync", StringComparison.Ordinal);
        Assert.True(start >= 0);
        int end = source.IndexOf("if (restoreOriginal && InsertionGuard", start, StringComparison.Ordinal);
        Assert.True(end > start);
        string failSafely = source[start..end];
        // The old failure path went straight from a failed route to a red "Nothing undone",
        // even when the caret already read exactly the pre-insertion text.
        Assert.Contains("UndoTextEdit.RemovedExactly(expected, atCaret)", failSafely);
        Assert.Contains("await FinishAsync();", failSafely);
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
