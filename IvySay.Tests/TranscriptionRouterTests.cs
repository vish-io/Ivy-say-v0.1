using System.Net;
using IvySay;
using Xunit;

namespace IvySay.Tests;

public class TranscriptionRouterTests
{
    private sealed class FakeTranscriber : ITranscriber
    {
        private readonly Func<byte[], bool, string, string, string, CancellationToken, Task<string>> answer;
        public int Calls { get; private set; }
        public bool LastOpus { get; private set; }
        public FakeTranscriber(Func<byte[], bool, string, string, string, CancellationToken, Task<string>> answer) => this.answer = answer;
        public Task<string> TranscribeAsync(byte[] audio, bool opus, string key, string language, string hints, CancellationToken token)
        {
            Calls++;
            LastOpus = opus;
            return answer(audio, opus, key, language, hints, token);
        }
        public Task WarmAsync(string key, CancellationToken token) => Task.CompletedTask;
    }

    private static TranscriptionRouter Router(Preferences preferences, FakeTranscriber cloud, FakeTranscriber local) =>
        new(cloud, local, _ => true, () => preferences);

    [Fact]
    public async Task AutoUsesTheCloudWhenItAnswers()
    {
        var prefs = new Preferences { TranscriptionMode = "auto" };
        var cloud = new FakeTranscriber((_, _, _, _, _, _) => Task.FromResult("cloud words"));
        var local = new FakeTranscriber((_, _, _, _, _, _) => Task.FromResult("local words"));
        var router = Router(prefs, cloud, local);
        Assert.Equal("cloud words", await router.TranscribeAsync(Array.Empty<byte>(), false, "key", "auto", "", CancellationToken.None));
        Assert.Equal(1, cloud.Calls);
        Assert.Equal(0, local.Calls);
        Assert.Equal(TranscriptionEngine.Cloud, router.LastEngine);
    }

    [Fact]
    public async Task AutoFallsBackToWindowsSpeechWhenTheCloudIsOffline()
    {
        var prefs = new Preferences { TranscriptionMode = "auto" };
        var cloud = new FakeTranscriber((_, _, _, _, _, _) => throw new HttpRequestException("offline"));
        var local = new FakeTranscriber((audio, opus, _, _, _, _) => Task.FromResult("local words"));
        var router = Router(prefs, cloud, local);
        Assert.Equal("local words", await router.TranscribeAsync(Array.Empty<byte>(), false, "key", "auto", "", CancellationToken.None));
        Assert.Equal(1, cloud.Calls);
        Assert.Equal(1, local.Calls);
        Assert.False(local.LastOpus);
        Assert.Equal(TranscriptionEngine.WindowsSpeech, router.LastEngine);
    }

    [Fact]
    public async Task AutoDoesNotHideARejectedKeyBehindTheLocalEngine()
    {
        var prefs = new Preferences { TranscriptionMode = "auto" };
        var cloud = new FakeTranscriber((_, _, _, _, _, _) => throw new HttpRequestException("unauthorized", null, HttpStatusCode.Unauthorized));
        var local = new FakeTranscriber((_, _, _, _, _, _) => Task.FromResult("local words"));
        var router = Router(prefs, cloud, local);
        await Assert.ThrowsAsync<HttpRequestException>(async () => await router.TranscribeAsync(Array.Empty<byte>(), false, "key", "auto", "", CancellationToken.None));
        Assert.Equal(0, local.Calls);
    }

    [Fact]
    public async Task LocalOnlyNeverTouchesTheCloudAndNeedsNoKey()
    {
        var prefs = new Preferences { TranscriptionMode = "local" };
        var cloud = new FakeTranscriber((_, _, _, _, _, _) => throw new InvalidOperationException("cloud must not be called"));
        var local = new FakeTranscriber((_, _, _, _, _, _) => Task.FromResult("offline words"));
        var router = Router(prefs, cloud, local);
        Assert.Equal("offline words", await router.TranscribeAsync(Array.Empty<byte>(), false, "", "en", "", CancellationToken.None));
        Assert.Equal(0, cloud.Calls);
        Assert.Equal(1, local.Calls);
    }

    [Fact]
    public async Task NoKeyAutoUsesTheLocalEngine()
    {
        var prefs = new Preferences { TranscriptionMode = "auto" };
        var cloud = new FakeTranscriber((_, _, _, _, _, _) => throw new InvalidOperationException("cloud must not be called"));
        var local = new FakeTranscriber((_, _, _, _, _, _) => Task.FromResult("offline words"));
        var router = Router(prefs, cloud, local);
        Assert.Equal("offline words", await router.TranscribeAsync(Array.Empty<byte>(), false, "", "en", "", CancellationToken.None));
        Assert.Equal(0, cloud.Calls);
    }

    [Fact]
    public void ReadinessFollowsTheModeRatherThanTheKey()
    {
        Assert.True(TranscriptionModes.IsReady(new Preferences { TranscriptionMode = "cloud" }, hasKey: true, _ => false));
        Assert.False(TranscriptionModes.IsReady(new Preferences { TranscriptionMode = "cloud" }, hasKey: false, _ => false));
        Assert.True(TranscriptionModes.IsReady(new Preferences { TranscriptionMode = "auto" }, hasKey: true, _ => false));
        Assert.Equal("local", TranscriptionModes.Normalize("local"));
        Assert.Equal("auto", TranscriptionModes.Normalize("nonsense"));
    }
}
