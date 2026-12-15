using System.IO;
using System.Security.Cryptography;
using System.Text;
namespace IvySay;
internal static class GoogleKeyStore
{
    private static readonly string PathName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IvySay", "google-decision.key");
    internal static bool Exists => File.Exists(PathName);
    internal static void Save(string key)
    {
        var bytes = Encoding.UTF8.GetBytes(key);
        try
        {
            var encrypted = ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser);
            DictationHistory.EnsurePrivateDirectory(Path.GetDirectoryName(PathName)!);
            string temp = PathName + ".tmp";
            try { File.WriteAllBytes(temp, encrypted); File.Move(temp, PathName, true); }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }
    internal static string Load()
    {
        byte[] bytes = ProtectedData.Unprotect(File.ReadAllBytes(PathName), null, DataProtectionScope.CurrentUser);
        try { return Encoding.UTF8.GetString(bytes); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }
    internal static void Delete() { if (File.Exists(PathName)) File.Delete(PathName); }
}
