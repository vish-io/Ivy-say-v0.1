using System.Net;
using System.Net.Http;
using System.Text;
using IvySay;
using Xunit;

public class DecisionControlSelectionTests
{
    private const string Valid = """
        {"answers":{"candidate":{"choice":"item0","confidence":0.98,"probabilities":{"item0":0.97,"item1":0.02,"none":0.01}},"scope":{"noul":0.98}}}
        """;
    [Fact]
    public void OnlyValidConfidentCompleteSelectionIsAccepted()
    {
        Assert.Equal(0, DecisionControlSelection.Parse(Valid, 2));
        Assert.Null(DecisionControlSelection.Parse(Valid.Replace("item0\",\"confidence", "none\",\"confidence"), 2));
        Assert.Null(DecisionControlSelection.Parse(Valid.Replace("0.98", "0.30"), 2));
        Assert.Null(DecisionControlSelection.Parse(Valid.Replace("0.97", "0.60"), 2));
        Assert.Null(DecisionControlSelection.Parse(Valid.Replace(",\"none\":0.01", ""), 2));
        Assert.Null(DecisionControlSelection.Parse(Valid, 1));
        Assert.Null(DecisionControlSelection.Parse("{}", 2));
    }
    private sealed class Handler : HttpMessageHandler
    {
        internal string? Body;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Body = await request.Content!.ReadAsStringAsync(token);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Valid, Encoding.UTF8, "application/json") };
        }
    }
    [Fact]
    public async Task SelectionBatchesScopeScreenshotAndDynamicControls()
    {
        var handler = new Handler();
        using var client = new HttpClient(handler);
        var options = new[] { new DecisionControlSelection.Option("Save", "press", 21, 90), new DecisionControlSelection.Option("Settings", "select", 40, 90) };
        Assert.Equal(0, await DecisionControlSelection.SelectAsync("press Save", new byte[] { 1, 2, 3 }, options, "key", CancellationToken.None, client));
        Assert.Contains("Save", handler.Body);
        Assert.Contains("image/png", handler.Body);
        Assert.Contains("scope", handler.Body);
        Assert.Contains("none", handler.Body);
    }
}

public class ExpandedControlActionTests
{
    [Theory]
    [InlineData(5, "open_link", "open", "link")]
    [InlineData(6, "select_list_item", "select", "list item")]
    [InlineData(7, "expand_combo_box", "expand", "combo box")]
    [InlineData(8, "collapse_combo_box", "collapse", "combo box")]
    [InlineData(9, "expand_tree_item", "expand", "tree item")]
    [InlineData(10, "collapse_tree_item", "collapse", "tree item")]
    [InlineData(0, "press", "press", "button")]
    [InlineData(1, "select", "select", "tab")]
    [InlineData(2, "check", "check", "checkbox")]
    [InlineData(3, "uncheck", "uncheck", "checkbox")]
    public void LocalKindsBindDecisionAndApprovalLabels(int value, string action, string verb, string type)
    {
        var kind = (UiActionKind)value;
        Assert.Equal(action, ControlActionLabels.DecisionAction(kind));
        Assert.Equal(verb, ControlActionLabels.Verb(kind));
        Assert.Equal(type, ControlActionLabels.Type(kind));
    }
    [Theory]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(-1, false)]
    [InlineData(999, false)]
    public void ExpansionRejectsLeafPartialAndUnknownStates(int state, bool allowed)
    {
        Assert.Equal(allowed, ExpansionPolicy.IsActionable(state));
    }
    [Fact]
    public void TypingAndUnknownActionsCannotBecomeControlCandidates()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ControlActionLabels.DecisionAction(UiActionKind.Type));
        Assert.Throws<ArgumentOutOfRangeException>(() => ControlActionLabels.DecisionAction((UiActionKind)999));
    }
    private sealed class Handler : HttpMessageHandler
    {
        internal string? Body;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Body = await request.Content!.ReadAsStringAsync(token);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""
                {"answers":{"candidate":{"choice":"item0","confidence":0.99,"probabilities":{"item0":0.97,"item1":0.02,"none":0.01}},"scope":{"noul":0.99}}}
                """, Encoding.UTF8, "application/json") };
        }
    }
    [Fact]
    public async Task ExpansionOptionsHaveDistinctKindsAndRequireScope()
    {
        var handler = new Handler();
        using var client = new HttpClient(handler);
        var options = new[] {
            new DecisionControlSelection.Option("Projects", ControlActionLabels.DecisionAction(UiActionKind.ExpandTreeItem), 20, 60),
            new DecisionControlSelection.Option("Projects", ControlActionLabels.DecisionAction(UiActionKind.CollapseTreeItem), 20, 60)
        };
        Assert.Equal(0, await DecisionControlSelection.SelectAsync("expand Projects", new byte[] { 1 }, options, "key", CancellationToken.None, client));
        Assert.Contains("expand_tree_item", handler.Body);
        Assert.Contains("collapse_tree_item", handler.Body);
        Assert.Contains("scope", handler.Body);
        Assert.Null(DecisionControlSelection.Parse("""
            {"answers":{"candidate":{"choice":"item0","confidence":0.99,"probabilities":{"item0":0.97,"item1":0.02,"none":0.01}},"scope":{"noul":0.2}}}
            """, 2));
    }
    [Fact]
    public async Task NewKindsAreTransmittedAsBoundedOptionsNotProviderCommands()
    {
        var handler = new Handler();
        using var client = new HttpClient(handler);
        var options = new[] {
            new DecisionControlSelection.Option("Details", ControlActionLabels.DecisionAction(UiActionKind.OpenLink), 30, 60),
            new DecisionControlSelection.Option("Project", ControlActionLabels.DecisionAction(UiActionKind.SelectItem), 50, 80)
        };
        Assert.Equal(0, await DecisionControlSelection.SelectAsync("open the Details link", new byte[] { 1 }, options, "key", CancellationToken.None, client));
        Assert.Contains("open_link", handler.Body);
        Assert.Contains("select_list_item", handler.Body);
        Assert.Contains("scope", handler.Body);
        Assert.Contains("none", handler.Body);
        handler.Body = null;
        var invalid = new[] { new DecisionControlSelection.Option("Details", "run_command", 1, 1) };
        Assert.Null(await DecisionControlSelection.SelectAsync("open Details", new byte[] { 1 }, invalid, "key", CancellationToken.None, client));
        Assert.Null(handler.Body);
    }
}
