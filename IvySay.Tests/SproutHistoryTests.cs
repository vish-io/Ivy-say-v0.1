using IvySay;
using Xunit;

namespace IvySay.Tests;

/// <summary>
/// Lifetime words and the streak. The rules that matter: a total never goes down, a gap of more
/// than a day restarts the streak rather than resuming it, and a corrupt or missing file reads as
/// zero instead of throwing into a dictation.
/// </summary>
public class SproutHistoryTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "ivy-sprout-" + Guid.NewGuid().ToString("N"));
    private readonly SproutHistory history;
    private static readonly DateTime Day = new(2026, 11, 19, 9, 0, 0);

    public SproutHistoryTests()
    {
        Directory.CreateDirectory(folder);
        history = new SproutHistory(Path.Combine(folder, "sprouts.json"));
    }
    public void Dispose() { try { Directory.Delete(folder, true); } catch (IOException) { } }

    [Fact]
    public void NothingWrittenReadsAsZero()
    {
        Assert.Equal((0L, 0), history.Read(Day));
    }

    [Fact]
    public void WordsAccumulateAndTheStreakCountsDays()
    {
        history.Record(120, Day);
        history.Record(80, Day.AddHours(3));
        Assert.Equal(200L, history.Read(Day).Words);
        // Twice in one day is still one day of the streak.
        Assert.Equal(1, history.Read(Day).Streak);

        history.Record(50, Day.AddDays(1));
        Assert.Equal((250L, 2), history.Read(Day.AddDays(1)));
    }

    [Fact]
    public void ASkippedDayRestartsTheStreak()
    {
        history.Record(10, Day);
        history.Record(10, Day.AddDays(1));
        Assert.Equal(2, history.Read(Day.AddDays(1)).Streak);
        // Two days later: the run is broken, and the total is untouched.
        history.Record(10, Day.AddDays(3));
        Assert.Equal((30L, 1), history.Read(Day.AddDays(3)));
    }

    [Fact]
    public void AStreakThatStoppedYesterdayIsNotStillRunning()
    {
        history.Record(10, Day);
        // Read a week later without dictating: the stored 1 must not be reported as current.
        Assert.Equal(0, history.Read(Day.AddDays(7)).Streak);
        // Yesterday's still counts.
        Assert.Equal(1, history.Read(Day.AddDays(1)).Streak);
    }

    [Fact]
    public void ZeroWordsRecordNothing()
    {
        history.Record(0, Day);
        history.Record(-5, Day);
        Assert.Equal((0L, 0), history.Read(Day));
    }

    [Fact]
    public void ACorruptFileReadsAsZeroRatherThanThrowing()
    {
        File.WriteAllText(Path.Combine(folder, "sprouts.json"), "{ this is not json");
        Assert.Equal((0L, 0), history.Read(Day));
        // Recording still works: a bad file must not stop the next dictation counting.
        history.Record(5, Day);
        Assert.Equal(5L, history.Read(Day).Words);
    }
}
