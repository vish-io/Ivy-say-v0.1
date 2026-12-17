using IvySay;
using Xunit;

public class HandsFreeTypingStatusTests
{
    [Theory]
    [InlineData(0, "App changed")]
    [InlineData(1, "Box unavailable")]
    [InlineData(2, "Capture failed")]
    [InlineData(3, "Google unavailable")]
    [InlineData(4, "Check the field")]
    public void FailureIdentifiesStageWithoutInventingAnOutcome(int stageNumber, string title)
    {
        var stage = (HandsFreeTypingStatus.Stage)stageNumber;
        var failure = HandsFreeTypingStatus.Failure(stage);
        Assert.Equal(title, failure.Title);
        if (stage == HandsFreeTypingStatus.Stage.Input) Assert.Contains("may have been inserted", failure.Detail);
    }
}
