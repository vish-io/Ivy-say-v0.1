using IvySay;
using Xunit;

public class ControlCandidateBatchingTests
{
    [Theory]
    [InlineData(1, 0, 0)]
    [InlineData(40, 39, 39)]
    [InlineData(41, 40, 0)]
    [InlineData(80, 65, 25)]
    [InlineData(160, 159, 39)]
    public async Task CompletePagesReturnCorrectGlobalIndex(int count, int desired, int local)
    {
        var calls = new System.Collections.Concurrent.ConcurrentBag<(int, int)>();
        int? result = await ControlCandidateBatching.SelectAsync(count, (start, size, ct) => {
            calls.Add((start, size));
            return Task.FromResult<int?>(desired >= start && desired < start + size ? local : -1);
        }, CancellationToken.None);
        Assert.Equal(desired, result);
        Assert.Equal((count + 39) / 40, calls.Count);
        Assert.Equal(count, calls.Sum(x => x.Item2));
    }
    [Fact]
    public async Task UnknownOrMultipleMatchesAndInvalidResultsFailClosed()
    {
        Assert.Null(await ControlCandidateBatching.SelectAsync(41, (s, n, t) => Task.FromResult<int?>(s == 0 ? 0 : null), CancellationToken.None));
        Assert.Null(await ControlCandidateBatching.SelectAsync(41, (s, n, t) => Task.FromResult<int?>(0), CancellationToken.None));
        Assert.Null(await ControlCandidateBatching.SelectAsync(41, (s, n, t) => Task.FromResult<int?>(-1), CancellationToken.None));
        Assert.Null(await ControlCandidateBatching.SelectAsync(41, (s, n, t) => Task.FromResult<int?>(s == 0 ? -2 : -1), CancellationToken.None));
        Assert.Null(await ControlCandidateBatching.SelectAsync(41, (s, n, t) => Task.FromResult<int?>(s == 0 ? 40 : -1), CancellationToken.None));
    }
    [Theory]
    [InlineData(0)]
    [InlineData(161)]
    public async Task IncompleteListsNeverIssueRequests(int count)
    {
        bool called = false;
        Assert.Null(await ControlCandidateBatching.SelectAsync(count, (s, n, t) => { called = true; return Task.FromResult<int?>(0); }, CancellationToken.None));
        Assert.False(called);
    }
    [Fact]
    public async Task CancellationSuppressesCompletedResults()
    {
        using var cts = new CancellationTokenSource();
        var pending = new TaskCompletionSource<int?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var work = ControlCandidateBatching.SelectAsync(1, (s, n, t) => pending.Task, cts.Token);
        cts.Cancel(); pending.SetResult(0);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => work);
    }
    [Fact]
    public async Task ProviderFailureDoesNotReturnPartialSelection()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => ControlCandidateBatching.SelectAsync(41,
            (s, n, t) => s == 0 ? Task.FromResult<int?>(0) : Task.FromException<int?>(new InvalidOperationException()), CancellationToken.None));
    }
    private sealed class PagesHandler : System.Net.Http.HttpMessageHandler
    {
        internal int Calls;
        protected override async Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage request, CancellationToken token)
        {
            Interlocked.Increment(ref Calls);
            string body = await request.Content!.ReadAsStringAsync(token);
            using var json = System.Text.Json.JsonDocument.Parse(body);
            var criteria = json.RootElement.GetProperty("questions").GetProperty("candidate").GetProperty("criteria");
            var ids = criteria.EnumerateObject().Select(x => x.Name).ToArray();
            string chosen = criteria.EnumerateObject().Where(x => x.Name != "none" && x.Value.GetString()!.Contains("needle")).Select(x => x.Name).SingleOrDefault() ?? "none";
            var probabilities = ids.ToDictionary(x => x, x => x == chosen ? 1.0 : 0.0);
            string response = System.Text.Json.JsonSerializer.Serialize(new { answers = new { candidate = new { choice = chosen, confidence = 1.0, probabilities }, scope = new { noul = 1.0 } } });
            return new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new System.Net.Http.StringContent(response) };
        }
    }
    [Fact]
    public async Task AcrossBatchesSendsAllOptionsAndMapsTheWinner()
    {
        var handler = new PagesHandler();
        using var client = new System.Net.Http.HttpClient(handler);
        var options = Enumerable.Range(0, 81).Select(i => new DecisionControlSelection.Option(i == 79 ? "needle" : "control" + i, "press", i, 1)).ToArray();
        Assert.Equal(79, await DecisionControlSelection.SelectAcrossAsync("press needle", new byte[] { 1 }, options, "key", CancellationToken.None, client));
        Assert.Equal(3, handler.Calls);
        options[80] = new DecisionControlSelection.Option("bad", "unknown", 1, 1);
        Assert.Null(await DecisionControlSelection.SelectAcrossAsync("press needle", new byte[] { 1 }, options, "key", CancellationToken.None, client));
        Assert.Equal(3, handler.Calls);
    }
    [Fact]
    public void NoneMustBeConfidentCompleteAndInScope()
    {
        const string none = """
        {"answers":{"candidate":{"choice":"none","confidence":0.98,"probabilities":{"item0":0.02,"none":0.98}},"scope":{"noul":0.99}}}
        """;
        Assert.Equal(-1, DecisionControlSelection.ParseBatch(none, 1));
        Assert.Null(DecisionControlSelection.Parse(none, 1));
        Assert.Null(DecisionControlSelection.ParseBatch(none.Replace("0.98", "0.50"), 1));
        Assert.Null(DecisionControlSelection.ParseBatch(none.Replace("0.99", "0.20"), 1));
        Assert.Null(DecisionControlSelection.ParseBatch(none.Replace("\"item0\":0.02,", ""), 1));
        Assert.Null(DecisionControlSelection.ParseBatch(none.Replace("\"none\":0.98", "\"none\":0.98,\"none\":0.98"), 1));
    }
}
