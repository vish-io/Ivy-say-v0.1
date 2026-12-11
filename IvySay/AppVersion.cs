using System.Reflection;

namespace IvySay;

// The running version and the source commit it was built from, in one place, so every
// surface that shows a build stamp — Settings, the pill menu, the tray tooltip — agrees.
internal static class AppVersion
{
    public static string Short { get; } = typeof(AppVersion).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    public static string Build { get; } = ReadBuildCommit();

    // "1.0.9 (build abc12345)"; the commit is omitted when a build was not stamped.
    public static string Stamp => Build.Length == 0 ? Short : $"{Short} (build {Build})";

    private static string ReadBuildCommit()
    {
        string? commit = typeof(AppVersion).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "BuildCommit")?.Value;
        if (string.IsNullOrWhiteSpace(commit) || commit == "unknown") return "";
        return commit.Length > 8 ? commit[..8] : commit;
    }
}
