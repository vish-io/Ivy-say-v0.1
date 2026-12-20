using IvySay;
using Xunit;

namespace IvySay.Tests;

public class PreRollPrivacyTests
{
    private static string Root()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "IvySay", "MainWindow.xaml.cs")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found");
    }
    private static string Read(string file) => File.ReadAllText(Path.Combine(Root(), "IvySay", file));

    private static HashSet<string> FilesIn(params string[] roots)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        foreach (string root in roots)
        {
            try { if (Directory.Exists(root)) foreach (var file in Directory.EnumerateFiles(root, "*", options)) result.Add(file); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return result;
    }

    [Fact]
    public void BufferedAndConsumedAudioDoesNotCreateAnAudioFile()
    {
        var app = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IvySay");
        var temp = Path.GetTempPath();
        var before = FilesIn(app, temp);
        var state = new PreRollState();
        state.SetEnabled(true);
        state.DeviceOpened();
        var bytes = Guid.NewGuid().ToByteArray();
        for (int i = 0; i < 1000; i++) state.AddIdleAudio(bytes, bytes.Length);
        using var capture = new MemoryStream();
        state.BeginCapture(capture);
        state.EndCapture();
        var added = FilesIn(app, temp).Except(before, StringComparer.OrdinalIgnoreCase).ToArray();
        Assert.DoesNotContain(added, path => path.StartsWith(app + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
        string[] extensions = { ".wav", ".pcm", ".ogg", ".opus", ".flac", ".mp3", ".m4a" };
        Assert.DoesNotContain(added, path => extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase));
        foreach (string path in added)
        {
            try
            {
                if (new FileInfo(path).Length <= 1024 * 1024)
                    Assert.True(File.ReadAllBytes(path).AsSpan().IndexOf(bytes) < 0, "Buffered samples appeared in a new file: " + path);
            }
            catch (IOException) { /* An unrelated temporary file may disappear during the scan. */ }
            catch (UnauthorizedAccessException) { }
        }
    }

    [Fact]
    public void BufferAndKeeperHaveNoFileOrNetworkUploadPath()
    {
        foreach (string file in new[] { "PreRollBuffer.cs", "PreRollState.cs", "MicrophoneKeeper.cs", "AudioRecorder.cs" })
        {
            string source = Read(file);
            foreach (string forbidden in new[] { "File.", "FileStream", "Directory.", "WriteAllBytes", "HttpClient", "HttpRequestMessage", "JsonSerializer", "CrashGuard", "Diagnostics.Record" })
                Assert.DoesNotContain(forbidden, source, StringComparison.Ordinal);
        }
        Assert.DoesNotContain("PreRoll", Read("CrashGuard.cs"), StringComparison.Ordinal);
        Assert.DoesNotContain("PreRoll", Read("DiagnosticsStore.cs"), StringComparison.Ordinal);
        Assert.DoesNotContain("PreRoll", Read("GroqClient.cs"), StringComparison.Ordinal);
        string window = Read("MainWindow.xaml.cs");
        Assert.Contains("if (recorder == null || chunkSession == null || recordingPaused) return;", window);
        Assert.Contains("session.TranscribeAsync(audio, opus", window);
        Assert.Equal(2, window.Split("preferences.HistoryAudioEnabled && !preRollUsed").Length - 1);
        Assert.Equal(2, window.Split("preRollUsed ? Array.Empty<byte>() : wav").Length - 1);
    }
}
