using IvySay;
using Xunit;

public class SpeechCleanupTests
{
    [Fact]
    public void RemovesStandaloneHesitations() =>
        Assert.Equal("I think, we should go.", SpeechCleanup.Apply("Um, I think, uh, we should go.", true).Text.Trim());

    [Fact]
    public void DoesNotLeaveDoubleCommas() =>
        Assert.Equal("I think, we should go.", SpeechCleanup.Apply("I think, um, we should go.", true).Text);

    [Fact]
    public void NeverRewritesWordsContainingHesitationLetters() =>
        Assert.Equal("The umbrella is in the hummer.", SpeechCleanup.Apply("The umbrella is in the hummer.", true).Text);

    [Fact]
    public void KeepsTextWhenDisabled() =>
        Assert.Equal("Um, hello.", SpeechCleanup.Apply("Um, hello.", false).Text);

    [Fact]
    public void CollapsesRepeatedPunctuation() =>
        Assert.Equal("Wait.", SpeechCleanup.Apply("Wait...", false).Text);

    [Fact]
    public void ReportsFillerOnlySpeechAsEmpty()
    {
        var result = SpeechCleanup.Apply("Um, uh, hmm.", true);
        Assert.True(SpeechCleanup.IsEmpty(result.Text));
        Assert.Equal(3, result.RemovedHesitations);
    }

    [Fact]
    public void LeavesEmptyInputAlone()
    {
        Assert.Equal("", SpeechCleanup.Apply(null, true).Text);
        Assert.True(SpeechCleanup.IsEmpty(""));
    }
}

public class SpeechCommandsTests
{
    private static SpeechCommands.Command Parse(string text, bool enabled = true) =>
        SpeechCommands.Parse(text, enabled) ?? throw new Xunit.Sdk.XunitException("Expected a command for: " + text);

    [Fact]
    public void StripsLeadingBulletCommand()
    {
        var command = Parse("bullet point buy milk");
        Assert.Equal("buy milk", command.Remainder);
        Assert.Equal(SpeechCommands.Shape.Bullets, command.Shape);
    }

    [Fact]
    public void StripsTrailingCommand()
    {
        var command = Parse("send the report on Friday, new line");
        Assert.Equal("send the report on Friday", command.Remainder);
        // An existing sentence period must survive command removal.
        Assert.Equal("send the report on Friday.", Parse("send the report on Friday. new line").Remainder);
    }

    [Fact]
    public void MarksNewLine()
    {
        Assert.True(Parse("first part, new line").NewLine);
    }

    [Fact]
    public void IgnoresCommandsInTheMiddle()
    {
        Assert.Null(SpeechCommands.Parse("I said bullet point earlier and it was wrong", true));
    }

    [Fact]
    public void IgnoresCommandsWhenDisabled()
    {
        Assert.Null(SpeechCommands.Parse("bullet point buy milk", false));
    }

    [Fact]
    public void PassesThroughWhenNothingRemains()
    {
        Assert.Null(SpeechCommands.Parse("new line", true));
        Assert.Null(SpeechCommands.Parse("bullet point, all caps", true));
    }

    [Fact]
    public void DoesNotMatchPartOfALongerWord()
    {
        Assert.Null(SpeechCommands.Parse("periodic table of elements", true));
    }

    [Fact]
    public void AppliesSentenceEndAndCaps()
    {
        var command = Parse("all caps send the invoice today period");
        string shaped = SpeechCommands.ApplyShape(command.Remainder, command);
        Assert.Equal("SEND THE INVOICE TODAY.", shaped);
    }

    [Fact]
    public void TreatsPeriodAsAWordInShortUtterances()
    {
        // "the period" is a normal noun here, so the trailing word must not be removed.
        Assert.Null(SpeechCommands.Parse("open the period", true));
        Assert.Null(SpeechCommands.Parse("the Victorian period", true));
    }

    [Fact]
    public void NeverStripsTheWordMillimetres()
    {
        Assert.Equal("5 mm drill bit", SpeechCleanup.Apply("5 mm drill bit", true).Text);
        Assert.Equal("ah that works", SpeechCleanup.Apply("ah that works", true).Text);
    }

    // Reported cases from real dictation.
    [Fact]
    public void KeepsPeriodInAShortCommandSentenceWithComma()
    {
        var command = Parse("Send the invoice today, period.");
        Assert.Equal("Send the invoice today.", SpeechCommands.ApplyShape(command.Remainder, command));
    }

