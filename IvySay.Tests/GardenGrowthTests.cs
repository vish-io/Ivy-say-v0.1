using IvySay;
using Xunit;

public class GardenGrowthTests
{
    [Fact]
    public void ThresholdsUnlockOneAtATimeAndHaveANextMilestone()
    {
        var milestones = GardenGrowth.Milestones;
        Assert.True(milestones.Length >= 12);
        Assert.Equal(0, GardenGrowth.Unlocked(0));
        Assert.Equal(0, GardenGrowth.Progress(0));
        Assert.Equal(.5, GardenGrowth.Progress(85), 6);
        for (int i = 0; i < milestones.Length; i++)
        {
            long at = milestones[i].Words;
            Assert.True(at > 0 && (i == 0 || at > milestones[i - 1].Words));
            Assert.Equal(i, GardenGrowth.Unlocked(at - 1));
            Assert.Equal(i + 1, GardenGrowth.Unlocked(at));
            Assert.Equal(at, GardenGrowth.Next(at - 1)?.Words);
            Assert.InRange(milestones[i].X, 0, 1);
            Assert.InRange(milestones[i].Y, 0, 1);
        }
        Assert.Equal(1, GardenGrowth.Progress(long.MaxValue));
        Assert.Null(GardenGrowth.Next(long.MaxValue));
        Assert.Equal(milestones.Length, GardenGrowth.Unlocked(long.MaxValue));
        Assert.Equal(0, GardenGrowth.Unlocked(-1));
    }

    [Fact]
    public void GrowthUsesSlowerMilestonesAndAddsMorePlants()
    {
        Assert.Equal(170, GardenGrowth.Milestones[0].Words);
        Assert.Equal(425, GardenGrowth.Milestones[1].Words);
        Assert.Equal(700, GardenGrowth.Milestones[2].Words);
        Assert.Equal(GardenKind.Flower, GardenGrowth.Milestones[2].Kind);
        Assert.True(GardenGrowth.Milestones.Length > 20);
        Assert.Equal(1, GardenGrowth.Unlocked(170));
        Assert.Equal(2, GardenGrowth.Unlocked(699));
        Assert.Equal(3, GardenGrowth.Unlocked(700));
    }

    [Fact]
    public void InsectsArriveEvery250WordsWithBoundedRendering()
    {
        Assert.Equal(0, GardenGrowth.InsectCount(-1));
        Assert.Equal(0, GardenGrowth.InsectCount(249));
        Assert.Equal(1, GardenGrowth.InsectCount(250));
        Assert.Equal(2, GardenGrowth.InsectCount(500));
        Assert.Equal(long.MaxValue / 250, GardenGrowth.InsectCount(long.MaxValue));
        Assert.Equal(GardenGrowth.MaxVisibleInsects, GardenGrowth.VisibleInsectCount(long.MaxValue));
        Assert.Equal(1, GardenGrowth.FirstVisibleInsect((GardenGrowth.MaxVisibleInsects + 1L) * 250));
    }

    [Fact]
    public void MotionCurvesAreBoundedAndStaggered()
    {
        Assert.Equal(0, GardenMotion.Reveal(-1, 0));
        Assert.Equal(0, GardenMotion.Reveal(.1, 1));
        Assert.Equal(1, GardenMotion.Reveal(10, 3));
        Assert.InRange(GardenMotion.Reveal(.5, 0), 0, 1);
        Assert.True(GardenMotion.Reveal(.5, 0) > GardenMotion.Reveal(.5, 1));
        Assert.Equal(0, GardenMotion.ParticleOpacity(0));
        Assert.Equal(0, GardenMotion.ParticleOpacity(1));
        Assert.Equal(1, GardenMotion.ParticleOpacity(.5));
    }

    [Fact]
    public void GardenIncludesPlantsAndButterflies()
    {
        var kinds = GardenGrowth.Milestones.Select(x => x.Kind).ToHashSet();
        Assert.Contains(GardenKind.Vine, kinds);
        Assert.Contains(GardenKind.Flower, kinds);
        Assert.Contains(GardenKind.Sprig, kinds);
        Assert.Contains(GardenKind.Butterfly, kinds);
        Assert.Contains(GardenKind.Wisteria, kinds);
    }
}
