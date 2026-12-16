using System.Net;
using System.Net.Http;
using System.Text;
using Xunit;

namespace IvySay.Tests;

public class DecisionHttpResponseTests
{
    private sealed class Handler(Func<HttpResponseMessage> response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => Task.FromResult(response());
    }
    private sealed class StallStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => throw new NotSupportedException();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        { await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken); return 0; }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
    private static async Task<string?> Read(HttpContent content, TimeSpan budget, CancellationToken token = default)
    {
        using var client = new HttpClient(new Handler(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = content }));
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://example.test/");
        return await DecisionHttpResponse.ReadAsync(client, request, "failed", budget, token);
    }
    [Fact]
    public async Task BoundsResponseBytesAndRejectsInvalidUtf8()
    {
        Assert.Equal("ok", await Read(new ByteArrayContent(Encoding.UTF8.GetBytes("ok")), TimeSpan.FromSeconds(2)));
        Assert.Null(await Read(new ByteArrayContent(new byte[DecisionHttpResponse.MaxBytes + 1]), TimeSpan.FromSeconds(2)));
        Assert.Null(await Read(new ByteArrayContent(new byte[] { 0xff }), TimeSpan.FromSeconds(2)));
        // StreamContent has no Content-Length, so the streaming limit also has to work.
        Assert.Null(await Read(new StreamContent(new NonSeekableMemoryStream(new byte[DecisionHttpResponse.MaxBytes + 1])), TimeSpan.FromSeconds(2)));
    }
    private sealed class NonSeekableMemoryStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
    }
    [Fact]
    public async Task DeadlineAndCallerCancellationInterruptBodyRead()
    {
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Read(new StreamContent(new StallStream()), TimeSpan.FromMilliseconds(100)));
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Read(new StreamContent(new StallStream()), TimeSpan.FromSeconds(5), cancel.Token));
    }
}
