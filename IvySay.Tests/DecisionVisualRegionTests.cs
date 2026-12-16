using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using IvySay;
using Xunit;

public class DecisionVisualRegionTests
{
    [Fact]
    public void CellsPartitionEveryParentWithoutGaps()
    {
        var parents = new[] { VisualRegionGrid.Whole, new VisualRegionGrid.Region(0, 0, 251, 251), new VisualRegionGrid.Region(749, 500, 1000, 750) };
        foreach (var parent in parents)
        {
            for (int i = 0; i < 16; i++)
            {
                var cell = VisualRegionGrid.Cell(parent, i);
                Assert.True(cell.Valid);
                Assert.InRange(cell.Left, parent.Left, parent.Right - 1);
                Assert.InRange(cell.Top, parent.Top, parent.Bottom - 1);
                Assert.InRange(cell.Right, cell.Left + 1, parent.Right);
                Assert.InRange(cell.Bottom, cell.Top + 1, parent.Bottom);
                var point = VisualRegionGrid.Center(cell);
                Assert.InRange(point.X, cell.Left, cell.Right - 1);
                Assert.InRange(point.Y, cell.Top, cell.Bottom - 1);
                if (i % 4 != 3) Assert.Equal(cell.Right, VisualRegionGrid.Cell(parent, i + 1).Left);
                if (i < 12) Assert.Equal(cell.Bottom, VisualRegionGrid.Cell(parent, i + 4).Top);
            }
        }
    }
    [Fact]
    public void ThreeRoundsStayInBoundsAndInvalidInputsFail()
    {
        foreach (int first in Enumerable.Range(0, 16)) foreach (int second in Enumerable.Range(0, 16)) foreach (int third in Enumerable.Range(0, 16))
        {
            var cell = VisualRegionGrid.Cell(VisualRegionGrid.Cell(VisualRegionGrid.Cell(VisualRegionGrid.Whole, first), second), third);
            var center = VisualRegionGrid.Center(cell);
            Assert.InRange(center.X, 0, 999); Assert.InRange(center.Y, 0, 999);
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => VisualRegionGrid.Cell(VisualRegionGrid.Whole, 16));
        Assert.Throws<ArgumentOutOfRangeException>(() => VisualRegionGrid.Cell(new(0, 0, 3, 3), 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => VisualRegionGrid.Center(new(-1, 0, 4, 4)));
    }
    private sealed class Handler : HttpMessageHandler
    {
        internal string? Body;
        internal double Scope = .99;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Body = await request.Content!.ReadAsStringAsync(token);
            var probs = Enumerable.Range(0, 16).ToDictionary(i => "item" + i, i => i == 7 ? .98 : 0d);
            probs.Add("none", .02);
            var json = JsonSerializer.Serialize(new { answers = new { candidate = new { choice = "item7", confidence = .99, probabilities = probs }, scope = new { noul = Scope } } });
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }
    [Fact]
    public async Task SelectionRequiresTwoImagesCompleteChoiceAndIndependentScope()
    {
        var handler = new Handler(); using var client = new HttpClient(handler);
        Assert.Equal(7, await DecisionVisualRegion.SelectAsync("click the icon", new byte[] { 1 }, new byte[] { 2 }, "key", CancellationToken.None, client));
        using var sent = JsonDocument.Parse(handler.Body!);
        Assert.Equal(3, sent.RootElement.GetProperty("input").GetArrayLength());
        Assert.Equal(17, sent.RootElement.GetProperty("questions").GetProperty("candidate").GetProperty("criteria").EnumerateObject().Count());
        handler.Scope = .3;
        Assert.Null(await DecisionVisualRegion.SelectAsync("click the icon", new byte[] { 1 }, new byte[] { 2 }, "key", CancellationToken.None, client));
    }
    [Fact]
    public async Task InvalidInputNeverSends()
    {
        var handler = new Handler(); using var client = new HttpClient(handler);
        Assert.Null(await DecisionVisualRegion.SelectAsync(new string('x', 201), new byte[] { 1 }, new byte[] { 2 }, "key", CancellationToken.None, client));
        Assert.Null(await DecisionVisualRegion.SelectAsync("click", Array.Empty<byte>(), new byte[] { 2 }, "key", CancellationToken.None, client));
        Assert.Null(handler.Body);
    }
}
