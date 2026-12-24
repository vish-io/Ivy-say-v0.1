using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text;
using IvySay;
using Xunit;

public class UpdateReliabilityTests
{
    private const string Stable = "{\"draft\":false,\"prerelease\":false,\"tag_name\":\"v2.0.0\"}";
    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var response = await handler(request, token);
            response.RequestMessage ??= request;
            return response;
        }
    }
    private static HttpResponseMessage Json(string text) => new(HttpStatusCode.OK) { Content = new StringContent(text, Encoding.UTF8, "application/json") };
    private static AutomaticUpdates Create(Handler handler, byte[]? key = null, TimeSpan? timeout = null, Func<bool>? failure = null) =>
        new(new HttpClient(handler), key ?? new byte[] { 1 }, new Version(1, 0, 0), Path.GetTempPath(), timeout ?? TimeSpan.FromSeconds(3), failure ?? (() => false));

    [Fact]
    public void ReleasePageSelectsHighestValidStableVersionNotPublicationOrder()
    {
        const string json = """[{"draft":false,"prerelease":false,"tag_name":"v1.5.0"},{"draft":false,"prerelease":true,"tag_name":"v99.0.0"},{"draft":false,"prerelease":false,"tag_name":"nightly"},{"draft":false,"prerelease":false,"tag_name":"v2.3.0"},{"draft":true,"prerelease":false,"tag_name":"v90.0.0"}]""";
        var page = UpdateReleaseSelection.ParsePage(Encoding.UTF8.GetBytes(json));
        Assert.Equal(5, page.Count);
        Assert.Equal(new Version(2, 3, 0), page.Highest);
    }
    [Fact]
    public void MalformedReleaseListIsAnErrorRatherThanUpToDate()
    {
        Assert.Throws<InvalidDataException>(() => UpdateReleaseSelection.ParsePage(Encoding.UTF8.GetBytes("{}")));
        Assert.Throws<InvalidDataException>(() => UpdateReleaseSelection.ParsePage(Encoding.UTF8.GetBytes("[{}]")));
    }
    [Fact]
    public async Task ManualAndBackgroundChecksShareInFlightTask()
    {
        var single = new UpdateCheckSingleFlight();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        async Task Check() { calls++; entered.SetResult(); await finish.Task; }
        var background = single.Run(Check);
        await entered.Task;
        var manual = single.Run(Check);
        Assert.Same(background, manual);
        Assert.False(manual.IsCompleted);
        finish.SetResult();
        await Task.WhenAll(background, manual);
        Assert.Equal(1, calls);
        await single.Run(() => { calls++; return Task.CompletedTask; });
        Assert.Equal(2, calls);
    }
    [Fact]
    public async Task MissingAssetIsAnErrorNotACompletedCheck()
    {
        using var updater = Create(new Handler((req, _) => Task.FromResult(req.RequestUri!.AbsolutePath.EndsWith("/releases")
            ? Json("[" + Stable + "]") : new HttpResponseMessage(HttpStatusCode.NotFound))));
        Assert.Null(await updater.CheckAsync(CancellationToken.None));
        Assert.False(updater.LastCheckSucceeded);
        Assert.NotNull(updater.LastProblem);
    }
    [Fact]
    public async Task AlreadyStagedIsNotRedownloadedAndIsStillSuccessful()
    {
        int calls = 0;
        using var updater = Create(new Handler((_, _) => { calls++; return Task.FromResult(Json("[" + Stable + "]")); }));
        Assert.Null(await updater.CheckAsync(CancellationToken.None, new Version(2, 0, 0)));
        Assert.True(updater.LastCheckSucceeded);
        Assert.Null(updater.LastProblem);
        Assert.Equal(1, calls);
    }
    [Fact]
    public async Task AllPagesAreExaminedBeforeDeciding()
    {
        string preview = "{\"draft\":false,\"prerelease\":true,\"tag_name\":\"v99.0.0\"}";
        string first = "[" + string.Join(',', Enumerable.Repeat(preview, 100)) + "]";
        int calls = 0;
        using var updater = Create(new Handler((_, _) => { calls++; return Task.FromResult(Json(calls == 1 ? first : "[" + Stable + "]")); }));
        Assert.Null(await updater.CheckAsync(CancellationToken.None, new Version(2, 0, 0)));
        Assert.True(updater.LastCheckSucceeded);
        Assert.Equal(2, calls);
    }
    [Fact]
    public async Task NewerReleaseIsDownloadedAndVerifiedBeforeReplacingAStagedVersion()
    {
        byte[] payload = { 1, 4, 9, 16 };
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        byte[] manifest = JsonSerializer.SerializeToUtf8Bytes(new { version = "2.0.0", sha256 = Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant(), asset = "IvySay-Setup-x64.exe" });
        byte[] signature = key.SignData(manifest, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        using var updater = Create(new Handler((req, _) => {
            string path = req.RequestUri!.AbsolutePath;
            var response = path.EndsWith("/releases") ? Json("[" + Stable + "]") :
                new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(path.EndsWith(".json") ? manifest : path.EndsWith(".sig") ? signature : payload) };
            return Task.FromResult(response);
        }), key.ExportSubjectPublicKeyInfo());
        var staged = await updater.CheckAsync(CancellationToken.None, new Version(1, 9, 0));
        Assert.NotNull(staged);
        try
        {
            Assert.Equal(new Version(2, 0, 0), staged.Version);
            Assert.Equal(payload, await File.ReadAllBytesAsync(staged.Path));
            Assert.True(updater.LastCheckSucceeded);
            Assert.Null(updater.LastProblem);
        }
        finally { AutomaticUpdates.DeleteStage(staged.Directory); }
    }
    [Fact]
    public async Task AReleaseListBeyondThePageLimitIsAnErrorNotUpToDate()
    {
        string entry = "{\"draft\":false,\"prerelease\":true,\"tag_name\":\"v99.0.0\"}";
        string page = "[" + string.Join(',', Enumerable.Repeat(entry, 100)) + "]";
        int calls = 0;
        using var updater = Create(new Handler((_, _) => { calls++; return Task.FromResult(Json(page)); }));
        Assert.Null(await updater.CheckAsync(CancellationToken.None));
        Assert.Equal(UpdateReleaseSelection.MaxPages, calls);
        Assert.False(updater.LastCheckSucceeded);
        Assert.NotNull(updater.LastProblem);
    }

    [Fact]
    public async Task RecentInstallFailurePreventsNetworkCheck()
    {
        int calls = 0;
        using var updater = Create(new Handler((_, _) => { calls++; return Task.FromResult(Json("[]")); }), failure: () => true);
        Assert.Null(await updater.CheckAsync(CancellationToken.None));
        Assert.False(updater.LastCheckSucceeded);
        Assert.Contains("24 hours", updater.LastProblem);
        Assert.Equal(0, calls);
    }
    private sealed class StalledStream : Stream
    {
        public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        { await Task.Delay(Timeout.Infinite, cancellationToken); return 0; }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
    [Fact]
    public async Task DeadlineCoversStalledResponseBody()
    {
        using var updater = Create(new Handler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new StalledStream()) })), timeout: TimeSpan.FromMilliseconds(150));
        Assert.Null(await updater.CheckAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.False(updater.LastCheckSucceeded);
        Assert.Contains("timed out", updater.LastProblem);
    }
    [Fact]
    public async Task CancellationDoesNotReportAnUpToDateCheck()
    {
        using var cts = new CancellationTokenSource();
        using var updater = Create(new Handler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new StalledStream()) })));
        cts.CancelAfter(100);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => updater.CheckAsync(cts.Token));
        Assert.False(updater.LastCheckSucceeded);
    }

    [Theory]
    [InlineData("check", "check")]
    [InlineData("download", "download")]
    [InlineData("verification", "verification")]
    [InlineData("permissions", "access")]
    public void FailureMessagesIdentifyTheStage(string phase, string expected) =>
        Assert.Contains(expected, AutomaticUpdates.PhaseProblem(phase), StringComparison.OrdinalIgnoreCase);

    [Fact]
    public async Task InvalidSignatureReportsVerificationNotSuccessfulCheck()
    {
        using var updater = Create(new Handler((req, _) => Task.FromResult(req.RequestUri!.AbsolutePath.EndsWith("/releases")
            ? Json("[" + Stable + "]") : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[] { 1, 2, 3 }) })));
        Assert.Null(await updater.CheckAsync(CancellationToken.None));
        Assert.False(updater.LastCheckSucceeded);
        Assert.Contains("verification", updater.LastProblem, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task NetworkFailureThenRecoveryDownloadsAndVerifiesTheSameRelease()
    {
        byte[] payload = { 3, 1, 4, 1, 5 };
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        byte[] manifest = JsonSerializer.SerializeToUtf8Bytes(new { version = "2.0.0", sha256 = Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant(), asset = "IvySay-Setup-x64.exe" });
        byte[] signature = key.SignData(manifest, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        int releaseChecks = 0;
        using var updater = Create(new Handler((req, _) =>
        {
            string path = req.RequestUri!.AbsolutePath;
            if (path.EndsWith("/releases"))
            {
                if (++releaseChecks == 1) throw new HttpRequestException("offline");
                return Task.FromResult(Json("[" + Stable + "]"));
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(path.EndsWith(".json") ? manifest : path.EndsWith(".sig") ? signature : payload) });
        }), key.ExportSubjectPublicKeyInfo());
        Assert.Null(await updater.CheckAsync(CancellationToken.None));
        Assert.False(updater.LastCheckSucceeded);
        Assert.Contains("check failed", updater.LastProblem);
        var staged = await updater.CheckAsync(CancellationToken.None);
        Assert.NotNull(staged);
        try
        {
            Assert.Equal(2, releaseChecks);
            Assert.True(updater.LastCheckSucceeded);
            Assert.Null(updater.LastProblem);
            Assert.True(AutomaticUpdates.StageExists(staged));
            Assert.Equal(payload, await File.ReadAllBytesAsync(staged.Path));
            File.Delete(staged.Path);
            Assert.False(AutomaticUpdates.StageExists(staged));
        }
        finally { AutomaticUpdates.DeleteStage(staged!.Directory); }
    }

    [Fact]
    public void AStageIsUnavailableWhenItsInstallerDisappears()
    {
        Assert.False(AutomaticUpdates.StageExists(null));
        var staged = new AutomaticUpdates.Staged(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")), Path.GetTempPath(), "", new Version(2, 0));
        Assert.False(AutomaticUpdates.StageExists(staged));
    }
}
