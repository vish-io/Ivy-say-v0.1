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
    private const string Api = "https://api.github.com/repos/vish-io/Ivy-say-v0.1/releases?per_page=100&page=";
    internal const string RetryPausedProblem = "The last installation failed, so automatic retries are paused for 24 hours.";
    private const long MaxInstallerBytes = 200L * 1024 * 1024;
    private readonly HttpClient client;
    private readonly TimeSpan checkTimeout = TimeSpan.FromMinutes(3);
    private readonly Func<bool> recentFailure = HasRecentFailure;
    internal sealed record Staged(string Path, string Directory, string Sha256, Version Version);
    private readonly byte[]? publicKey;
    private readonly Version current;
    private readonly string? installDir;
    public bool Enabled => publicKey != null && installDir != null;
    public Version CurrentVersion => current;
    public string DisabledReason => publicKey == null
        ? "This build has no update key. Install an official updater-enabled release."
        : "This copy is not a recognized per-user installation. Reinstall the official release.";
    // Clears the back-off marker so a deliberate manual check can retry immediately.
    public static void ClearFailure()
    {
        try { File.Delete(FailurePath); } catch { }
    }
    public static void RecordFailure()
    {
        try { Directory.CreateDirectory(Path.GetDirectoryName(FailurePath)!); File.WriteAllText(FailurePath, "Update could not start; retry after 24 hours."); } catch { }
    }
    public static string? PersistedFailureProblem()
    {
        try
        {
            if (!HasRecentFailure()) return null;
            return File.ReadAllText(FailurePath).Trim() switch
            {
                "verification" => "The installer failed verification and was not run.",
                "permissions" => "Windows denied access during the update.",
                "restart" => "Ivy Say could not restart after the update. Check the installed version before trying again.",
                _ => "The update installation could not be confirmed."
            };
        }
        catch { return "The update failure state could not be read."; }
    }
    private static string FailurePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IvySay", "update-failed");
    public static bool HasRecentFailure()
    {
        try { return File.Exists(FailurePath) && File.GetLastWriteTimeUtc(FailurePath) > DateTime.UtcNow.AddHours(-24); }
        catch { return true; } // Do not restart repeatedly if the state cannot be checked.
    }
    public AutomaticUpdates()
    {
        client = new(new HttpClientHandler { AllowAutoRedirect = true, MaxAutomaticRedirections = 5 }) { Timeout = TimeSpan.FromMinutes(3) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("IvySay-Updater/1.0");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        string? key = typeof(AutomaticUpdates).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "UpdatePublicKey")?.Value;
        try { if (!string.IsNullOrWhiteSpace(key)) publicKey = Convert.FromBase64String(key); } catch (FormatException) { }
        Version v = typeof(AutomaticUpdates).Assembly.GetName().Version ?? new Version(0, 0, 0);
        current = new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        // Only the supported per-user installation is eligible. Do not replace portable builds.
        string expected = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Ivy Say");
        string? executable = Environment.ProcessPath;
        if (executable != null)
        {
            string? actualDir = Path.GetDirectoryName(Path.GetFullPath(executable));
            bool expectedInstall = actualDir != null && string.Equals(actualDir, expected, StringComparison.OrdinalIgnoreCase);
            bool registeredInstall = false;
            try
            {
                using var uninstall = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\{A195A145-C0AC-4978-A216-4955E98DD021}_is1");
                string? location = uninstall?.GetValue("InstallLocation") as string;
                registeredInstall = actualDir != null && !string.IsNullOrWhiteSpace(location) &&
                    string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(location)), Path.TrimEndingDirectorySeparator(actualDir), StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or System.Security.SecurityException or NotSupportedException) { }
            if (actualDir != null && (expectedInstall || registeredInstall) &&
                string.Equals(Path.GetFileName(executable), "IvySay.exe", StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(actualDir, "unins000.exe"))) installDir = actualDir;
        }
    }
    // Test seam: no real HTTP, registry, installed app, or live failure marker required.
    internal AutomaticUpdates(HttpClient client, byte[] key, Version current, string installDir, TimeSpan timeout, Func<bool> recentFailure)
    {
        this.client = client; publicKey = key; this.current = current; this.installDir = installDir;
        checkTimeout = timeout; this.recentFailure = recentFailure;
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
    private string checkPhase = "check";
    internal static string PhaseProblem(string phase, bool timeout = false) => phase switch
    {
        "download" => timeout ? "The update download timed out. Check your connection and try again." : "The update download failed. Check your connection and try again.",
        "verification" => "Update verification failed. Nothing was installed; try again or use the official release.",
        "permissions" => "Windows denied access to update files. Check permissions and try again or use the official release.",
        _ => timeout ? "The update check timed out. Ivy Say keeps working." : "The update check failed. Check your connection and try again."
    };
    public async Task<Staged?> CheckAsync(CancellationToken token, Version? alreadyStaged = null)
    {
        LastProblem = null; LastCheckSucceeded = false; checkPhase = "check";
        if (!Enabled) { LastProblem = DisabledReason; return null; }
        if (recentFailure()) { LastProblem = RetryPausedProblem; return null; }
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(checkTimeout); // Covers response bodies as well as headers.
        try { return await CheckCoreAsync(deadline.Token, alreadyStaged); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (OperationCanceledException) { LastProblem = PhaseProblem(checkPhase, true); return null; }
        catch (UnauthorizedAccessException) { LastProblem = PhaseProblem("permissions"); return null; }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        { LastProblem = PhaseProblem(checkPhase); return null; }
    }

    private async Task<Staged?> CheckCoreAsync(CancellationToken token, Version? alreadyStaged)
    {
        Version? newest = null;
        bool completed = false;
        for (int page = 1; page <= UpdateReleaseSelection.MaxPages; page++)
        {
            byte[] metadata = await ReadBoundedAsync(Api + page.ToString(System.Globalization.CultureInfo.InvariantCulture), 8 * 1024 * 1024, token);
            var parsed = UpdateReleaseSelection.ParsePage(metadata);
            if (parsed.Highest != null && (newest == null || parsed.Highest > newest)) newest = parsed.Highest;
            if (parsed.Count < UpdateReleaseSelection.PageSize) { completed = true; break; }
        }
        if (!completed) throw new InvalidDataException("Release list exceeds the supported page limit.");
        if (newest == null) throw new InvalidDataException("No valid stable release found.");
        if (newest <= current || (alreadyStaged != null && newest <= alreadyStaged)) { LastCheckSucceeded = true; return null; }
        string tag = "v" + newest.ToString();
        string root = "https://github.com/vish-io/Ivy-say-v0.1/releases/download/" + tag + "/";
        // Construct fixed URLs instead of trusting URLs from release metadata.
        checkPhase = "download";
        byte[] manifest = await ReadBoundedAsync(root + "IvySay-update.json", 4096, token);
        byte[] signature = await ReadBoundedAsync(root + "IvySay-update.sig", 80, token);
        // Verify against 0.0.0: the "is it newer" decision was already made from the release
        // list, and a manifest that describes this very version must not throw.
        checkPhase = "verification";
        var release = SignedUpdateManifest.Verify(manifest, signature, publicKey!, new Version(0, 0, 0));
        if (release.Version.ToString() != tag[1..]) throw new InvalidDataException("Release version mismatch.");
        checkPhase = "download";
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
            checkPhase = "verification";
            using (var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read)) if (!SignedUpdateManifest.VerifyPayload(input, release)) throw new InvalidDataException("Installer hash mismatch.");
            LastCheckSucceeded = true;
            return new Staged(file, dir, release.Sha256, release.Version);
        }
        catch { DeleteStage(dir); throw; }
    }
    // Temp files can be removed by Windows or security software between checks.
    internal static bool StageExists(Staged? staged) => staged != null && File.Exists(staged.Path);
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
            $phase = 'verification'
            try {
              try { $held = $mutex.WaitOne(0) } catch [System.Threading.AbandonedMutexException] { $held = $true }
              if (!$held) { exit 1 }
              $file = [System.IO.File]::Open($env:IVY_INSTALLER, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::Read)
              try {
                $sha = [System.Security.Cryptography.SHA256]::Create()
                try { $hash = [BitConverter]::ToString($sha.ComputeHash($file)).Replace('-', '').ToLowerInvariant() } finally { $sha.Dispose() }
                if ($hash -ne $env:IVY_SHA256) { throw 'Installer verification failed.' }
                $phase = 'installation'
                $args = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/SP-', ('/DIR="' + $env:IVY_DIR + '"'))
                $setup = Start-Process -FilePath $env:IVY_INSTALLER -ArgumentList $args -Wait -PassThru
                if ($setup.ExitCode -ne 0) { throw 'Installation failed.' }
                Remove-Item -LiteralPath $env:IVY_FAILURE -Force -ErrorAction SilentlyContinue
              } finally { $file.Dispose() }
            } catch [System.UnauthorizedAccessException] { $failed = $true; $phase = 'permissions' }
              catch { $failed = $true } finally {
              if ($failed) { try { [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($env:IVY_FAILURE)) | Out-Null; [IO.File]::WriteAllText($env:IVY_FAILURE, $phase) } catch { } }
              if ($held) { $mutex.ReleaseMutex() }; $mutex.Dispose()
              # Always bring Ivy back: a failed install must never leave it closed.
              # If another instance already started, it holds the mutex and we exit quietly.
              if (!$held) { exit 1 }
              try {
                if (!(Test-Path -LiteralPath $env:IVY_EXE)) { throw 'Application missing' }
                Start-Process -FilePath $env:IVY_EXE -ArgumentList '--startup'
              } catch {
                try { [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($env:IVY_FAILURE)) | Out-Null; [IO.File]::WriteAllText($env:IVY_FAILURE, 'restart') } catch { }
              }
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
    // See UpdatePolicy.IdleThresholdSeconds for why this is fifteen seconds and not sixty.
    public static bool UserIdle() => UserIdle(UpdatePolicy.IdleThresholdSeconds);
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
