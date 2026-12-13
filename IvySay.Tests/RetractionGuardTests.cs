using IvySay;
using Xunit;

namespace IvySay.Tests;

/// <summary>
/// The dictation that prompted this: "I selected the Groq API for brain and reasoning and other
/// things. No, delete all that. I then selected the Groq API for reasoning and the Groq API for
/// that." A formatter that ignores the retraction returns the first sentence, and every other
/// check passes because the words are the user's own. These pin the interpretation and the veto.
/// </summary>
public class RetractionGuardTests
{
    private const string Said =
        "I selected the Groq API for brain and reasoning and other things. No, delete all that. " +
        "I then selected the Groq API for reasoning and the Groq API for that.";

    [Fact]
    public void TheRevokedSentenceIsIdentified()
    {
        var found = RetractionGuard.Find(Said);
        Assert.True(found.Found);
        Assert.Equal("I selected the Groq API for brain and reasoning and other things", found.Revoked.TrimEnd('.'));
    }

    [Fact]
    public void OutputThatKeepsTheRevokedSentenceIsHeld()
    {
        // What "it didn't work" looks like: the retraction is ignored and everything is kept.
        var check = RetractionGuard.Compare(Said, Said);
        Assert.True(check.NeedsReview);
        Assert.Contains("still appears", check.Explanation);
    }

    [Fact]
    public void OutputThatHonoursTheRetractionIsAllowed()
    {
        var check = RetractionGuard.Compare(Said,
            "I then selected the Groq API for reasoning and the Groq API for that.");
        Assert.False(check.NeedsReview);
    }

    [Fact]
    public void TheCorrectedSentenceMayReuseTheSameWords()
    {
        // The corrected sentence repeats "Groq API", "reasoning" and "selected". Reuse alone must
        // not be treated as the revoked sentence surviving, or every correction is held.
        var check = RetractionGuard.Compare(Said,
            "I selected the Groq API for reasoning and the Groq API for that.");
        Assert.False(check.NeedsReview);
    }

    [Fact]
    public void EveryCommonWayOfSayingDeleteThatIsUnderstood()
    {
        foreach (var marker in new[] { "No, delete all that.", "Delete that.", "Scratch that.", "Forget that.",
                                       "No wait, remove it.", "Never mind.", "Ignore that.", "Cancel that." })
        {
            var found = RetractionGuard.Find($"Send the draft to the client on Friday. {marker} Send the final version on Monday.");
            Assert.True(found.Found, marker);
            Assert.Contains("draft", found.Revoked);
        }
    }

    [Fact]
    public void AnAnswerRatherThanACorrectionIsNotARetraction()
    {
        // "She said no" and "there is no meeting" are content, not instructions to delete.
        Assert.False(RetractionGuard.Find("She said no and left the room.").Found);
        Assert.False(RetractionGuard.Find("There is no meeting on Friday.").Found);
        Assert.False(RetractionGuard.Find("I will not attend.").Found);
    }

    [Fact]
    public void NoRetractionMeansNoOpinion()
    {
        var check = RetractionGuard.Compare("Send the report tomorrow.", "Send the report tomorrow.");
        Assert.False(check.NeedsReview);
        Assert.False(RetractionGuard.Compare(null, "anything").NeedsReview);
    }
}
