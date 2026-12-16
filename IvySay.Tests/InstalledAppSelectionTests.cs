using IvySay;
using Xunit;

public class InstalledAppSelectionTests
{
    [Fact] public void SelectsLocallyDiscoveredNamesWithoutInventingPaths()
    {
        var items = new[] { new InstalledAppSelection.Candidate("Visual Studio Code", "shell-id-1"), new InstalledAppSelection.Candidate("Calculator", "shell-id-2") };
        Assert.Equal(items[0], InstalledAppSelection.Select("VS Code", items));
        Assert.Null(InstalledAppSelection.Select("no such app", items));
    }
    [Fact] public void AmbiguousNamesAndInvalidIdentifiersAreNotChosen()
    {
        var items = new[] { new InstalledAppSelection.Candidate("VS Code", "id1"), new InstalledAppSelection.Candidate("VS Code", "id2") };
        Assert.Null(InstalledAppSelection.Select("VS Code", items));
        Assert.Null(InstalledAppSelection.Select("Editor", new[] { new InstalledAppSelection.Candidate("Editor", "bad\nidentity") }));
    }
    [Fact] public void ExactNameWinsOverOtherWordPrefixMatches()
    {
        var exact = new InstalledAppSelection.Candidate("Editor", "id1");
        var other = new InstalledAppSelection.Candidate("Editor Preview", "id2");
        Assert.Equal(exact, InstalledAppSelection.Select("Editor", new[] { exact, other }));
    }
}

public class InstalledAppRequestTests
{
    [Fact] public void ChoosesOnlyOneLocallyNamedAppFromTheRequest()
    {
        var items = new[] { new InstalledAppSelection.Candidate("Visual Studio Code", "id-a"), new InstalledAppSelection.Candidate("Calculator", "id-b") };
        Assert.Equal(items[0], InstalledAppSelection.SelectFromRequest("open VS Code", items));
        Assert.Equal(items[1], InstalledAppSelection.SelectFromRequest("open Calculator", items));
        Assert.Null(InstalledAppSelection.SelectFromRequest("open VS Code and Calculator", items));
        Assert.Null(InstalledAppSelection.SelectFromRequest("find nothing", items));
    }
}
