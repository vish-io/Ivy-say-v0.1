using System.Security.Cryptography;
using System.Text.Json;
using IvySay;

try
{
    if (args.Length == 1 && args[0] == "self-test")
    {
        using var test = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        byte[] data = JsonSerializer.SerializeToUtf8Bytes(new { version = "1.0.1", sha256 = new string('a', 64), asset = "IvySay-Setup-x64.exe" });
        byte[] signature = test.SignData(data, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        SignedUpdateManifest.Verify(data, signature, test.ExportSubjectPublicKeyInfo(), new Version(1, 0, 0));
        Console.WriteLine("Signer self-test passed."); return 0;
    }
    if (args.Length != 1 || args[0] is not ("validate" or "sign")) throw new ArgumentException("Expected validate or sign.");
    byte[] privateBytes = Convert.FromBase64String(Environment.GetEnvironmentVariable("UPDATE_PRIVATE_KEY") ?? "");
    byte[] publicBytes = Convert.FromBase64String(Environment.GetEnvironmentVariable("UPDATE_PUBLIC_KEY") ?? "");
    try
    {
        using var signer = ECDsa.Create();
        signer.ImportPkcs8PrivateKey(privateBytes, out int read);
        if (read != privateBytes.Length || signer.ExportParameters(false).Curve.Oid.Value != ECCurve.NamedCurves.nistP256.Oid.Value ||
            !CryptographicOperations.FixedTimeEquals(signer.ExportSubjectPublicKeyInfo(), publicBytes)) throw new InvalidOperationException("Update signing keys do not match or are not P-256.");
        if (args[0] == "sign")
        {
            string version = Environment.GetEnvironmentVariable("IVY_VERSION") ?? "";
            string path = Path.Combine("installer", "output", "IvySay-Setup-x64.exe");
            using var stream = File.OpenRead(path);
            string hash = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
            byte[] data = JsonSerializer.SerializeToUtf8Bytes(new { version, sha256 = hash, asset = "IvySay-Setup-x64.exe" });
            byte[] signature = signer.SignData(data, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
            SignedUpdateManifest.Verify(data, signature, publicBytes, new Version(0, 0, 0));
            File.WriteAllBytes(Path.Combine("installer", "output", "IvySay-update.json"), data);
            File.WriteAllBytes(Path.Combine("installer", "output", "IvySay-update.sig"), signature);
        }
        Console.WriteLine("Update signing configuration verified.");
    }
    finally { CryptographicOperations.ZeroMemory(privateBytes); }
    return 0;
}
catch (Exception ex) { Console.Error.WriteLine($"Update signing failed: {ex.GetType().Name}."); return 1; }
