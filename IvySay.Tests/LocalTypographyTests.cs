using IvySay;
using Xunit;

namespace IvySay.Tests;

public class LocalTypographyTests
{
    [Fact]
    public void RemovesSpacesBeforePunctuationAndRepeatedSpaces()
    {
        Assert.Equal("Hello, world.", LocalTypography.Apply("Hello ,  world ."));
        Assert.Equal("One two three!", LocalTypography.Apply("One  two\tthree!"));
    }

    [Fact]
    public void PreservesWordsPunctuationAndEllipsis()
    {
        Assert.Equal("Wait...", LocalTypography.Apply("Wait..."));
        Assert.Equal("It is fine.", LocalTypography.Apply("It is fine."));
    }

    [Fact]
    public void CollapsesExcessBlankLines()
    {
        string text = "one" + Environment.NewLine + Environment.NewLine + Environment.NewLine + Environment.NewLine + "two";
        Assert.Equal("one" + Environment.NewLine + Environment.NewLine + "two", LocalTypography.Apply(text));
    }

    [Fact]
    public void LeavesUrlsEmailsPathsAndCodeAlone()
    {
        Assert.Equal("https://example.test/a  b", LocalTypography.Apply("https://example.test/a  b"));
        Assert.Equal("hello@example.test", LocalTypography.Apply("hello@example.test"));
        Assert.Equal(@"C:\Program Files\Ivy  Say", LocalTypography.Apply(@"C:\Program Files\Ivy  Say"));
        Assert.Equal("  indented   code", LocalTypography.Apply("  indented   code"));
        Assert.Equal("var x = a  +  b;", LocalTypography.Apply("var x = a  +  b;"));
    }

    [Fact]
    public void PreservesLeadingIndentation()
    {
        Assert.Equal(" one  two", LocalTypography.Apply(" one  two"));
    }

    [Fact]
    public void IsIdempotent()
    {
        string once = LocalTypography.Apply("Hello ,  world.\n\n\n\nNext  line .");
        Assert.Equal(once, LocalTypography.Apply(once));
    }

    [Fact]
    public void NullEmptyAndOversizeInputsAreUnchanged()
    {
        Assert.Equal("", LocalTypography.Apply(null));
        Assert.Equal("", LocalTypography.Apply(""));
        string oversized = new string('a', LocalTypography.MaxCharacters + 1);
        Assert.Equal(oversized, LocalTypography.Apply(oversized));
    }
}
