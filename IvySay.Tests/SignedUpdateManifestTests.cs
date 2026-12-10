using System.Security.Cryptography;
using System.Text;
using IvySay;
using Xunit;

public class SignedUpdateManifestTests
{
    [Fact] public void OnlyNewerSignedMetadataAndMatchingPayloadPass()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        byte[] payload = Encoding.UTF8.GetBytes("installer");
        string hash = Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();
        byte[] manifest = Encoding.UTF8.GetBytes($"{{\"version\":\"1.2.3\",\"sha256\":\"{hash}\",\"asset\":\"IvySay-Setup-x64.exe\"}}");
        byte[] signature = key.SignData(manifest, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        var release = SignedUpdateManifest.Verify(manifest, signature, key.ExportSubjectPublicKeyInfo(), new Version(1, 2, 2));
        Assert.True(SignedUpdateManifest.VerifyPayload(new MemoryStream(payload), release));
        Assert.False(SignedUpdateManifest.VerifyPayload(new MemoryStream(Encoding.UTF8.GetBytes("changed")), release));
        Assert.Throws<InvalidDataException>(() => SignedUpdateManifest.Verify(manifest, signature, key.ExportSubjectPublicKeyInfo(), new Version(1, 2, 3)));
        manifest[15] ^= 1;
        Assert.Throws<InvalidDataException>(() => SignedUpdateManifest.Verify(manifest, signature, key.ExportSubjectPublicKeyInfo(), new Version(1, 0, 0)));
    }
    [Fact] public void RejectsWrongKeyAndDuplicateFields()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var wrongKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        byte[] manifest = Encoding.UTF8.GetBytes("{\"version\":\"1.0.1\",\"version\":\"9.0.0\",\"asset\":\"IvySay-Setup-x64.exe\",\"sha256\":\"" + new string('a', 64) + "\"}");
        byte[] signature = key.SignData(manifest, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        Assert.Throws<InvalidDataException>(() => SignedUpdateManifest.Verify(manifest, signature, wrongKey.ExportSubjectPublicKeyInfo(), new Version(1, 0, 0)));
        Assert.Throws<InvalidDataException>(() => SignedUpdateManifest.Verify(manifest, signature, key.ExportSubjectPublicKeyInfo(), new Version(1, 0, 0)));
    }
}
