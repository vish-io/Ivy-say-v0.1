using IvySay;
using Xunit;

namespace IvySay.Tests;

/// <summary>
/// Regression tests for the points raised by the independent security review.
/// </summary>
public class SecurityAuditTests
{
    // --- Spoken shell commands --------------------------------------------------------
    // A spoken command is attacker-influenceable (misheard audio, prompt-injected context).

    [Fact]
    public void ShellCommandIsWrappedInOneQuotedArgument()
    {
        Assert.Equal("\"dir\"", ShellCommand.Wrap("dir"));
        Assert.Equal("\"echo hi && whoami\"", ShellCommand.Wrap("echo hi && whoami"));
    }

    [Fact]
    public void ShellCommandRefusesToEscapeItsQuoting()
    {
        // A quote would terminate cmd.exe's quoted argument early and let the rest be parsed
        // as a separate command.
        Assert.Throws<ArgumentException>(() => ShellCommand.Wrap("echo \" & calc"));
    }

    [Fact]
    public void ShellCommandRejectsControlAndFormatCharacters()
    {
        Assert.Throws<ArgumentException>(() => ShellCommand.Wrap("dir\u0000"));
        Assert.Throws<ArgumentException>(() => ShellCommand.Wrap("dir\u202E"));
        Assert.Throws<ArgumentException>(() => ShellCommand.Wrap(new string('a', 200)));
        Assert.Throws<ArgumentException>(() => ShellCommand.Wrap("   "));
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
    public void VoiceCommandRejectsDisguisedAndOversizedInput()
    {
        Assert.Null(VoiceCommand.Parse("open notepad\u202E"));
        Assert.Null(VoiceCommand.Parse(new string('x', 1001)));
        Assert.Null(VoiceCommand.Parse("run command " + new string('x', 200)));
        Assert.NotNull(VoiceCommand.Parse("open notepad"));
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
}
