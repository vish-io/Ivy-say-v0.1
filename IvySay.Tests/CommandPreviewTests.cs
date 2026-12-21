using IvySay;
using Xunit;

public class CommandDiffTests
{
    [Fact]
    public void UnchangedTextIsOneSameSegment()
    {
        var segments = CommandDiff.Build("Keep this exactly.", "Keep this exactly.");
        var segment = Assert.Single(segments);
        Assert.Equal(CommandDiffKind.Same, segment.Kind);
        Assert.Equal("Keep this exactly.", segment.Text);
    }

    [Fact]
    public void ChangedWordIsShownAsRemovedAndAdded()
    {
        var segments = CommandDiff.Build("The quick brown fox", "The quick red fox");
        Assert.Contains(segments, s => s.Kind == CommandDiffKind.Removed && s.Text.Contains("brown"));
        Assert.Contains(segments, s => s.Kind == CommandDiffKind.Added && s.Text.Contains("red"));
        Assert.Contains(segments, s => s.Kind == CommandDiffKind.Same && s.Text.Contains("The quick"));
        Assert.Contains(segments, s => s.Kind == CommandDiffKind.Same && s.Text.Contains("fox"));
    }

    [Fact]
    public void InsertionsAndDeletionsKeepTheirText()
    {
        var added = CommandDiff.Build("Send it.", "Send it today.");
        Assert.Contains(added, s => s.Kind == CommandDiffKind.Added && s.Text.Contains("today"));
        var removed = CommandDiff.Build("Send it today.", "Send it.");
        Assert.Contains(removed, s => s.Kind == CommandDiffKind.Removed && s.Text.Contains("today"));
    }

    [Fact]
    public void PunctuationChangeIsVisible()
    {
        var segments = CommandDiff.Build("Is it ready", "Is it ready?");
        Assert.Contains(segments, s => s.Kind == CommandDiffKind.Added && s.Text == "?");
    }

    [Fact]
    public void LongInputFallsBackWithoutThrowing()
    {
        string before = string.Join(' ', Enumerable.Repeat("word", 700));
        string after = before + " tail";
        var segments = CommandDiff.Build(before, after);
        Assert.NotEmpty(segments);
        Assert.Contains(segments, s => s.Kind == CommandDiffKind.Same && s.Text.Contains("word"));
        Assert.Contains(segments, s => s.Kind == CommandDiffKind.Added && s.Text.Contains("tail"));
    }

    [Fact]
    public void EmptySidesAreHandled()
    {
        Assert.Empty(CommandDiff.Build("", ""));
        Assert.Contains(CommandDiff.Build("", "new"), s => s.Kind == CommandDiffKind.Added && s.Text == "new");
        Assert.Contains(CommandDiff.Build("old", ""), s => s.Kind == CommandDiffKind.Removed && s.Text == "old");
    }
}

public class CommandPresetTests
{
    [Fact]
    public void EveryPresetHasAPlainLabelAndInstruction()
    {
        Assert.Equal(5, CommandPresets.All.Count);
        Assert.All(CommandPresets.All, preset =>
        {
            Assert.False(string.IsNullOrWhiteSpace(preset.Label));
            Assert.False(string.IsNullOrWhiteSpace(preset.Instruction));
            Assert.Equal(preset.Instruction, CommandPresets.Instruction(preset.Id));
        });
    }

    [Fact]
    public void TranslationNamesTheChosenLanguage()
    {
        string instruction = CommandPresets.Translation("Punjabi");
        Assert.Contains("Punjabi", instruction);
        Assert.Contains("only the translation", instruction);
    }

    [Fact]
    public void UnknownPresetDoesNotInventAnInstruction()
    {
        Assert.Null(CommandPresets.Instruction("unknown"));
    }
}
