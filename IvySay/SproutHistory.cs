using System.Globalization;
using System.IO;
using System.Text.Json;

namespace IvySay;

// The Garden's two counters: how many words have ever been written with Ivy Say, and how many
// days in a row the user has dictated. Both are aggregates, stored beside the other statistics
// and never containing text.
//
// The totals live in their own file rather than being derived from the seven-day window, because
// that window is pruned on every write: a lifetime number cannot be recovered from it.
internal sealed class SproutHistory(string path)
{
    private sealed class Totals
    {
        public Totals() { }
        public long Words { get; set; }
        public string LastDay { get; set; } = "";
        public int Streak { get; set; }
        public int BestStreak { get; set; }
    }
    public static SproutHistory Default { get; } = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IvySay", "sprouts.json"));

    private readonly object gate = new();

    // Called after an insertion lands, with the same count and date the statistics file gets.
    // Failure here must never affect the dictation, so every path swallows its own errors.
    public void Record(int words, DateTime date)
    {
        if (words <= 0) return;
        lock (gate)
        {
            try
            {
                // A corrupt file must not stop the counter for good: unreadable means start from
                // zero and write a clean file over it.
                Totals totals;
                try { totals = Read(); }
                catch (Exception e) when (e is JsonException or InvalidDataException or ArgumentException) { totals = new Totals(); }
                string today = date.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                totals.Words = Math.Max(0, totals.Words) + words;
                if (totals.LastDay != today)
                {
                    // Consecutive means consecutive: a gap of more than one day restarts at one.
                    bool yesterday = DateTime.TryParseExact(totals.LastDay, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var last)
                                     && last.Date.AddDays(1) == date.Date;
                    totals.Streak = yesterday ? Math.Max(1, totals.Streak) + 1 : 1;
                    totals.LastDay = today;
                    totals.BestStreak = Math.Max(totals.BestStreak, totals.Streak);
                }
                Write(totals);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidDataException) { }
        }
    }

    // Lifetime words, and the streak as of today: a streak that was broken by yesterday's silence
    // must read as zero rather than as the last number that was stored.
    public (long Words, int Streak) Read(DateTime today)
    {
        lock (gate)
        {
            Totals totals;
            try { totals = ReadCore(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidDataException) { return (0, 0); }
            bool alive = DateTime.TryParseExact(totals.LastDay, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var last)
                         && last.Date >= today.Date.AddDays(-1);
            return (Math.Max(0, totals.Words), alive ? Math.Max(0, totals.Streak) : 0);
        }
    }

    private Totals Read() => ReadCore();
    private Totals ReadCore()
    {
        if (!File.Exists(path)) return new Totals();
        if (new FileInfo(path).Length > 4096) throw new InvalidDataException("Sprout file is too large.");
        return JsonSerializer.Deserialize<Totals>(File.ReadAllText(path)) ?? new Totals();
    }
    private void Write(Totals totals)
    {
        string? parent = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
        string temp = path + ".tmp";
        try { File.WriteAllText(temp, JsonSerializer.Serialize(totals)); File.Move(temp, path, true); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
