using Xunit;

namespace IvySay.Tests;

/// <summary>
/// The first run is one page and one action. These tests keep a future refactor from quietly
/// putting the key, the shortcut test and the first dictation back behind separate steps: the
/// shortcut press has to start the real practice recording, not move a counter.
/// </summary>
public class OneStepFirstRunTests
{
    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "IvySay", "GardenWindow.xaml"))) directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found");
    }

    private static string Read(string relative) => File.ReadAllText(Path.Combine(RepoRoot(), relative));

    [Fact]
    public void TheKeyAndTheFirstSentenceLiveOnTheSamePage()
    {
        string markup = Read("IvySay/GardenWindow.xaml");
        Assert.Contains("x:Name=\"OnboardingKey\"", markup);
        Assert.Contains("x:Name=\"OnboardingSaveKey\"", markup);
        Assert.Contains("x:Name=\"OnboardingPractice\"", markup);
        Assert.Contains("x:Name=\"OnboardingFinish\"", markup);
        Assert.DoesNotContain("Step 1 of 3", markup);
        Assert.DoesNotContain("Step 2 of 3", markup);
        Assert.DoesNotContain("No recording will start", markup);
    }

    [Fact]
    public void TheShortcutTestIsARealDictationNotAStepCounter()
    {
        string garden = Read("IvySay/GardenWindow.xaml.cs");
        Assert.Contains("AwaitingPractice", garden);
        Assert.Contains("RequestPracticeDictation", garden);
        Assert.DoesNotContain("onboardingStep", garden);
        Assert.DoesNotContain("AwaitingShortcutTest", garden);
        Assert.Contains("PracticeTarget => onboarding ? OnboardingPractice : PracticeText", garden);

        string host = Read("IvySay/MainWindow.xaml.cs");
        Assert.Contains("AwaitingPractice", host);
        Assert.Contains("onboardingGarden.RequestPracticeDictation()", host);
        Assert.DoesNotContain("ShortcutTested", host);
    }

    [Fact]
    public void FinishingTheOneStepReturnsToTheNormalHome()
    {
        string garden = Read("IvySay/GardenWindow.xaml.cs");
        Assert.Contains("FirstRunSession.Complete()", garden);
        int finish = garden.IndexOf("private void FinishOnboarding", StringComparison.Ordinal);
        Assert.True(finish >= 0);
        string body = garden[finish..garden.IndexOf("public GardenWindow()", finish, StringComparison.Ordinal)];
        Assert.Contains("onboarding = false;", body);
        Assert.Contains("OnboardingCompleted?.Invoke", body);
    }
}
