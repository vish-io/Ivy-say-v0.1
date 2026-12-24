using IvySay;
using Xunit;

namespace IvySay.Tests;

public class FormattingFidelityTests
{
    private const string Retracted =
        "I selected the Groq API for brain and reasoning and other things. No, delete all that. " +
        "I then selected the Groq API for reasoning and the Groq API for that.";

    [Fact]
    public void ADroppedNegationIsHeldForReview()
    {
        var issue = FormattingFidelity.Review(
            "please do not send the file to the client",
            "Please send the file to the client.",
            "clean");
        Assert.NotNull(issue);
        Assert.Contains("meaning", issue!.Explanation);
        Assert.Equal("please do not send the file to the client", issue.Draft);
    }

    [Fact]
    public void AKeptRevokedSentenceIsHeldForReview()
    {
        var issue = FormattingFidelity.Review(Retracted, Retracted, "clean");
        Assert.NotNull(issue);
        Assert.Contains("still appears", issue!.Explanation);
    }

    [Fact]
    public void CleanModeThatDropsMostWordsIsHeldForReview()
    {
        var issue = FormattingFidelity.Review(
            "send the quarterly report to Alice on Friday",
            "Send it.",
            "clean");
        Assert.NotNull(issue);
        Assert.Contains("dropped too many", issue!.Explanation);
    }

    [Fact]
    public void ConciseAndStructuredMayRewriteWithoutTheLexicalCheck()
    {
        Assert.Null(FormattingFidelity.Review(
            "send the quarterly report to Alice on Friday",
            "Send Alice the report Friday.",
            "concise"));
        Assert.Null(FormattingFidelity.Review(
            "send the quarterly report to Alice on Friday",
            "- Send the report to Alice on Friday.",
            "structured"));
    }

    [Fact]
    public void ExactSnippetsAndDirectStreamingAreNotChecked()
    {
        Assert.Null(FormattingFidelity.Review("a", "b", "clean", exact: true));
        Assert.Null(FormattingFidelity.Review("a", "b", "clean", direct: true));
    }

    [Fact]
    public void OrdinaryPunctuationCleanupIsNotHeld()
    {
        Assert.Null(FormattingFidelity.Review(
            "send the report to alice on friday",
            "Send the report to Alice on Friday.",
            "clean"));
    }

    [Fact]
    public void VeryShortCleanCleanupIsNotHeldByTheLexicalRatio()
    {
        Assert.Null(FormattingFidelity.Review("dont go", "Do not go.", "clean"));
    }

    [Fact]
    public void EmptyOrIdenticalTextIsNotHeld()
    {
        Assert.Null(FormattingFidelity.Review(null, "anything", "clean"));
        Assert.Null(FormattingFidelity.Review("same", "same", "clean"));
    }
}
