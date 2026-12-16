using IvySay;
using Xunit;

public class ActionTypeThenEnterTests
{
    [Theory]
    [InlineData("type hello into title then press enter", "type hello into title")]
    [InlineData("type hello into title and then hit the return key.", "type hello into title")]
    public void OnlyExplicitTwoStepSuffixIsSplit(string request, string expected) => Assert.Equal(expected, ActionTypeThenEnter.TypingPart(request));

    [Theory]
    [InlineData("type hello into title")]
    [InlineData("type hello into title then submit")]
    [InlineData("type hello into title then do not press enter")]
    [InlineData("type hello into title then click send then press enter")]
    [InlineData("type \"hello then press enter\" into title")]
    [InlineData("type hello into title and press enter")]
    public void AmbiguousOrOtherSequencesAreNotSplit(string request) => Assert.Null(ActionTypeThenEnter.TypingPart(request));
}
