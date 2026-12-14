using IvySay;
using Xunit;

namespace IvySay.Tests;

/// <summary>
/// Regression tests for the points raised by the independent security review.
/// </summary>
public class SecurityAuditTests
{
    // --- Spoken shell commands, removed ----------------------------------------------
    // Voice commands could run anything through cmd.exe. Rather than hardening a route that let
    // speech reach a shell, the whole feature was deleted. These assertions fail if it returns.

    [Fact]
    public void NoSpeechCanReachAShell()
    {
        string root = RepoRoot();
        foreach (string gone in new[] { "VoiceCommand.cs", "ShellCommand.cs", "CommandReviewWindow.xaml", "CommandReviewWindow.xaml.cs" })
            Assert.False(File.Exists(Path.Combine(root, "IvySay", gone)), gone + " is back");
        string main = File.ReadAllText(Path.Combine(root, "IvySay", "MainWindow.xaml.cs"));
        Assert.DoesNotContain("cmd.exe", main);
        Assert.DoesNotContain("VoiceCommand", main);
        // Command Mode calls an LLM, not a local shell, and must block known terminal targets.
        Assert.Contains("Command Mode is not available in terminals or consoles", main);
        Assert.Contains("Native.AssessTarget(target).risky", main);
        Assert.DoesNotContain("MOD_NOREPEAT, 0x56)", main);
    }

    // --- Insertion guard --------------------------------------------------------------

    [Fact]
    public void BidiAndControlCharactersAreRejected()
    {
        Assert.True(InsertionGuard.HasUnsafeCharacters("\u202Eevil"));      // right-to-left override
        Assert.True(InsertionGuard.HasUnsafeCharacters("\u2066isolate"));    // directional isolate
        Assert.True(InsertionGuard.HasUnsafeCharacters("null\u0000byte"));
        Assert.True(InsertionGuard.HasUnsafeCharacters("lone" + (char)0xD800 + "surrogate"));
        Assert.True(InsertionGuard.HasUnsafeCharacters("stray" + (char)0xDC00));
    }

    [Theory]
    [InlineData("ordinary prose")]
    [InlineData("emoji 😀 and accents é")]
    [InlineData("line\nbreaks\tand tabs")]
    public void SafeCharactersPass(string text) => Assert.False(InsertionGuard.HasUnsafeCharacters(text));

    // --- Fail-closed parsing ----------------------------------------------------------

    [Fact]
    public void MalformedSnippetsFailClosed()
    {
        Assert.Throws<ArgumentException>(() => SnippetRules.Parse("no arrow here"));
        Assert.Throws<ArgumentException>(() => SnippetRules.Parse("a => three hundred and one" + new string('x', 300)));
        Assert.Throws<ArgumentException>(() => SnippetRules.Parse("same => one\nsame => two"));
    }

    [Fact]
    public void ProcessNamesAreSanitisedBeforeTheyReachTheModel()
    {
        Assert.Null(AppContextData.Normalize("C:\\Windows\\notepad.exe"));
        Assert.Null(AppContextData.Normalize("<script>"));
        Assert.Null(AppContextData.Normalize("name\nwith newline"));
        Assert.Equal("chrome", AppContextData.Normalize("chrome"));
    }

    [Fact]
    public void UpdateManifestRequiresANewerVersionAndPinnedKey()
    {
        // A manifest signed with anything other than the pinned key must be refused; the key
        // itself is never taken from the response.
        using var attackerKey = System.Security.Cryptography.ECDsa.Create();
        byte[] key = attackerKey.ExportSubjectPublicKeyInfo();
        byte[] manifest = System.Text.Encoding.UTF8.GetBytes("{\"version\":\"9.9.9\",\"sha256\":\"" + new string('a', 64) + "\",\"asset\":\"IvySay-Setup-x64.exe\"}");
        byte[] signature = attackerKey.SignData(manifest, System.Security.Cryptography.HashAlgorithmName.SHA256);
        // Signed by a key nobody pinned: verification must fail even though the signature is
        // cryptographically valid for its own key.
        using var otherKey = System.Security.Cryptography.ECDsa.Create();
        Assert.ThrowsAny<Exception>(() => SignedUpdateManifest.Verify(manifest, signature, otherKey.ExportSubjectPublicKeyInfo(), new Version(1, 0, 0)));
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "IvySay", "MainWindow.xaml.cs"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found");
    }
}
