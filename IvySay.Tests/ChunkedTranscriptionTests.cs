using IvySay;
using Xunit;

public class ChunkedTranscriptionTests
{
    private static byte[] Speech(int seconds)
    {
        var pcm = new byte[seconds * 32000];
        for (int i = 0; i < pcm.Length; i += 2) { short sample = (short)(10000 * Math.Sin(i * Math.PI / 32)); pcm[i] = (byte)sample; pcm[i + 1] = (byte)(sample >> 8); }
        return pcm;
    }
    private static void Pause(byte[] pcm, double at) => Array.Clear(pcm, (int)(at * 32000), 32000 / 2);
    [Fact] public void SilenceDetectionRequiresSustainedQuiet()
    {
        var pcm = Speech(12); Pause(pcm, 8);
        int cut = ChunkedTranscription.FindPause(pcm, 7 * 32000);
        Assert.InRange(cut, 8 * 32000, (int)(8.5 * 32000));
        Assert.Equal(-1, ChunkedTranscription.FindPause(Speech(12), 7 * 32000));
    }
    [Fact] public void StitchingIsConservative()
    {
        Assert.True(ChunkedTranscription.TryJoin("please send the file", "the file tomorrow", out string joined));
        Assert.Equal("please send the file tomorrow", joined);
        Assert.False(ChunkedTranscription.TryJoin("very", "very important", out _));
        Assert.False(ChunkedTranscription.TryJoin("very very", "very very important", out _));
        Assert.False(ChunkedTranscription.TryJoin("one", "two", out _));
    }
    [Theory] [InlineData(24)] [InlineData(32)] [InlineData(48)]
    public void AudioEncodingProducesOgg(int bitrate)
    {
        var encoded = AudioPayload.Encode(Speech(1), bitrate);
        Assert.Equal("OggS", System.Text.Encoding.ASCII.GetString(encoded, 0, 4));
    }
    [Fact] public async Task LongAudioUsesChunksAndWholeTranscript()
    {
        var pcm = Speech(16); Pause(pcm, 8);
        int calls = 0;
        var session = new ChunkedTranscription(14, 0, "", (audio, opus, prompt, token) => Task.FromResult(Interlocked.Increment(ref calls) == 1 ? "please send the file" : "the file tomorrow"), CancellationToken.None);
        session.Update(pcm);
        Assert.Equal(1, session.ChunkCount);
        string result = await session.FinishAsync(WavEncoder.Encode16KhzMono(pcm));
        Assert.Equal("please send the file tomorrow", result);
        Assert.False(session.UsedFullRecordingFallback);
        Assert.Equal(2, calls);
    }
    [Fact] public async Task LaterCorrectionIsJoinedWithEarlierStatement()
    {
        var pcm = Speech(16); Pause(pcm, 8);
        int calls = 0;
        var session = new ChunkedTranscription(14, 0, "", (_, _, _, _) =>
            Task.FromResult(Interlocked.Increment(ref calls) == 1
                ? "Send the report on Monday." : Interlocked.CompareExchange(ref calls, 0, 0) == 2 ? "Actually, send it on Tuesday." : "Send the report on Monday. Actually, send it on Tuesday."), CancellationToken.None);
        session.Update(pcm);
        string result = await session.FinishAsync(WavEncoder.Encode16KhzMono(pcm));
        Assert.Equal("Send the report on Monday. Actually, send it on Tuesday.", result);
        Assert.True(session.UsedFullRecordingFallback);
        Assert.Equal(3, calls);
    }
    [Fact] public async Task EmptyChunkRetriesFullOriginalWithoutPreviousTranscriptAsHint()
    {
        var pcm = Speech(16); Pause(pcm, 8);
        int calls = 0;
        var session = new ChunkedTranscription(14, 0, "term", (audio, opus, hint, token) =>
        {
            int call = Interlocked.Increment(ref calls);
            Assert.Equal("term", hint);
            if (call == 1) return Task.FromResult("Friday launch");
            if (call == 2) return Task.FromResult(" ");
            Assert.False(opus);
            Assert.Equal(pcm.Length + 44, audio.Length);
            return Task.FromResult("Friday launch, actually Wednesday.");
        }, CancellationToken.None);
        session.Update(pcm);
        Assert.Equal("Friday launch, actually Wednesday.", await session.FinishAsync(WavEncoder.Encode16KhzMono(pcm)));
        Assert.True(session.UsedFullRecordingFallback);
        Assert.Equal(3, calls);
    }
    [Fact] public async Task CancellationDoesNotRetryFullAudio()
    {
        var pcm = Speech(16); Pause(pcm, 8);
        int calls = 0;
        using var cts = new CancellationTokenSource();
        var session = new ChunkedTranscription(14, 0, "", (_, _, _, token) =>
        {
            Interlocked.Increment(ref calls);
            cts.Cancel();
            throw new OperationCanceledException(token);
        }, cts.Token);
        session.Update(pcm);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.FinishAsync(WavEncoder.Encode16KhzMono(pcm)));
        Assert.False(session.UsedFullRecordingFallback);
        Assert.InRange(calls, 0, 1);
    }
    [Fact] public async Task FailureRetriesOriginalAsWav()
    {
        var pcm = Speech(16); Pause(pcm, 8);
        int calls = 0;
        var session = new ChunkedTranscription(14, 0, "", (audio, opus, prompt, token) => {
            int call = Interlocked.Increment(ref calls);
            if (call == 1) throw new HttpRequestException("failure");
            Assert.False(opus);
            Assert.Equal(pcm.Length + 44, audio.Length);
            return Task.FromResult("full recording");
        }, CancellationToken.None);
        session.Update(pcm);
        Assert.Equal("full recording", await session.FinishAsync(WavEncoder.Encode16KhzMono(pcm)));
        Assert.True(session.UsedFullRecordingFallback);
    }
    [Fact] public async Task LongChunkFailureIsRetriedDuringActiveSession()
    {
        var pcm = Speech(26);
        int calls = 0;
        var session = new ChunkedTranscription(14, 0, "", (_, _, _, _) =>
        {
            if (Interlocked.Increment(ref calls) == 1) throw new HttpRequestException("failure");
            return Task.FromResult("alpha beta");
        }, CancellationToken.None);
        session.EnableLongMode();
        session.UpdateWindow(pcm, 0);
        Assert.Equal("alpha beta", await session.FinishAsync(WavEncoder.Encode16KhzMono(pcm)));
        Assert.True(calls >= 2);
    }
    [Fact] public async Task CancellationPreventsLongChunkRetry()
    {
        var pcm = Speech(26);
        int calls = 0;
        using var cts = new CancellationTokenSource();
        var session = new ChunkedTranscription(14, 0, "", (_, _, _, token) =>
        {
            Interlocked.Increment(ref calls);
            cts.Cancel();
            throw new OperationCanceledException(token);
        }, cts.Token);
        session.EnableLongMode();
        session.UpdateWindow(pcm, 0);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.FinishAsync(WavEncoder.Encode16KhzMono(pcm)));
        Assert.InRange(calls, 0, 1);
    }
    [Fact] public async Task ShortOrUninterruptedAudioStaysWhole()
    {
        var pcm = Speech(16); int calls = 0;
        var session = new ChunkedTranscription(14, 0, "", (audio, opus, prompt, token) => { calls++; return Task.FromResult("complete"); }, CancellationToken.None);
        session.Update(pcm);
        Assert.Equal(0, session.ChunkCount);
        Assert.Equal("complete", await session.FinishAsync(WavEncoder.Encode16KhzMono(pcm)));
        Assert.Equal(1, calls);
    }
    [Fact] public void DoesNotSplitJustBeforeTheEnd()
    {
        var pcm = Speech(15); Pause(pcm, 14.2);
        var session = new ChunkedTranscription(14, 0, "", (_, _, _, _) => Task.FromResult("text"), CancellationToken.None);
        session.Update(pcm);
        Assert.Equal(0, session.ChunkCount);
    }
    [Fact] public async Task UninterruptedThirtyOneMinuteRecordingUsesBoundedChunks()
    {
        // Sparse signal avoids depending on a real microphone or service.
        var pcm = new byte[31 * 60 * 32000];
        for (int i = 0; i < pcm.Length; i += 320) { pcm[i] = 0x10; pcm[i + 1] = 0x27; }
        int calls = 0, largest = 0;
        var session = new ChunkedTranscription(14, 0, "", (audio, _, _, _) =>
        {
            Interlocked.Increment(ref calls);
            largest = Math.Max(largest, audio.Length);
            return Task.FromResult("alpha beta");
        }, CancellationToken.None);
        session.EnableLongMode();
        session.UpdateWindow(pcm, 0);
        Assert.True(session.ChunkCount > 60);
        var text = await session.FinishAsync(WavEncoder.Encode16KhzMono(pcm));
        Assert.Equal("alpha beta", text);
        Assert.False(session.NeedsReview);
        Assert.True(calls > 60);
        Assert.True(largest <= 28 * 32000 + 44);
    }
    [Fact] public async Task EarlySilenceDoesNotPoisonLaterLongChunks()
    {
        var pcm = Speech(55);
        Array.Clear(pcm, 0, 26 * 32000);
        int calls = 0;
        var session = new ChunkedTranscription(14, 0, "", (_, _, _, _) => { Interlocked.Increment(ref calls); return Task.FromResult("alpha beta"); }, CancellationToken.None);
        session.EnableLongMode();
        session.UpdateWindow(pcm, 0);
        string result = await session.FinishAsync(WavEncoder.Encode16KhzMono(pcm));
        Assert.Equal("alpha beta", result);
        Assert.False(session.NeedsReview);
        Assert.True(calls > 0);
    }
    [Fact] public async Task FailedLongChunksAreExplicitlyMarkedForReview()
    {
        var pcm = Speech(55);
        var session = new ChunkedTranscription(14, 0, "", (_, _, _, _) => throw new HttpRequestException("offline"), CancellationToken.None);
        session.EnableLongMode();
        session.UpdateWindow(pcm, 0);
        string result = await session.FinishAsync(WavEncoder.Encode16KhzMono(pcm));
        Assert.True(session.NeedsReview);
        Assert.Contains("could not be transcribed", result);
        Assert.False(session.UsedFullRecordingFallback);
    }
    [Fact] public async Task LongSessionMarksAmbiguousJoinsInsteadOfSilentlyDroppingWords()
    {
        var pcm = Speech(55);
        int calls = 0;
        var session = new ChunkedTranscription(14, 0, "", (_, _, _, _) => Task.FromResult(Interlocked.Increment(ref calls) == 1 ? "one phrase" : "different words"), CancellationToken.None);
        session.EnableLongMode();
        session.UpdateWindow(pcm, 0);
        string result = await session.FinishAsync(WavEncoder.Encode16KhzMono(pcm));
        Assert.True(session.NeedsReview);
        Assert.Contains("one phrase", result);
        Assert.Contains("different words", result);
        Assert.Contains("[Review this join]", result);
    }
    [Fact] public async Task PreviousTranscriptIsNotUsedAsPrompt()
    {
        var pcm = Speech(16); Pause(pcm, 8);
        var prompts = new List<string>();
        var session = new ChunkedTranscription(14, 0, "example term", (_, _, prompt, _) => {
            prompts.Add(prompt); return Task.FromResult(prompts.Count == 1 ? "an unrelated sentence" : "different words");
        }, CancellationToken.None);
        session.Update(pcm);
        await session.FinishAsync(WavEncoder.Encode16KhzMono(pcm));
        Assert.Equal(new[] { "example term", "example term", "example term" }, prompts);
        Assert.True(session.UsedFullRecordingFallback);
    }

}

