using System.IO;
using Xunit;

public class LivingVineTests
{
    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "IvySay", "GardenBreeze.cs"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found");
    }
    private static string Read(string path) => File.ReadAllText(Path.Combine(Root(), path));

    [Fact]
    public void MotionStopsWhenHiddenOrAccessibilityRequestsIt()
    {
        foreach (string path in new[] { "IvySay/GardenBreeze.cs", "IvySay/IvyBudView.cs" })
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
    public void GardenIsDecorativeAndHasNoOldPlantOrAnimalCard()
    {
        string markup = Read("IvySay/GardenWindow.xaml");
        string garden = markup.Substring(markup.IndexOf("<Grid x:Name=\"PageGarden\""), markup.IndexOf("<!-- ============ History") - markup.IndexOf("<Grid x:Name=\"PageGarden\""));
        Assert.Contains("GardenBreeze", garden);
        Assert.Contains("GardenProgress", garden);
        Assert.DoesNotContain("garden-scene.png", garden);
        Assert.DoesNotContain("DrawLine(Trellis", Read("IvySay/GardenBreeze.cs"));
        Assert.DoesNotContain("VineCanvas", garden);
        Assert.DoesNotContain("SaveVineImage", garden);
        Assert.DoesNotContain("<Button", garden);
        foreach (string asset in new[] { "blossom.png", "sprig.png", "petals.png", "foliage.png", "wisteria.png", "butterfly.png" })
            Assert.True(File.Exists(Path.Combine(Root(), "IvySay", "Assets", "Garden", asset)));
    }
}
