using IvySay;
using Xunit;

namespace IvySay.Tests;

public class DictationTargetPolicyTests
{
    [Theory]
    [InlineData(true, true, false, false, 0)]
    [InlineData(true, true, false, true, 1)]
    [InlineData(true, false, false, false, 1)]
    [InlineData(true, true, true, false, 2)]
    [InlineData(true, true, null, false, 3)]
    [InlineData(true, true, false, null, 3)]
    [InlineData(false, true, false, false, 4)]
    public void OnlyKnownStableEditableNonSecretTargetsAreAllowed(bool stable, bool enabled, bool? password, bool? readOnly, int expectedValue)
    {
        var expected = (DictationTargetPolicy.Verdict)expectedValue;
        Assert.Equal(expected, DictationTargetPolicy.Decide(stable, enabled, password, readOnly));
        Assert.Equal(expected == DictationTargetPolicy.Verdict.Editable, DictationTargetPolicy.Problem(expected) == null);
    }
}
