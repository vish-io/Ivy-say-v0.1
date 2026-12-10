using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using IvySay;
using Xunit;

public class FormatterRouterTests
{
    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> callback) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => callback(request, token);
    }
    [Fact] public async Task CompletedCorrectionIsReturnedWithoutSemanticRejectionOrRetry()
    {
        const string draft = "Invite the whole team on Friday. Ask everyone to bring feedback and make sure the room has a screen.";
        int calls = 0;
        string result = await FormatterRouter.RunAsync((_, _, _) => { calls++; return Task.FromResult(draft); }, _ => Task.CompletedTask, () => throw new Exception("Unexpected fallback"), false, CancellationToken.None, FormatterRouter.Fallback);
        Assert.Equal(draft, result);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task PrimaryRateLimitUsesFallbackExactlyOnce()
    {
        var models = new List<string>();
        bool fallbackNotified = false;
        var fragments = new List<string>();
        string result = await FormatterRouter.RunAsync(async (model, callback, _) =>
        {
            models.Add(model);
            if (model == FormatterRouter.Primary) throw new HttpRequestException("limited", null, HttpStatusCode.TooManyRequests);
            await callback("polished");
            return "polished";
        }, fragment => { fragments.Add(fragment); return Task.CompletedTask; }, () => fallbackNotified = true, false, CancellationToken.None);
        Assert.Equal(new[] { FormatterRouter.Primary, FormatterRouter.Fallback }, models);
        Assert.True(fallbackNotified);
        Assert.Equal("polished", result);
        Assert.Equal(new[] { "polished" }, fragments);
    }
    [Fact]
    public async Task PreviewCanDiscardPartialPrimaryBeforeRetry()
    {
        var preview = new StringBuilder();
        int calls = 0;
        string result = await FormatterRouter.RunAsync(async (model, callback, _) =>
        {
            calls++;
            if (model == FormatterRouter.Primary) { await callback("unfinished"); throw new IOException("connection lost"); }
            await callback("complete"); return "complete";
        }, fragment => { preview.Append(fragment); return Task.CompletedTask; }, () => preview.Clear(), false, CancellationToken.None);
        Assert.Equal(2, calls);
        Assert.Equal("complete", preview.ToString());
        Assert.Equal("complete", result);
    }
    [Fact]
    public async Task DirectTypingNeverRetriesAfterFirstPossibleInsertion()
    {
        int calls = 0;
        await Assert.ThrowsAsync<IOException>(() => FormatterRouter.RunAsync(async (_, callback, _) =>
        {
            calls++; await callback("partial"); throw new IOException("connection lost");
        }, _ => Task.CompletedTask, () => throw new Exception("Must not retry"), true, CancellationToken.None));
        Assert.Equal(1, calls);
    }
    [Fact]
    public async Task DirectTypingCanFallbackBeforeAnyFragment()
    {
        var models = new List<string>();
        string result = await FormatterRouter.RunAsync(async (model, callback, _) =>
        {
            models.Add(model);
            if (model == FormatterRouter.Primary) throw new HttpRequestException("unavailable", null, HttpStatusCode.ServiceUnavailable);
            await callback("safe"); return "safe";
        }, _ => Task.CompletedTask, () => { }, true, CancellationToken.None);
        Assert.Equal("safe", result);
        Assert.Equal(new[] { FormatterRouter.Primary, FormatterRouter.Fallback }, models);
    }
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.BadRequest)]
    public async Task DoesNotRetryAuthenticationOrBadRequests(HttpStatusCode code)
    {
        int calls = 0;
        await Assert.ThrowsAsync<HttpRequestException>(() => FormatterRouter.RunAsync((_, _, _) =>
        {
            calls++; throw new HttpRequestException("no", null, code);
        }, _ => Task.CompletedTask, () => { }, false, CancellationToken.None));
        Assert.Equal(1, calls);
    }
    [Fact]
    public async Task DoesNotRetryAfterCallerCancellation()
    {
        using var cts = new CancellationTokenSource();
        int calls = 0;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => FormatterRouter.RunAsync((_, _, _) =>
        {
            calls++; cts.Cancel(); throw new OperationCanceledException();
        }, _ => Task.CompletedTask, () => { }, false, cts.Token));
        Assert.Equal(1, calls);
    }
    [Fact]
    public async Task StopsAfterThirdFormatter()
    {
        int calls = 0;
        await Assert.ThrowsAsync<HttpRequestException>(() => FormatterRouter.RunAsync((_, _, _) =>
        {
            calls++; throw new HttpRequestException("limited", null, HttpStatusCode.TooManyRequests);
        }, _ => Task.CompletedTask, () => { }, false, CancellationToken.None));
        Assert.Equal(3, calls);
    }
    [Fact]
    public async Task LiveRequestShapeUsesFallbackModelWithSameFormattingParameters()
    {
        var models = new List<string>();
        using var client = new GroqClient(new StubHandler(async (request, token) =>
        {
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
            var root = body.RootElement;
            string model = root.GetProperty("model").GetString()!;
            models.Add(model);
            Assert.Equal("low", root.GetProperty("reasoning_effort").GetString());
            Assert.Equal("hidden", root.GetProperty("reasoning_format").GetString());
            Assert.True(root.GetProperty("stream").GetBoolean());
            Assert.Equal("test-key", request.Headers.Authorization!.Parameter);
            if (model == FormatterRouter.Primary) return new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            string sse = "data: {\"choices\":[{\"delta\":{\"content\":\"Ready\"},\"finish_reason\":\"stop\"}]}\n\ndata: [DONE]\n\n";
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(sse, Encoding.UTF8, "text/event-stream") };
        }));
        string result = await FormatterRouter.RunAsync((model, callback, token) => client.PolishStreamingAsync("speech", "test-key", model, callback, token), _ => Task.CompletedTask, () => { }, false, CancellationToken.None);
        Assert.Equal("Ready", result);
        Assert.Equal(new[] { FormatterRouter.Primary, FormatterRouter.Fallback }, models);
    }
    [Fact]
    public async Task Selected120BUses20BOnEligibleFailureAndClearsPreview()
    {
        var calls = new List<string>();
        var preview = new StringBuilder();
        string result = await FormatterRouter.RunAsync(async (model, callback, _) =>
        {
            calls.Add(model);
            if (model == FormatterRouter.Fallback) { await callback("partial"); throw new IOException("stream failed"); }
            await callback("complete"); return "complete";
        }, fragment => { preview.Append(fragment); return Task.CompletedTask; }, () => preview.Clear(), false, CancellationToken.None, FormatterRouter.Fallback);
        Assert.Equal(new[] { FormatterRouter.Fallback, FormatterRouter.Primary }, calls);
        Assert.Equal("complete", preview.ToString());
        Assert.Equal("complete", result);
    }
    [Fact]
    public async Task Selected120BDoesNotRetryAfterDirectOutput()
    {
        int calls = 0;
        await Assert.ThrowsAsync<IOException>(() => FormatterRouter.RunAsync(async (_, callback, _) =>
        {
            calls++; await callback("partial"); throw new IOException();
        }, _ => Task.CompletedTask, () => throw new Exception("must not retry"), true, CancellationToken.None, FormatterRouter.Fallback));
        Assert.Equal(1, calls);
    }
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.BadRequest)]
    public async Task Selected120BDoesNotRetryNonEligibleErrors(HttpStatusCode code)
    {
        int calls = 0;
        await Assert.ThrowsAsync<HttpRequestException>(() => FormatterRouter.RunAsync((_, _, _) =>
        {
            calls++; throw new HttpRequestException("error", null, code);
        }, _ => Task.CompletedTask, () => { }, false, CancellationToken.None, FormatterRouter.Fallback));
        Assert.Equal(1, calls);
    }
    [Fact]
    public async Task Selected120BDoesNotRetryAfterCancellation()
    {
        using var cts = new CancellationTokenSource();
        int calls = 0;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => FormatterRouter.RunAsync((_, _, _) =>
        {
            calls++; cts.Cancel(); throw new OperationCanceledException();
        }, _ => Task.CompletedTask, () => { }, false, cts.Token, FormatterRouter.Fallback));
        Assert.Equal(1, calls);
    }
    [Fact]
    public async Task UnsupportedInitialModelIsRejectedBeforeRequest()
    {
        int calls = 0;
        await Assert.ThrowsAsync<ArgumentException>(() => FormatterRouter.RunAsync((_, _, _) => { calls++; return Task.FromResult("x"); }, _ => Task.CompletedTask, () => { }, false, CancellationToken.None, "unsupported"));
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task SmartChoiceFeedsActualFirstRequestAndCanFallback()
    {
        var choice = FormatterSelection.Select("Use method Y, no, use method X.", true, 120);
        var models = new List<string>();
        using var client = new GroqClient(new StubHandler(async (request, token) =>
        {
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
            string model = body.RootElement.GetProperty("model").GetString()!;
            models.Add(model);
            Assert.Equal("low", body.RootElement.GetProperty("reasoning_effort").GetString());
            if (model == FormatterRouter.Fallback) return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            string sse = "data: {\"choices\":[{\"delta\":{\"content\":\"Use method X.\"},\"finish_reason\":\"stop\"}]}\n\ndata: [DONE]\n\n";
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(sse, Encoding.UTF8, "text/event-stream") };
        }));
        bool switched = false;
        string result = await FormatterRouter.RunAsync((model, cb, token) => client.PolishStreamingAsync("Use method Y, no, use method X.", "test-key", model, cb, token), _ => Task.CompletedTask, () => switched = true, false, CancellationToken.None, choice.Model);
        Assert.Equal("Use method X.", result);
        Assert.True(switched);
        Assert.Equal(new[] { FormatterRouter.Fallback, FormatterRouter.Primary }, models);
    }

    [Fact] public async Task ThirdFallbackUsesQwenAfterBothEligibleFailures()
    {
        var calls = new List<string>(); var switches = new List<string>();
        string text = await FormatterRouter.RunAsync((model, _, _) => { calls.Add(model); if (model != FormatterRouter.LastResort) throw new HttpRequestException("rate", null, HttpStatusCode.TooManyRequests); return Task.FromResult("ok"); }, _ => Task.CompletedTask, () => { }, false, CancellationToken.None, FormatterRouter.Fallback, switches.Add);
        Assert.Equal("ok", text); Assert.Equal(new[] { FormatterRouter.Fallback, FormatterRouter.Primary, FormatterRouter.LastResort }, calls); Assert.Equal(new[] { FormatterRouter.Primary, FormatterRouter.LastResort }, switches);
    }
    [Fact] public async Task QwenRequestUsesNonReasoningMode()
    {
        using var client = new GroqClient(new StubHandler(async (request, token) => {
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
            Assert.Equal("none", body.RootElement.GetProperty("reasoning_effort").GetString());
            Assert.Equal(FormatterRouter.LastResort, body.RootElement.GetProperty("model").GetString());
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("data: {\"choices\":[{\"delta\":{\"content\":\"ok\"},\"finish_reason\":\"stop\"}]}\n\ndata: [DONE]\n\n", Encoding.UTF8, "text/event-stream") };
        }));
        Assert.Equal("ok", await client.PolishStreamingAsync("hello", "key", FormatterRouter.LastResort, _ => Task.CompletedTask, CancellationToken.None));
    }

}
