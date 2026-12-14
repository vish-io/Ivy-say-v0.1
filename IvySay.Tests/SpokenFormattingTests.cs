using IvySay;
using Xunit;

public class SpokenFormattingTests
{
    [Theory]
    [InlineData("Hello, comma, world question mark", "Hello, world?")]
    [InlineData("Hello, new line, world", "Hello\nworld")]
    [InlineData("Hello, new paragraph, world", "Hello\n\nworld")]
    [InlineData("new line", "\n")]
    [InlineData("one, buy milk, two, buy eggs", "1. buy milk\n2. buy eggs")]
    [InlineData("numbered list one buy milk two buy eggs three call mom", "1. buy milk\n2. buy eggs\n3. call mom")]
    [InlineData("hello, em dash, world ellipsis", "hello— world…")]
    [InlineData("open quote hello close quote", "\"hello\"")]
    public void AppliesExplicitControls(string input, string expected)
    {
        var result = SpokenFormatting.Apply(input);
        Assert.True(result.Applied);
        Assert.Equal(expected.Replace("\n", Environment.NewLine), result.Text);
    }

    [Theory]
    [InlineData("the new line of code")]
    [InlineData("the Victorian period")]
    [InlineData("one day we saw two people")]
    [InlineData("please quote the report")]
    public void PreservesOrdinaryProse(string input)
    {
        var result = SpokenFormatting.Apply(input);
        Assert.False(result.Applied);
        Assert.Equal(input, result.Text);
    }

    [Fact]
    public void PreservesDigitsInExplicitListItems()
    {
        var result = SpokenFormatting.Apply("numbered list one buy 2 apples two buy 3 pears");
        Assert.Equal("1. buy 2 apples\n2. buy 3 pears".Replace("\n", Environment.NewLine), result.Text);
    }

    [Fact]
    public void ChecksEveryExplicitRetraction()
    {
        const string text = "Buy old green shoes. Scratch that. Buy red leather boots. Scratch that. Buy blue hats.";
        Assert.True(RetractionGuard.Compare(text, "Buy red leather boots and blue hats.").NeedsReview);
    }

    [Fact]
    public void DoesNotGuessAWholeSentenceFromIMean()
    {
        Assert.False(RetractionGuard.Find("Send it to Alice, I mean Bob.").Found);
        Assert.True(RetractionGuard.HasCorrectionCue("Send it to Alice, I mean Bob."));
    }
}
