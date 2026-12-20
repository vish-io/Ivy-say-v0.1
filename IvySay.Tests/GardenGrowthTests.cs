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
        Assert.Equal(.5, GardenGrowth.Progress(50), 6);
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
