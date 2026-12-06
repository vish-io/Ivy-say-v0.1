using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace IvySay;

// Verification primitive only; the application does not yet download or install updates.
// The public key must be pinned in the installed app, never obtained from the manifest.
internal static class SignedUpdateManifest
{
    internal sealed record Release(Version Version, string Sha256);
    public static Release Verify(ReadOnlySpan<byte> manifest, ReadOnlySpan<byte> signature, ReadOnlySpan<byte> pinnedKey, Version currentVersion)
    {
        if (manifest.Length is 0 or > 4096 || signature.Length is 0 or > 80 || pinnedKey.Length is 0 or > 256)
            throw new InvalidDataException("Invalid update metadata size.");
        using var key = ECDsa.Create();
        try
        {
            key.ImportSubjectPublicKeyInfo(pinnedKey, out int read);
            if (read != pinnedKey.Length || key.KeySize != 256 || !key.VerifyData(manifest, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence))
                throw new InvalidDataException("Update signature is invalid.");
        }
        catch (CryptographicException ex) { throw new InvalidDataException("Update signature or key is invalid.", ex); }
        using var doc = JsonDocument.Parse(manifest.ToArray());
        if (doc.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Invalid update metadata.");
        var props = doc.RootElement.EnumerateObject().ToArray();
        if (props.Length != 3 || props.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != 3 || props.Any(p => p.Name is not ("version" or "sha256" or "asset")))
            throw new InvalidDataException("Invalid update metadata fields.");
        if (props.Any(p => p.Value.ValueKind != JsonValueKind.String)) throw new InvalidDataException("Invalid update metadata values.");
        string version = doc.RootElement.GetProperty("version").GetString()!;
        string hash = doc.RootElement.GetProperty("sha256").GetString()!;
        string asset = doc.RootElement.GetProperty("asset").GetString()!;
        if (!Regex.IsMatch(version, @"^(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)) ||
            !Version.TryParse(version, out var parsed) || parsed <= currentVersion ||
            !Regex.IsMatch(hash, @"^[0-9a-f]{64}$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)) || asset != "IvySay-Setup-x64.exe")
            throw new InvalidDataException("Update metadata is invalid or not newer.");
        return new Release(parsed, hash);
    }
    public static bool VerifyPayload(Stream payload, Release release)
    {
        byte[] expected = Convert.FromHexString(release.Sha256);
        byte[] actual = SHA256.HashData(payload);
        return CryptographicOperations.FixedTimeEquals(expected, actual);
    }
}
