using System.IO;
using System.Text.RegularExpressions;
using IvySay;
using Xunit;

namespace IvySay.Tests;

/// <summary>
/// A2 — the failed recording is memory-only. RT-16 asks for a scan of <c>%LOCALAPPDATA%\IvySay</c>
/// and <c>%TEMP%</c> before and after a simulated failure; the rest of these tests keep the promise
/// from coming back: no disk API in the retry code, no audio in diagnostics or crash reports, no
/// history entry for a retried dictation, and an offer that is genuinely reachable.
/// </summary>
public class FailedAudioPrivacyTests
{
    private static readonly string[] AudioExtensions = { ".wav", ".ogg", ".opus", ".pcm", ".flac", ".mp3", ".m4a", ".wma", ".aiff" };

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "IvySay", "MainWindow.xaml.cs")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found");
    }

    private static string Read(string relativePath) => File.ReadAllText(Path.Combine(RepoRoot(), relativePath));

    private static string AppFolder() => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IvySay");

    private static HashSet<string> Scan(IEnumerable<string> folders)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string folder in folders)
        {
            try { if (Directory.Exists(folder)) foreach (string file in Directory.EnumerateFiles(folder, "*", options)) files.Add(file); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return files;
    }

    private static bool IsAudio(string path) => AudioExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    // One second of the app's capture format: 16 kHz mono 16-bit PCM behind a 44-byte header.
    private static byte[] Wav(int seconds) => new byte[44 + seconds * 32000];

    [Fact]
    public void AFailedRecordingWritesNoAudioFileAnywhere()
    {
        string app = AppFolder();
        string temp = Path.GetTempPath();
        var before = Scan(new[] { app, temp });

        // The failure the app sees: capture finished, the provider could not be reached, so the
        // WAV goes to the in-memory store and is read back exactly as a retry would read it.
        var store = new FailedAudioStore();
        var failed = new FailedDictation(Wav(10), new Preferences(), "Anika", new IntPtr(42), new IntPtr(7), 11, "Code",
            GroqClient.DefaultModel, RetryFailureCategory.Network, DateTimeOffset.UtcNow);
        Assert.Equal(FailedAudioKeep.Kept, store.Keep(failed));
        var live = store.Live(DateTimeOffset.UtcNow);
        Assert.NotNull(live);
        Assert.Equal(failed.Audio, live!.Audio);
        store.Clear();

        var added = Scan(new[] { app, temp }).Except(before, StringComparer.OrdinalIgnoreCase).ToList();
        var audio = added.Where(IsAudio).ToList();
        Assert.True(audio.Count == 0, "A failed recording must never create an audio file:\n" + string.Join("\n", audio));
        // The app's own folder belongs to Ivy Say alone, so even a scratch or partial file there
        // would be a defect rather than another process's noise.
        var scratch = added.Where(f => f.StartsWith(app, StringComparison.OrdinalIgnoreCase)).ToList();
        Assert.True(scratch.Count == 0, "A failed recording must not write anything under %LOCALAPPDATA%\\IvySay:\n" + string.Join("\n", scratch));
        // And the audio is genuinely gone once it is released.
        Assert.Equal(0, store.RetainedBytes);
    }

    [Fact]
    public void TheRetryCodeHasNoDiskApi()
    {
        string source = Read("IvySay/FailedDictation.cs");
        foreach (string forbidden in new[] { "File.", "FileStream", "FileInfo", "Path.", "Directory.", "JsonSerializer", "JsonDocument", "GZip", "StreamWriter", "MemoryStream", "WriteAllBytes", "WriteAllText", "GetTempPath", "MemoryMappedFile", "Clipboard", "Diagnostic", "CrashGuard" })
            Assert.False(source.Contains(forbidden, StringComparison.Ordinal), "FailedDictation.cs must stay memory-only; it mentions " + forbidden);
    }

    [Fact]
    public void FailedAudioNeverReachesDiagnosticsOrCrashReports()
    {
        // RT-15 and XR-06: the diagnostics store records counts and categories only, and the crash
        // guard receives exceptions, never this object.
        Assert.DoesNotContain("FailedDictation", Read("IvySay/CrashGuard.cs"));
        Assert.DoesNotContain("FailedDictation", Read("IvySay/DiagnosticsStore.cs"));
        Assert.DoesNotContain("FailedAudioStore", Read("IvySay/DiagnosticsStore.cs"));
        Assert.DoesNotContain("Audio", Read("IvySay/CrashGuard.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void OnlyTheDictationWindowTouchesTheFailedRecording()
    {
        var owners = Directory.EnumerateFiles(Path.Combine(RepoRoot(), "IvySay"), "*.cs")
            .Where(file => { string text = File.ReadAllText(file); return text.Contains("FailedDictation", StringComparison.Ordinal) || text.Contains("FailedAudioStore", StringComparison.Ordinal); })
            .Select(file => Path.GetFileName(file))
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(new[] { "FailedDictation.cs", "MainWindow.xaml.cs" }, owners);
    }

    [Fact]
    public void EveryClearTriggerIsPresent()
    {
        // RT-06: success, discard, a new recording, app exit and expiry all release the audio.
        string main = Read("IvySay/MainWindow.xaml.cs");
        Assert.True(Regex.Matches(main, @"failedAudio\.Clear\(\)").Count >= 5, "Every clear trigger must release the buffer explicitly");
        Assert.Contains("failedAudio.Live(", main);
        Assert.Contains("retryExpiryTimer", main);
        Assert.Contains("failedAudio.Clear();", main);
    }

    [Fact]
    public void ARetriedDictationIsNotAddedToHistory()
    {
        // The failed recording is not a history entry, and the words a retry finally types are not
        // re-saved with the audio that was held in memory.
        string main = Read("IvySay/MainWindow.xaml.cs");
        Assert.Contains("preferences.HistoryEnabled && !isSnippet && !retried", main);
    }

    [Fact]
    public void RetryAndDiscardAreReachableFromThePillAndTheTray()
    {
        string pill = Read("IvySay/MainWindow.xaml");
        Assert.Contains("x:Name=\"RetryButton\"", pill);
        Assert.Contains("x:Name=\"DiscardButton\"", pill);
        Assert.Contains("x:Name=\"RetryMenuItem\"", pill);
        Assert.Contains("x:Name=\"DiscardMenuItem\"", pill);
        // The pill stays pointer-only; the menu that carries both actions opens from the shortcut.
        Assert.Contains("AutomationProperties.AcceleratorKey=\"Ctrl + Alt + Win + I\"", pill);

        string tray = Read("IvySay/NotificationArea.cs");
        Assert.Contains("Retry failed dictation", tray);
        Assert.Contains("Discard failed recording", tray);
        Assert.Contains("hasFailedAudio", tray);

        string main = Read("IvySay/MainWindow.xaml.cs");
        Assert.Contains("RetryFailedDictation, DiscardFailedDictation, HasFailedAudio", main);
    }

    [Fact]
    public void NothingRetriesByItself()
    {
        // RT-12: no re-upload on reconnect, no timer that re-sends. The only way into the retry is
        // a user action; the expiry timer only ever releases audio.
        string main = Read("IvySay/MainWindow.xaml.cs");
        Assert.Contains("private async Task RetryFailedDictationAsync()", main);
        Assert.Contains("retryExpiryTimer.Tick += (_, _) => PruneFailedAudio();", main);
        Assert.Contains("_ = RetryFailedDictationAsync();", main);
        Assert.DoesNotContain("await RetryFailedDictationAsync()", main);
    }
}
