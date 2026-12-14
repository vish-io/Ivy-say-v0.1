using IvySay;
using Xunit;

namespace IvySay.Tests;

/// <summary>
/// One word count for the Garden, Settings and the statistics file. If these disagree, a day can
/// read 412 words in one place and 409 in another, which looks like a bug in the dictation.
/// </summary>
public class WordCountTests
{
    [Fact]
    public void CountsWordsTheWayAPersonWould()
    {
        Assert.Equal(0, WordCount.Count(""));
        Assert.Equal(0, WordCount.Count("   "));
        Assert.Equal(1, WordCount.Count("Hello"));
        Assert.Equal(3, WordCount.Count("Hello, there. Friend!"));
        // An apostrophe or hyphen inside a word keeps it one word.
        Assert.Equal(2, WordCount.Count("don't re-enter"));
        Assert.Equal(2, WordCount.Count("Ayushmann’s Zerodha"));
        // Digits and non-Latin scripts are words too: the app dictates Hindi and Punjabi.
        Assert.Equal(3, WordCount.Count("2 minutes में"));
    }

    [Fact]
    public void SpokenTimeIsCoarseOnPurpose()
    {
        // The Garden is an impression of effort, not a stopwatch: a card must not flicker
        // between 2:59 and 3:00.
        Assert.Equal("0 min spoken", WordCount.Spoken(TimeSpan.Zero));
        Assert.Equal("1 sec spoken", WordCount.Spoken(TimeSpan.FromMilliseconds(400)));
        Assert.Equal("40 sec spoken", WordCount.Spoken(TimeSpan.FromSeconds(40)));
        Assert.Equal("1 min spoken", WordCount.Spoken(TimeSpan.FromSeconds(75)));
        Assert.Equal("3 min spoken", WordCount.Spoken(TimeSpan.FromMinutes(3.2)));
    }

    [Fact]
    public void NumbersKeepThousandsSeparators()
    {
        Assert.Equal("1,240", WordCount.Number(1240));
        Assert.Equal("0", WordCount.Number(0));
    }
}