    [Fact]
    public void DoesNotTreatPeriodAsACommandWhenNoCommandIsSpoken()
    {
        // Without the word "period" at the very end there is no command at all.
        Assert.Null(SpeechCommands.Parse("Deploy today.", true));
        Assert.Null(SpeechCommands.Parse("Wait, wait, and it's the 1990s O'Brien's book.", true));
    }

    [Fact]
    public void KeepsApostrophesAndRepeatedWords()
    {
        const string input = "Wait, wait, and it's the 1990s O'Brien's book.";
        Assert.Equal(input, SpeechCleanup.Apply(input, true).Text);
    }

    [Fact]
    public void NumbersSentences()
    {
        var command = Parse("numbered list first item. second item. third item.");
        string shaped = SpeechCommands.ApplyShape(command.Remainder, command);
        Assert.Equal("1. first item.\n2. second item.\n3. third item.".Replace("\n", Environment.NewLine), shaped);
    }

    [Fact]
    public void DoesNotSplitDecimals()
    {
        var command = Parse("make a bullet list the version is 1.5 today");
        Assert.Contains("1.5", SpeechCommands.ApplyShape(command.Remainder, command));
    }
}

public class FormatterEditsTests
{
    [Fact]
    public void ParsesAValidList()
    {
        var edits = FormatterEdits.Parse("[{\"find\":\"their\",\"replace\":\"there\"}]");
        Assert.NotNull(edits);
        Assert.Single(edits!);
        Assert.Equal("there", edits![0].Replace);
    }

    [Fact]
    public void RejectsProseAndExtraFields()
    {
        Assert.Null(FormatterEdits.Parse("Sure! Here is the fixed text."));
        Assert.Null(FormatterEdits.Parse("[{\"find\":\"a\",\"replace\":\"b\",\"why\":\"x\"}]"));
        Assert.Null(FormatterEdits.Parse("[{\"find\":\"\",\"replace\":\"b\"}]"));
        Assert.Null(FormatterEdits.Parse("- find: a"));
    }

    [Fact]
    public void AcceptsAnEmptyList()
    {
        var edits = FormatterEdits.Parse("[]");
        Assert.NotNull(edits);
        Assert.Empty(edits!);
    }

    [Fact]
    public void SkipsAmbiguousMatches()
    {
        var edits = new List<FormatterEdits.Edit> { new("the cat", "the dog") };
        var result = FormatterEdits.Apply("the cat and the cat", edits);
        Assert.Equal("the cat and the cat", result.Text);
        Assert.Empty(result.Applied);
        Assert.Single(result.Skipped);
    }

    [Fact]
    public void MatchesExactlyAsWritten()
    {
        // Case differs, so only the lowercase occurrence is a match.
        var edits = new List<FormatterEdits.Edit> { new("their", "there") };
        var result = FormatterEdits.Apply("Their house and their car", edits);
        Assert.Equal("Their house and there car", result.Text);
        Assert.Single(result.Applied);
    }

    [Fact]
    public void RespectsWordBoundaries()
    {
        var edits = new List<FormatterEdits.Edit> { new("cat", "dog") };
        var result = FormatterEdits.Apply("the cat sat", edits);
        Assert.Equal("the dog sat", result.Text);
    }

    [Fact]
    public void CannotAddUnrelatedContent()
    {
        var edits = new List<FormatterEdits.Edit> { new("hello", "hello") };
        var result = FormatterEdits.Apply("hello there", edits);
        Assert.Equal("hello there", result.Text);
    }

    [Fact]
    public void BoundsTotalChange()
    {
        var edits = Enumerable.Range(0, 40).Select(i => new FormatterEdits.Edit("w" + i, "x" + i)).ToList();
        string source = string.Join(" ", Enumerable.Range(0, 40).Select(i => "w" + i));
        var result = FormatterEdits.Apply(source, edits);
        Assert.True(result.Applied.Count <= 40);
        Assert.True(result.ChangedCharacters <= FormatterEdits.MaxChangedCharacters);
    }

    [Fact]
    public void DescribesAppliedAndSkipped()
    {
        var text = FormatterEdits.Describe(new[] { new FormatterEdits.Edit("a", "b") }, new[] { new FormatterEdits.Edit("zz", "y") });
        Assert.Contains("\"a\" → \"b\"", text);
        Assert.Contains("\"zz\"", text);
    }
}