/// <summary>
/// Chunked dictation is where a negation is most likely to be mangled: the join logic depends on
/// overlapping words, and a bare "not" at a boundary is exactly the case it refuses. Refusing is
/// correct (it retries the full recording), but the consequence has to be covered: a retry must
/// never be able to silently drop the word either.
/// </summary>
public class ChunkedNegationTests
{
    [Fact]
    public void ANegationStraddlingAChunkBoundaryForcesTheFullRetry()
    {
        // Too little overlap to join safely, so TryJoin refuses and FinishAsync falls back to the
        // whole recording. Refusing is the safe answer; guessing would risk the negation.
        Assert.False(ChunkedTranscription.TryJoin("we should not", "not change the plan", out _));
    }

    [Fact]
    public void AJoinedTranscriptKeepsEveryNegation()
    {
        Assert.True(ChunkedTranscription.TryJoin(
            "the client said we should not send the draft until they have reviewed it",
            "until they have reviewed it and they never asked for a meeting",
            out string joined));
        // Two negations in, two negations out: the guard would not fire on this join.
        Assert.False(NegationGuard.Compare(joined, joined).NeedsReview);
        Assert.Contains("not", joined);
        Assert.Contains("never", joined);
    }

    [Fact]
    public void ALongJoinedTranscriptThatLosesANegationIsStillCaught()
    {
        // The end-to-end shape of the reported bug: a long chunked transcript goes to the
        // formatter, and the formatter returns a grammatical sentence with the polarity flipped.
        const string corrected =
            "so the plan is that we should not ship the migration before the client signs off " +
            "and we should not tell the support team until monday either";
        const string formatted =
            "So the plan is that we should ship the migration before the client signs off, " +
            "and we should not tell the support team until Monday either.";
        var check = NegationGuard.Compare(corrected, formatted);
        Assert.True(check.LostNegation);
        Assert.True(check.NeedsReview);
        Assert.Equal(2, check.Said);
        Assert.Equal(1, check.Written);
    }
}
