using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace IvySay;

// Only daily aggregate counts and recording durations are persisted, never dictated text.
internal sealed class UsageStatistics(string path)
{
    private sealed class DailyUsage { public DailyUsage() { } public string Date { get; set; } = ""; public long Words { get; set; } public long Milliseconds { get; set; } }
    private readonly object gate = new();
    private Task pending = Task.CompletedTask;
    public static UsageStatistics Default { get; } = new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IvySay", "usage-statistics.json"));
    public Task RecordAsync(string result, TimeSpan recordingDuration, DateTime date)
    {
        lock (gate)
        {
            // Serialize background writes; never block text insertion on statistics I/O.
            pending = pending.ContinueWith(_ =>
            {
                try { RecordCore(result, recordingDuration, date.Date); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or RegexMatchTimeoutException or ArgumentException or OverflowException) { }
            }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
            return pending;
        }
    }
    private List<DailyUsage> Read()
    {
        if (!File.Exists(path)) return new();
        if (new FileInfo(path).Length > 32768) throw new InvalidDataException("Statistics file is too large.");
        return JsonSerializer.Deserialize<List<DailyUsage>>(File.ReadAllText(path)) ?? new();
    }
    private void RecordCore(string result, TimeSpan duration, DateTime date)
    {
        int words = WordCount.Count(result);
        long milliseconds = (long)duration.TotalMilliseconds;
        if (words == 0 || milliseconds <= 0 || milliseconds > 32L * 60 * 1000) return;
        var entries = Read().Where(x => DateTime.TryParseExact(x.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) && day >= date.AddDays(-6) && day <= date && x.Words >= 0 && x.Milliseconds > 0).ToList();
        string key = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var entry = entries.FirstOrDefault(x => x.Date == key);
        if (entry == null) { entry = new DailyUsage { Date = key }; entries.Add(entry); }
        entry.Words = checked(entry.Words + words);
        entry.Milliseconds = checked(entry.Milliseconds + milliseconds);
        string? parent = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
        string temp = path + ".tmp";
        try { File.WriteAllText(temp, JsonSerializer.Serialize(entries)); File.Move(temp, path, true); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    private void WaitForPending() { Task task; lock (gate) task = pending; task.GetAwaiter().GetResult(); }
    public double? SevenDayAverage(DateTime today)
    {
        WaitForPending();
        var start = today.Date.AddDays(-6);
        var selected = Read().Where(x => DateTime.TryParseExact(x.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) && day >= start && day <= today.Date && x.Words >= 0 && x.Milliseconds > 0).ToList();
        double seconds = selected.Sum(x => (double)x.Milliseconds) / 1000d;
        return seconds > 0 ? selected.Sum(x => (double)x.Words) * 60d / seconds : null;
    }
    // What the Garden shows for today: words written and how long they took to say. Aggregate
    // counts only, exactly like the file — no sentence ever reaches this method's caller.
    public (int Words, TimeSpan Spoken)? Today(DateTime today)
    {
        WaitForPending();
        string key = today.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var entry = Read().FirstOrDefault(x => x.Date == key && x.Words >= 0 && x.Milliseconds > 0);
        if (entry == null || entry.Words == 0) return null;
        return ((int)Math.Min(entry.Words, int.MaxValue), TimeSpan.FromMilliseconds(entry.Milliseconds));
    }
    // A light for each day the user dictated anything this week, oldest first. The Garden draws
    // five leaves from this; a gap is simply a day with no dictation.
    public IReadOnlyList<int> WordsThisWeek(DateTime today)
    {
        WaitForPending();
        var start = today.Date.AddDays(-6);
        var stored = Read()
            .Where(x => DateTime.TryParseExact(x.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) && day >= start && day <= today.Date && x.Words >= 0)
            .GroupBy(x => x.Date)
            .ToDictionary(g => g.Key, g => g.Sum(x => (int)Math.Min(x.Words, int.MaxValue)));
        return Enumerable.Range(0, 7)
            .Select(i => start.AddDays(i).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
            .Select(k => stored.TryGetValue(k, out int words) ? words : 0)
            .ToArray();
    }
    public void Clear() { WaitForPending(); if (File.Exists(path)) File.Delete(path); }
}
