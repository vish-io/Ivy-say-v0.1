using System.Net.Http;
using System.Text;

namespace IvySay;

// HttpClient.Timeout stops at headers with ResponseHeadersRead. This deadline covers
// headers AND body, and is linked to the action's cancellation token.
internal static class DecisionHttpResponse
{
    internal const int MaxBytes = 65536;
    internal static async Task<string?> ReadAsync(HttpClient client, HttpRequestMessage request, string failure, TimeSpan budget, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(budget);
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException(failure);
        if (response.Content.Headers.ContentLength is > MaxBytes) return null;
        using var stream = await response.Content.ReadAsStreamAsync(deadline.Token);
        byte[] data = new byte[MaxBytes + 1];
        int total = 0;
        while (total < data.Length)
        {
            int count = await stream.ReadAsync(data.AsMemory(total), deadline.Token);
            if (count == 0) break;
            total += count;
        }
        deadline.Token.ThrowIfCancellationRequested();
        if (total > MaxBytes) return null;
        try { return new UTF8Encoding(false, true).GetString(data, 0, total); }
        catch (DecoderFallbackException) { return null; }
    }
}
