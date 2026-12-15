using IvySay;
using Xunit;

namespace IvySay.Tests;
public class IvyExpressionsTests
{
    [Fact] public void CatalogueHasAtLeastFiftyDistinctPerformancesAcrossDifferentActs()
    {
        Assert.True(IvyExpressions.All.Count >= 50);
        Assert.Equal(IvyExpressions.All.Count, IvyExpressions.All.Select(x => x.Name).Distinct().Count());
        Assert.Equal(IvyExpressions.All.Count, IvyExpressions.All.Select(x => (x.Act, x.Variation)).Distinct().Count());
        Assert.Equal(7, IvyExpressions.All.Select(x => x.Act).Distinct().Count());
    }
    [Fact] public void SurpriseEnlargesAndSeparatesBothEyesAndOpensMouth()
    {
        var start = IvyExpressions.SurpriseAt(0);
        var middle = IvyExpressions.SurpriseAt(0.5);
        var end = IvyExpressions.SurpriseAt(1);
        Assert.True(end.EyeRadius > middle.EyeRadius && middle.EyeRadius > start.EyeRadius);
        Assert.True(end.EyeHalfSpacing > middle.EyeHalfSpacing && middle.EyeHalfSpacing > start.EyeHalfSpacing);
        Assert.True(end.MouthWidth > start.MouthWidth && end.MouthHeight > start.MouthHeight);
        Assert.True(end.EyeHalfSpacing > end.EyeRadius); // Eyes stay separate.
        Assert.Equal(end, IvyExpressions.SurpriseAt(5));
    }
    [Fact] public void CompactWindowShrinksWithoutChangingVisibleCapsule()
    {
        Assert.Equal(48, IslandGeometry.CollapsedWidth);
        Assert.Equal(88, IslandGeometry.ContainerWidth(false));
        Assert.Equal(480, IslandGeometry.ContainerWidth(true));
        Assert.Equal(20, IslandGeometry.LocalLeft(IslandGeometry.LeftFor(48), IslandGeometry.ContainerWidth(false)), 3);
    }
    [Fact] public void VisibleAnchorCanReachAllFourEdgesAndSecondaryMonitors()
    {
        Assert.Equal((24d, 44d), IslandGeometry.ClampVisibleAnchor(-100, -100, 0, 0, 1920, 1080));
        Assert.Equal((1896d, 1080d), IslandGeometry.ClampVisibleAnchor(5000, 5000, 0, 0, 1920, 1080));
        Assert.Equal((-1896d, 300d), IslandGeometry.ClampVisibleAnchor(-1900, 300, -1920, 0, 0, 1080));
        Assert.Equal((500d, 500d), IslandGeometry.ClampVisibleAnchor(500, 500, 0, 0, 1920, 1080));
    }
}
