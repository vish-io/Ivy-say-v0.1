using IvySay;
using Xunit;

public class AccessibleRuntimeIdentityTests
{
    [Fact]
    public void ChosenIdDisambiguatesSameNamedControlsWithoutAcceptingReplacements()
    {
        int[] chosen = { 42, 100, 2 };
        var controls = new[] { new[] { 42, 100, 1 }, new[] { 42, 100, 2 }, new[] { 42, 100, 3 } };
        Assert.Equal(new[] { 1 }, controls.Select((id, index) => (id, index)).Where(x => AccessibleRuntimeIdentity.Matches(chosen, x.id)).Select(x => x.index));
        Assert.False(AccessibleRuntimeIdentity.Matches(chosen, new[] { 42, 100, 4 }));
        Assert.False(AccessibleRuntimeIdentity.Matches(chosen, Array.Empty<int>()));
        Assert.False(AccessibleRuntimeIdentity.Matches(Array.Empty<int>(), Array.Empty<int>()));
        Assert.False(AccessibleRuntimeIdentity.Matches(chosen, null));
    }
    [Theory]
    [InlineData("press the Yes button", "press the letter y, letter e, letter s button")]
    [InlineData("type confirm", "type letter c, letter o, letter n, letter f, letter i, letter r, letter m")]
    [InlineData("press confirmation", "press confirmation")]
    public void PromptSpellsApprovalWordsButKeepsOtherContent(string label, string expected)
    {
        Assert.Equal(expected, ActionVoiceConfirmation.SafePromptLabel(label));
        Assert.False(ActionVoiceConfirmation.Approves(ActionVoiceConfirmation.SafePromptLabel(label)));
    }
}
