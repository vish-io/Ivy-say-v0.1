using System.Text;
using IvySay;
using Xunit;

public class DirectStreamBufferTests
{
    [Fact] public async Task FragmentsAreSubmittedAtWordBoundariesWithoutChangingText()
    {
        var chunks = new List<string>();
        var buffer = new DirectStreamBuffer(s => { chunks.Add(s); return Task.CompletedTask; });
        await buffer.AppendAsync("Hel"); Assert.Empty(chunks);
        await buffer.AppendAsync("lo wor"); Assert.Equal(new[] { "Hello " }, chunks);
        await buffer.AppendAsync("ld!\nNext"); Assert.Equal(new[] { "Hello ", "world!\n" }, chunks);
        await buffer.FinishAsync(); Assert.Equal("Hello world!\nNext", string.Concat(chunks));
    }
    [Fact] public async Task SurrogatePairsRemainTogetherAcrossFragmentsAndSizeLimits()
    {
        var chunks = new List<string>();
        var buffer = new DirectStreamBuffer(s => { chunks.Add(s); return Task.CompletedTask; });
        await buffer.AppendAsync(new string('a', 255) + "\ud83d");
        await buffer.AppendAsync("\ude00" + new string('b', 260));
        await buffer.FinishAsync();
        Assert.Equal(new string('a', 255) + "😀" + new string('b', 260), string.Concat(chunks));
        Assert.All(chunks, c => { Assert.False(char.IsHighSurrogate(c[^1])); Assert.False(char.IsLowSurrogate(c[0])); Assert.True(c.Length <= 256); });
    }
    [Fact] public async Task InvalidUnicodeFailsWithoutSubmittingInvalidText()
    {
        foreach (string text in new[] { "a" + (char)0xd83d, "a" + (char)0xde00 })
        {
            int calls = 0; var buffer = new DirectStreamBuffer(_ => { calls++; return Task.CompletedTask; });
            await buffer.AppendAsync(text);
            await Assert.ThrowsAsync<InvalidOperationException>(() => buffer.FinishAsync());
            Assert.Equal(0, calls);
        }
    }
    [Fact] public async Task FailedSubmissionIsNotRetried()
    {
        int calls = 0;
        var buffer = new DirectStreamBuffer(_ => { calls++; throw new InvalidOperationException("partial"); });
        await Assert.ThrowsAsync<InvalidOperationException>(() => buffer.AppendAsync("hello "));
        await buffer.FinishAsync(); Assert.Equal(1, calls);
    }
    [Fact] public async Task EachCharacterIsPreservedForManyArbitraryFragmentBoundaries()
    {
        const string text = "  Hi 😀, नमस्ते!\nSecond line\tend.";
        for (int split = 1; split <= text.Length; split++)
        {
            var result = new StringBuilder();
            var buffer = new DirectStreamBuffer(s => { result.Append(s); return Task.CompletedTask; });
            for (int i = 0; i < text.Length; i += split) await buffer.AppendAsync(text.Substring(i, Math.Min(split, text.Length - i)));
            await buffer.FinishAsync(); Assert.Equal(text, result.ToString());
        }
    }
}
