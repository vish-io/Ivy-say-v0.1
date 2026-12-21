using IvySay;
using Xunit;

namespace IvySay.Tests;

public class TextDirectionTests
{
    [Theory]
    [InlineData("Hello", false)]
    [InlineData("kal meeting hai", false)]
    [InlineData("مرحبا", true)]
    [InlineData("שלום", true)]
    [InlineData("اردو", true)]
    [InlineData("123", false)]
    [InlineData("", false)]
    [InlineData("  مرحبا", true)]
    public void FirstStrongLetterChoosesTheParagraphDirection(string text, bool rtl) =>
        Assert.Equal(rtl, TextDirection.IsRightToLeft(text));

    [Fact]
    public void BidiControlCharactersRemainUnsafeEvenWhenTheTextIsRtl()
    {
        Assert.True(TextDirection.IsRightToLeft("مرحبا"));
        Assert.False(InsertionGuard.HasUnsafeCharacters("مرحبا"));
        Assert.True(InsertionGuard.HasUnsafeCharacters("مرحبا\u202E"));
        Assert.True(InsertionGuard.HasUnsafeCharacters("\u2066مرحبا\u2069"));
    }
}
