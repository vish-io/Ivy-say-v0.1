using IvySay;
using System.Text.RegularExpressions;
using Xunit;

public class SmartSnippetsTests
{
    [Fact] public void OnlyDescriptionsAreSharedAndExpansionIsLocal()
    {
        var smart = new SmartSnippets(new[] { new KeyValuePair<string, string>("meeting <link>", "secret-content-4932") });
        Assert.DoesNotContain("secret-content-4932", smart.PromptData);
        Assert.Contains("meeting &lt;link&gt;", smart.PromptData);
        string marker = Regex.Match(smart.PromptData, "IVYSNIP[A-F0-9]+END").Value;
        Assert.True(smart.TryExpand("Here: " + marker, out string expanded, out bool matched));
        Assert.True(matched); Assert.Equal("Here: secret-content-4932", expanded);
    }
    [Fact] public void InvalidAndRepeatedMarkersFailClosed()
    {
        var smart = new SmartSnippets(new[] { new KeyValuePair<string, string>("link", "private") });
        string marker = Regex.Match(smart.PromptData, "IVYSNIP[A-F0-9]+END").Value;
        Assert.False(smart.TryExpand(marker + " " + marker, out _, out _));
        Assert.False(smart.TryExpand("IVYSNIPBOGUSEND", out _, out _));
        Assert.False(smart.TryExpand("IVYSNIPbroken", out _, out _));
        Assert.True(smart.TryExpand("No match.", out string text, out bool matched));
        Assert.False(matched); Assert.Equal("No match.", text);
    }
}
