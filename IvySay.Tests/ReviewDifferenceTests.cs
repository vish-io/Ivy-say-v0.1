using IvySay;
using Xunit;
public class ReviewDifferenceTests
{
    [Theory]
    [InlineData("Monday", "Friday", "Monday", "Friday")]
    [InlineData("Hello world", "Hello world", "", "")]
    [InlineData("abc", "abXYc", "abc", "abXYc")]
    [InlineData("hello", "", "hello", "")]
    public void ChangeSummaryIsTextualNotSemantic(string before, string after, string removed, string added)
    {
        Assert.Equal((removed, added), ReviewDifference.Compare(before, after));
    }
}
