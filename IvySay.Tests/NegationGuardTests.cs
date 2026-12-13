using IvySay;
using Xunit;

namespace IvySay.Tests;

/// <summary>
/// A formatter that drops a "not" reverses what the user said, and the result reads perfectly.
/// Nothing downstream could catch it, so the guard compares polarity between the text handed to
/// the formatter and the text it returned. It must catch real reversals and must never fire on
/// punctuation, contractions or ordinary cleanup.
/// </summary>
public class NegationGuardTests
{
    [Fact]
    public void ADroppedNegationIsCaught()
    {
        var check = NegationGuard.Compare("please do not send the file to the client", "Please send the file to the client.");
        Assert.True(check.LostNegation);
        Assert.True(check.NeedsReview);
        Assert.Equal(1, check.Said);
        Assert.Equal(0, check.Written);
        Assert.Contains("may have been dropped", check.Explanation);
    }

    [Fact]
    public void ADroppedNotContractionIsCaught()
    {
        var check = NegationGuard.Compare("i can't make it on friday", "I can make it on Friday.");
        Assert.True(check.LostNegation);
    }

    [Fact]
    public void AnAddedNegationIsCaught()
    {
        var check = NegationGuard.Compare("send the report tomorrow", "Do not send the report tomorrow.");
        Assert.True(check.GainedNegation);
        Assert.Contains("may have been added", check.Explanation);
    }

    [Fact]
    public void OrdinaryCleanupIsNotFlagged()
    {
        // Punctuation, capitalisation, filler removal and contraction expansion keep polarity.
        var pairs = new (string Said, string Written)[]
        {
            ("um so we should send it on monday", "So we should send it on Monday."),
            ("i do not think that is right", "I don't think that is right."),
            ("i don't think that is right", "I do not think that is right."),
            ("we never got the invoice and there is nothing to do", "We never got the invoice, and there is nothing to do."),
            ("neither option works, nor will it", "Neither option works, nor will it."),
        };
        foreach (var (said, written) in pairs)
            Assert.False(NegationGuard.Compare(said, written).NeedsReview, $"{said} -> {written}");
    }

    [Fact]
    public void WordsThatMerelyContainNotAreNotNegations()
    {
        // "note", "nothing" is real, "another", "notice", "cannot" is real: the boundary check
        // must not count substrings, or every dictation mentioning a note would be held.
        Assert.Equal(0, NegationGuard.Count("note the another notice notebook"));
        Assert.Equal(1, NegationGuard.Count("cannot do it"));
        Assert.Equal(1, NegationGuard.Count("nothing arrived"));
    }

    [Fact]
    public void SelfCorrectionsThatKeepPolarityAreNotFlagged()
    {
        // The prompt allows collapsing a spoken correction. Polarity is unchanged here.
        var check = NegationGuard.Compare("move it to monday no wait move it to tuesday", "Move it to Tuesday.");
        Assert.False(check.NeedsReview);
    }

    [Fact]
    public void EmptyOrMissingTextIsNotAChange()
    {
        Assert.False(NegationGuard.Compare("", "").NeedsReview);
        Assert.False(NegationGuard.Compare(null, "anything at all.").NeedsReview);
    }
}
