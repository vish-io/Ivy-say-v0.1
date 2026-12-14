using IvySay;
using Xunit;

public class CorrectionListTests
{
    private const string Sample = "ivi say => Ivy Say\neye we say => Ivy Say\npanjab => Punjab";

    [Fact] public void ReadsArrowWithoutLeakingDelimiterIntoText()
    {
        var rows = CorrectionList.Read(Sample);
        Assert.Equal("Ivy Say", rows[0].Value);
        Assert.Equal("Punjab", rows[2].Value);
    }
    [Fact] public void EditsAndRenamesExactlyOneRule()
    {
        var result = CorrectionList.Save(Sample, "ivi say", "ivy say", "Ivy Say Inc");
        var rows = CorrectionList.Read(result);
        Assert.Equal(3, rows.Count);
        Assert.Equal("ivy say", rows[0].Key);
        Assert.Equal("Ivy Say Inc", rows[0].Value);
        Assert.DoesNotContain(rows, x => x.Key == "ivi say");
        Assert.Equal("Ivy Say Inc", PersonalizationRules.Parse(result).Apply("ivy say"));
    }
    [Fact] public void DeletePreservesOtherRules()
    {
        var result = CorrectionList.Remove(Sample, "eye we say", "Ivy Say");
        Assert.Equal(2, CorrectionList.Read(result).Count);
        Assert.Equal("Punjab", PersonalizationRules.Parse(result).Apply("panjab"));
    }
    [Fact] public void DuplicateOrStaleEditsNeverReplaceAnotherRule()
    {
        Assert.Throws<ArgumentException>(() => CorrectionList.Save(Sample, "ivi say", "panjab", "Other"));
        Assert.Throws<ArgumentException>(() => CorrectionList.Save(Sample, null, "PANJAB", "Other"));
        Assert.Throws<ArgumentException>(() => CorrectionList.Remove(Sample, "panjab", "Wrong"));
        Assert.Throws<ArgumentException>(() => CorrectionList.Save(Sample, "gone", "new", "word"));
    }
    [Fact] public void ValidatesBoundsAndPreservesUnrelatedRules()
    {
        Assert.Throws<ArgumentException>(() => CorrectionList.Save(Sample, null, "", "word"));
        Assert.Throws<ArgumentException>(() => CorrectionList.Save(Sample, null, new string('x', 81), "word"));
        Assert.Throws<ArgumentException>(() => CorrectionList.Save(Sample, null, "x", "bad => data"));
        Assert.Throws<ArgumentException>(() => CorrectionList.Read("invalid"));
    }
}
