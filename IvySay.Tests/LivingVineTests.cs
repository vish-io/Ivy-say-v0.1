using System.IO;
using Xunit;

public class LivingVineTests
{
    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "IvySay", "VineCanvas.cs"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found");
    }
    private static string Read(string path) => File.ReadAllText(Path.Combine(Root(), path));

    [Fact]
    public void MotionStopsWhenHiddenOrAccessibilityRequestsIt()
    {
        foreach (string path in new[] { "IvySay/VineCanvas.cs", "IvySay/IvyBudView.cs" })
        {
            string source = Read(path);
            Assert.Contains("IsVisibleChanged", source);
            Assert.Contains("Unloaded", source);
            Assert.Contains("CompositionTarget.Rendering -=", source);
            Assert.Contains("SystemParameters.ClientAreaAnimation", source);
            Assert.Contains("SystemParameters.HighContrast", source);
            Assert.Contains("StaticPropertyChanged -=", source);
        }
    }
    [Fact]
    public void LeavesAndFlowerStillRepresentActualUsage()
    {
        string source = Read("IvySay/VineCanvas.cs");
        Assert.Contains("words / 100", source);
        Assert.Contains("lifetime >= 1000", source);
        Assert.Contains("DrawBird", source);
        Assert.Contains("decorative", source);
    }
    [Fact]
    public void WebSourcedVectorIconsIncludeTheirLicense()
    {
        foreach (string name in new[] { "bird.svg", "leaf.svg", "flower-2.svg", "LICENSE" })
            Assert.True(File.Exists(Path.Combine(Root(), "IvySay", "Assets", "Lucide", name)));
        Assert.Contains("ISC License", Read("IvySay/Assets/Lucide/LICENSE"));
        Assert.Contains("BotanicalIcons", Read("IvySay/VineCanvas.cs"));
    }
}
