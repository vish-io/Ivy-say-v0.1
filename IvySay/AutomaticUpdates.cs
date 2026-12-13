using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace IvySay;

// No credentials or dictated content are sent. A pinned key, not GitHub's response,
// authorizes each installer. Development/portable builds without a key do nothing.
internal sealed class AutomaticUpdates : IDisposable
{
    // The list endpoint, not /releases/latest: "latest" is the most recent non-prerelease
    // by creation time and can lag behind a release that was just published, which is what
    // made a fresh release invisible to the app for a while. The list is already ordered
    // newest first, so the first usable entry is the newest usable release.
    private const string Api = "https://api.github.com/repos/vish-io/Ivy-say-v0.1/releases?per_page=10";
    private const long MaxInstallerBytes = 200L * 1024 * 1024;
    private readonly HttpClient client = new(new HttpClientHandler { AllowAutoRedirect = true, MaxAutomaticRedirections = 5 }) { Timeout = TimeSpan.FromMinutes(3) };
    internal sealed record Staged(string Path, string Directory, string Sha256, Version Version);
    private readonly byte[]? publicKey;
    private readonly Version current;
    private readonly string? installDir;
    public bool Enabled => publicKey != null && installDir != null;
    public Version CurrentVersion => current;
    // Clears the back-off marker so a deliberate manual check can retry immediately.
    public static void ClearFailure()
    {
        try { File.Delete(FailurePath); } catch { }
    }
    private static string FailurePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IvySay", "update-failed");
    public static bool HasRecentFailure()
    {
        try { return File.Exists(FailurePath) && File.GetLastWriteTimeUtc(FailurePath) > DateTime.UtcNow.AddHours(-24); }
        catch { return true; } // Do not restart repeatedly if the state cannot be checked.
    }
    public AutomaticUpdates()
    {
        client.DefaultRequestHeaders.UserAgent.ParseAdd("IvySay-Updater/1.0");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        string? key = typeof(AutomaticUpdates).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "UpdatePublicKey")?.Value;
        try { if (!string.IsNullOrWhiteSpace(key)) publicKey = Convert.FromBase64String(key); } catch (FormatException) { }
        Version v = typeof(AutomaticUpdates).Assembly.GetName().Version ?? new Version(0, 0, 0);
        current = new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        // Only the supported per-user installation is eligible. Do not replace portable builds.
        string expected = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Ivy Say");
        string? executable = Environment.ProcessPath;
        if (executable != null && string.Equals(Path.GetFullPath(executable), Path.Combine(expected, "IvySay.exe"), StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(expected, "unins000.exe"))) installDir = expected;
    }
    private async Task<byte[]> ReadBoundedAsync(string url, int max, CancellationToken token)
    {
        using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        if (response.RequestMessage?.RequestUri?.Scheme != Uri.UriSchemeHttps || response.Content.Headers.ContentLength > max) throw new InvalidDataException("Invalid update response.");
        await using var input = await response.Content.ReadAsStreamAsync(token);
        using var output = new MemoryStream(); byte[] buffer = new byte[8192];
        while (true) { int n = await input.ReadAsync(buffer, token); if (n == 0) break; if (output.Length + n > max) throw new InvalidDataException("Update response is too large."); output.Write(buffer, 0, n); }
        return output.ToArray();
    }
    // Why the last automatic check produced nothing, in words a user can act on. A check
    // that silently reports "up to date" for every failure is what let five broken releases
    // look healthy, so the reason is kept and shown in Settings.
    public string? LastProblem { get; private set; }
    public bool LastCheckSucceeded { get; private set; }
    public async Task<Staged?> CheckAsync(CancellationToken token)
    {
        LastProblem = null; LastCheckSucceeded = false;
        if (!Enabled) { LastProblem = "This build has no update key, so it cannot check for updates."; return null; }
        if (HasRecentFailure()) { LastProblem = "The last installation failed, so automatic retries are paused for 24 hours."; return null; }
        byte[] metadata;
        try { metadata = await ReadBoundedAsync(Api, 256 * 1024, token); }
        catch (HttpRequestException) { LastProblem = "GitHub could not be reached. Check your connection; Ivy Say keeps working."; throw; }
        catch (TaskCanceledException) { LastProblem = "The update check timed out. Ivy Say keeps working."; throw; }
        using var document = JsonDocument.Parse(metadata);
        if (document.RootElement.ValueKind != JsonValueKind.Array) { LastProblem = "GitHub returned an unexpected response."; return null; }
        string? tag = null;
        foreach (var entry in document.RootElement.EnumerateArray())
        {
            if (entry.TryGetProperty("prerelease", out var pre) && pre.ValueKind == JsonValueKind.True) continue;
            if (entry.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True) continue;
            if (entry.TryGetProperty("tag_name", out var name) && name.GetString() is { } value) { tag = value; break; }
        }
        if (tag == null || !Regex.IsMatch(tag, @"^v(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)))
        {
            LastProblem = "The latest release does not have a version this build understands.";
            return null;
        }
        // Newest release first. If it is older than or equal to this build, nothing is newer.
        if (!Version.TryParse(tag[1..], out var newest) || newest <= current) { LastCheckSucceeded = true; return null; }
        string root = "https://github.com/vish-io/Ivy-say-v0.1/releases/download/" + tag + "/";
        // Construct fixed URLs instead of trusting URLs from release metadata.
        byte[] manifest = await ReadBoundedAsync(root + "IvySay-update.json", 4096, token);
        byte[] signature = await ReadBoundedAsync(root + "IvySay-update.sig", 80, token);
        // Verify against 0.0.0: the "is it newer" decision was already made from the release
        // list, and a manifest that describes this very version must not throw.
        var release = SignedUpdateManifest.Verify(manifest, signature, publicKey!, new Version(0, 0, 0));
        if (release.Version.ToString() != tag[1..]) throw new InvalidDataException("Release version mismatch.");
        string dir = Path.Combine(Path.GetTempPath(), "IvySay-update-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir); string file = Path.Combine(dir, "IvySay-Setup-x64.exe");
        try
        {
            using var response = await client.GetAsync(root + "IvySay-Setup-x64.exe", HttpCompletionOption.ResponseHeadersRead, token);
            response.EnsureSuccessStatusCode();
            if (response.RequestMessage?.RequestUri?.Scheme != Uri.UriSchemeHttps || response.Content.Headers.ContentLength > MaxInstallerBytes) throw new InvalidDataException("Invalid installer response.");
            await using var source = await response.Content.ReadAsStreamAsync(token);
            await using (var target = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
            {
                byte[] buffer = new byte[81920]; long length = 0;
                while (true) { int n = await source.ReadAsync(buffer, token); if (n == 0) break; length += n; if (length > MaxInstallerBytes) throw new InvalidDataException("Installer too large."); await target.WriteAsync(buffer.AsMemory(0, n), token); }
            }
            using (var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read)) if (!SignedUpdateManifest.VerifyPayload(input, release)) throw new InvalidDataException("Installer hash mismatch.");
            return new Staged(file, dir, release.Sha256, release.Version);
        }
        catch { DeleteStage(dir); throw; }
    }
    public static void DeleteStage(string directory) { try { Directory.Delete(directory, true); } catch { } }
    // Start a separate built-in Windows process which waits for Ivy to exit. It checks
    // the digest again while holding a read-only file lock and never elevates privileges.
    internal sealed record Helper(string CommitPath, string CancelPath)
    {
        public void Commit() => File.WriteAllText(CommitPath, "go");
        public void Cancel() { try { File.WriteAllText(CancelPath, "cancel"); } catch { } }
    }
    public async Task<Helper> PrepareApplyAsync(Staged staged, CancellationToken token)
    {
        if (installDir == null || publicKey == null) throw new InvalidOperationException("Updates are not configured.");
        string powershell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");
        const string script = """
            $ErrorActionPreference = 'Stop'
            [IO.File]::WriteAllText($env:IVY_READY, 'ready')
            $p = Get-Process -Id ([int]$env:IVY_PARENT) -ErrorAction SilentlyContinue
            if ($p) {
              $deadline = [DateTime]::UtcNow.AddSeconds(120)
              while (!$p.WaitForExit(500)) {
                if ((Test-Path -LiteralPath $env:IVY_CANCEL) -or [DateTime]::UtcNow -ge $deadline) { exit 1 }
              }
            }
            if (!(Test-Path -LiteralPath $env:IVY_COMMIT)) { exit 1 }
            $mutex = [System.Threading.Mutex]::new($false, 'Local\IvySay.SingleInstance')
            $held = $false
            $failed = $false
            try {
              try { $held = $mutex.WaitOne(0) } catch [System.Threading.AbandonedMutexException] { $held = $true }
              if (!$held) { exit 1 }
              $file = [System.IO.File]::Open($env:IVY_INSTALLER, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::Read)
              try {
                $sha = [System.Security.Cryptography.SHA256]::Create()
                try { $hash = [BitConverter]::ToString($sha.ComputeHash($file)).Replace('-', '').ToLowerInvariant() } finally { $sha.Dispose() }
                if ($hash -ne $env:IVY_SHA256) { throw 'Installer verification failed.' }
                $args = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/SP-', ('/DIR="' + $env:IVY_DIR + '"'))
                $setup = Start-Process -FilePath $env:IVY_INSTALLER -ArgumentList $args -Wait -PassThru
                if ($setup.ExitCode -ne 0) { throw 'Installation failed.' }
                Remove-Item -LiteralPath $env:IVY_FAILURE -Force -ErrorAction SilentlyContinue
              } finally { $file.Dispose() }
            } catch { $failed = $true } finally {
              if ($failed) { try { [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($env:IVY_FAILURE)) | Out-Null; [IO.File]::WriteAllText($env:IVY_FAILURE, 'Installation failed; retry after 24 hours.') } catch { } }
              if ($held) { $mutex.ReleaseMutex() }; $mutex.Dispose()
              # Always bring Ivy back: a failed install must never leave it closed.
              # If another instance already started, it holds the mutex and we exit quietly.
              if (!$held) { exit 1 }
              if (Test-Path -LiteralPath $env:IVY_EXE) { Start-Process -FilePath $env:IVY_EXE -ArgumentList '--startup' }
              try { Remove-Item -LiteralPath $env:IVY_STAGE -Recurse -Force -ErrorAction SilentlyContinue } catch { }
            }
            """;
        string id = Guid.NewGuid().ToString("N");
        string ready = Path.Combine(staged.Directory, id + ".ready"), commit = Path.Combine(staged.Directory, id + ".commit"), cancel = Path.Combine(staged.Directory, id + ".cancel");
        var start = new ProcessStartInfo(powershell) { UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add("-NoProfile"); start.ArgumentList.Add("-NonInteractive"); start.ArgumentList.Add("-EncodedCommand"); start.ArgumentList.Add(Convert.ToBase64String(Encoding.Unicode.GetBytes(script)));
        start.Environment["IVY_PARENT"] = Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        start.Environment["IVY_INSTALLER"] = staged.Path; start.Environment["IVY_SHA256"] = staged.Sha256; start.Environment["IVY_DIR"] = installDir;
        start.Environment["IVY_EXE"] = Path.Combine(installDir, "IvySay.exe"); start.Environment["IVY_STAGE"] = staged.Directory;
        start.Environment["IVY_FAILURE"] = FailurePath;
        start.Environment["IVY_READY"] = ready; start.Environment["IVY_COMMIT"] = commit; start.Environment["IVY_CANCEL"] = cancel;
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start updater.");
        try
        {
            for (int i = 0; i < 50; i++)
            {
                token.ThrowIfCancellationRequested();
                if (File.Exists(ready)) return new Helper(commit, cancel);
                if (process.HasExited) throw new InvalidOperationException("Updater could not start.");
                await Task.Delay(100, token);
            }
            throw new TimeoutException("Updater did not start.");
        }
        catch { try { File.WriteAllText(cancel, "cancel"); } catch { } throw; }
    }
    [StructLayout(LayoutKind.Sequential)] private struct LastInputInfo { public uint Size; public uint Tick; }
    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInputInfo info);
    // How long the whole system must be untouched before Ivy Say replaces itself.
    //
    // This was one full minute, polled every fifteen seconds, and it is why updates reached some
    // users and not others: a person who types, dictates or moves the mouse more often than once
    // a minute never presents a qualifying moment, so the app kept a verified installer staged and
    // never used it. Reported as "it never updates automatically". The install is guarded against
    // interruption by the checks in UpdatePolicy; this threshold only decides when replacing the
    // app underneath the user is polite. Fifteen seconds is long enough not to grab the machine
    // mid-keystroke and short enough that an ordinary pause qualifies.
    public const int IdleThresholdSeconds = 15;
    public static bool UserIdle() => UserIdle(IdleThresholdSeconds);
    // Seconds since the last input of any kind, or null when Windows cannot say.
    public static int? IdleSeconds()
    {
        var info = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
        if (!GetLastInputInfo(ref info)) return null;
        return (int)Math.Min(int.MaxValue, unchecked((uint)Environment.TickCount - info.Tick) / 1000u);
    }
    // Overload so the threshold can be varied in one place if a machine needs it.
    public static bool UserIdle(int thresholdSeconds) => IdleSeconds() is { } seconds && seconds >= thresholdSeconds;
    public void Dispose() => client.Dispose();
}
