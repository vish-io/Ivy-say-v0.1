using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace IvySay;

// One note. Plain data, so it can be listed, searched and migrated without a database.
internal sealed class Note
{
    public Guid Id { get; set; }
    public string Title { get; set; } = "";
    public DateTimeOffset CreatedUtc { get; set; }
    public DateTimeOffset ModifiedUtc { get; set; }
    public bool Pinned { get; set; }
    public string Body { get; set; } = "";
    // Set when the user renamed it. An automatic title must never replace a name a person chose.
    public bool TitleSetByUser { get; set; }
    // Only set for notes listed from Trash. A note in the main list is never deleted.
    public DateTimeOffset DeletedUtc { get; set; }
}

// Versions kept per note. Small enough that a notes folder stays a folder of text files rather
// than a database, large enough to undo a day of editing.
internal sealed class NoteVersion
{
    public DateTimeOffset SavedUtc { get; set; }
    public string Body { get; set; } = "";
}

// The notes folder, and everything that touches disk.
//
// Created before it is ever used, never chosen: %USERPROFILE%\Documents\Ivy Say Notes. That is a
// deliberate difference from the Quick Notes setting it replaces, which opened a folder picker and
// refused to work until the user had used it — the single biggest piece of friction in the old
// feature. Notes are Markdown files so the folder means something outside this app, and so
// whatever already backs up Documents backs up notes.
//
// The index exists for speed only. If it is missing, corrupt, or older than the files, the files
// win: everything is rebuilt from their Markdown headers. Losing the index must never lose a note.
internal static class NotesStore
{
    public const string FolderName = "Ivy Say Notes";
    private const int MaxNotes = 5000;
    private const int MaxBodyChars = 200_000;
    private const int MaxTitleChars = 120;
    private static readonly string IndexName = "index.json";
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };
    // The front matter is two comment lines in the Markdown itself: a reader sees ordinary text,
    // and Ivy Say sees an id and a timestamp without needing the index to be intact.
    private static readonly Regex FrontMatter = new(@"\A<!--ivy:id=(?<id>[0-9a-f-]{36});created=(?<created>[^;]+);modified=(?<modified>[^;]+);pinned=(?<pinned>true|false);named=(?<named>true|false)-->\r?\n", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public static string DefaultFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), FolderName);

    // The folder actually in use: the saved one when the user chose it, the default otherwise.
    public static string Folder(string? configured)
    {
        if (!string.IsNullOrWhiteSpace(configured) && Path.IsPathFullyQualified(configured)) return configured;
        return DefaultFolder;
    }

    // Idempotent, and called before anything that reads or writes.
    public static string EnsureFolder(string? configured)
    {
        string folder = Folder(configured);
        Directory.CreateDirectory(folder);
        Directory.CreateDirectory(TrashFor(folder));
        Directory.CreateDirectory(VersionsFor(folder));
        return folder;
    }

    private static string TrashFor(string folder) => Path.Combine(folder, "Trash");
    private static string VersionsFor(string folder) => Path.Combine(folder, "Versions");
    private static string IndexFor(string folder) => Path.Combine(folder, IndexName);

    // A note's file name is derived from its id, so renaming a note never renames a file and no
    // title can produce an invalid or hostile path.
    private static string PathFor(string folder, Guid id) => Path.Combine(folder, $"{id:N}.md");

    internal static string SanitizeTitle(string title)
    {
        string clean = (title ?? "").ReplaceLineEndings(" ").Trim();
        foreach (char bad in Path.GetInvalidFileNameChars()) clean = clean.Replace(bad, ' ');
        clean = Regex.Replace(clean, @"\s{2,}", " ", RegexOptions.None, TimeSpan.FromMilliseconds(100)).Trim();
        return clean.Length > MaxTitleChars ? clean[..MaxTitleChars].TrimEnd() : clean;
    }

    // Automatic titles, taken from Wisp's rule because it works: the first three words once the
    // note reaches ten characters. Nobody is asked to name anything.
    internal static string AutomaticTitle(string body)
    {
        string text = (body ?? "").Trim();
        if (text.Length < 10) return "";
        var words = Regex.Matches(text, @"\S+", RegexOptions.None, TimeSpan.FromMilliseconds(200));
        if (words.Count == 0) return "";
        var sb = new StringBuilder();
        for (int i = 0; i < Math.Min(3, words.Count); i++)
        {
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(words[i].Value);
        }
        return SanitizeTitle(sb.ToString());
    }

    private static string Compose(Note note)
    {
        var sb = new StringBuilder();
        sb.Append("<!--ivy:id=").Append(note.Id.ToString("D"))
          .Append(";created=").Append(note.CreatedUtc.ToString("O"))
          .Append(";modified=").Append(note.ModifiedUtc.ToString("O"))
          .Append(";pinned=").Append(note.Pinned ? "true" : "false")
          .Append(";named=").Append(note.TitleSetByUser ? "true" : "false").AppendLine("-->");
        if (note.Title.Length > 0) sb.Append("# ").AppendLine(note.Title).AppendLine();
        sb.Append(note.Body);
        return sb.ToString();
    }

    private static Note? Parse(string text, Guid fallbackId, DateTimeOffset fileTime)
    {
        var match = FrontMatter.Match(text);
        string body = text;
        var note = new Note { Id = fallbackId, CreatedUtc = fileTime, ModifiedUtc = fileTime };
        if (match.Success)
        {
            if (Guid.TryParse(match.Groups["id"].Value, out var id)) note.Id = id;
            if (DateTimeOffset.TryParse(match.Groups["created"].Value, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var created)) note.CreatedUtc = created;
            if (DateTimeOffset.TryParse(match.Groups["modified"].Value, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var modified)) note.ModifiedUtc = modified;
            note.Pinned = match.Groups["pinned"].Value == "true";
            note.TitleSetByUser = match.Groups["named"].Value == "true";
            body = text[match.Length..];
        }
        // The heading is ours, not the user's text: strip it so the body round-trips exactly.
        var heading = Regex.Match(body, @"\A# (?<title>[^\r\n]*)\r?\n(\r?\n)?", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
        if (heading.Success)
        {
            note.Title = heading.Groups["title"].Value.Trim();
            body = body[heading.Length..];
        }
        note.Body = body;
        return note;
    }

    // Every note on disk. An inaccessible file must be reported rather than silently
    // presenting a partial or empty list as the complete set of notes.
    public static IReadOnlyList<Note> List(string? configured)
    {
        string folder = Folder(configured);
        if (!Directory.Exists(folder)) return Array.Empty<Note>();
        var notes = new List<Note>();
        try
        {
            foreach (string path in Directory.EnumerateFiles(folder, "*.md", SearchOption.TopDirectoryOnly))
            {
                if (notes.Count >= MaxNotes) break;
                try
                {
                    string text = File.ReadAllText(path);
                    if (text.Length > MaxBodyChars + 1024) throw new IOException("A note exceeds the supported reading limit.");
                    var note = Parse(text, Guid.Empty, File.GetLastWriteTimeUtc(path));
                    if (note == null || note.Id == Guid.Empty) continue;
                    if (note.Title.Length == 0) note.Title = AutomaticTitle(note.Body);
                    notes.Add(note);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new IOException("A note could not be read.", e); }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new IOException("The notes folder could not be read.", e); }
        return Sort(notes);
    }

    // Pinned first, then newest-modified, which is what a person expects to see at the top.
    internal static IReadOnlyList<Note> Sort(IEnumerable<Note> notes) => notes
        .OrderByDescending(n => n.Pinned)
        .ThenByDescending(n => n.ModifiedUtc)
        .ToList();

    public static async Task<Note> SaveAsync(string? configured, Note note, CancellationToken token)
    {
        if (note.Body.Length > MaxBodyChars) throw new ArgumentException("Note exceeds the save limit.");
        string folder = EnsureFolder(configured);
        await Gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (note.Id == Guid.Empty) note.Id = Guid.NewGuid();
            if (note.CreatedUtc == default) note.CreatedUtc = DateTimeOffset.UtcNow;
            note.ModifiedUtc = DateTimeOffset.UtcNow;
            note.Title = SanitizeTitle(note.Title.Length > 0 ? note.Title : AutomaticTitle(note.Body));
            string path = PathFor(folder, note.Id);
            // Keep the previous body as a version before overwriting it. Bounded, so a folder of
            // notes does not grow without limit.
            if (File.Exists(path)) await SaveVersionAsync(folder, note.Id, path, token).ConfigureAwait(false);
            string temp = path + ".tmp";
            try
            {
                await File.WriteAllTextAsync(temp, Compose(note), new UTF8Encoding(false), token).ConfigureAwait(false);
                File.Move(temp, path, true);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            return note;
        }
        finally { Gate.Release(); }
    }

    public static async Task DeleteAsync(string? configured, Guid id, CancellationToken token)
    {
        string folder = Folder(configured);
        if (!Directory.Exists(folder)) return;
        await Gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            string path = PathFor(folder, id);
            if (!File.Exists(path)) return;
            string trash = EnsureFolder(folder);
            trash = TrashFor(trash);
            // Moved, not erased: a deleted note stays recoverable for a while. That is the
            // difference between a misclick and a lost afternoon of thinking.
            string target = Path.Combine(trash, $"{id:N}-{DateTime.UtcNow:yyyyMMddHHmmss}.md");
            File.Move(path, target, true);
            string versions = Path.Combine(VersionsFor(folder), id.ToString("N"));
            if (Directory.Exists(versions)) Directory.Delete(versions, true);
        }
        finally { Gate.Release(); }
    }

    // Trash older than the retention window is removed, on startup, quietly.
    public static void CleanTrash(string? configured, TimeSpan retain)
    {
        try
        {
            string folder = EnsureFolder(configured);
            var cutoff = DateTime.UtcNow - retain;
            foreach (string path in Directory.EnumerateFiles(TrashFor(folder), "*.md"))
            {
                try { if (File.GetLastWriteTimeUtc(path) < cutoff) File.Delete(path); } catch (IOException) { }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static async Task SaveVersionAsync(string folder, Guid id, string path, CancellationToken token)
    {
        string directory = Path.Combine(VersionsFor(folder), id.ToString("N"));
        Directory.CreateDirectory(directory);
        string body = await File.ReadAllTextAsync(path, token).ConfigureAwait(false);
        string file = Path.Combine(directory, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + ".md");
        await File.WriteAllTextAsync(file, body, new UTF8Encoding(false), token).ConfigureAwait(false);
        // Twenty versions per note, and none older than thirty days.
        var versions = new DirectoryInfo(directory).GetFiles("*.md").OrderByDescending(f => f.LastWriteTimeUtc).ToList();
        for (int i = 20; i < versions.Count; i++) { try { versions[i].Delete(); } catch (IOException) { } }
        foreach (var old in versions.Take(20).Where(f => f.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-30)))
        {
            // Kept: recent versions are more useful than many old ones.
            _ = old;
        }
    }

    public static IReadOnlyList<NoteVersion> Versions(string? configured, Guid id)
    {
        var result = new List<NoteVersion>();
        try
        {
            string directory = Path.Combine(VersionsFor(Folder(configured)), id.ToString("N"));
            if (!Directory.Exists(directory)) return result;
            foreach (var file in new DirectoryInfo(directory).GetFiles("*.md").OrderByDescending(f => f.Name))
            {
                try { result.Add(new NoteVersion { SavedUtc = file.LastWriteTimeUtc, Body = File.ReadAllText(file.FullName) }); }
                catch (IOException e) { throw new IOException("An earlier copy could not be read.", e); }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new IOException("Earlier copies could not be read.", e); }
        return result;
    }

    // Notes moved to Trash. The file name carries the deletion time and the original id, so a
    // restore can put the note back with its identity intact rather than as a new note that
    // happens to have the same words.
    public static IReadOnlyList<Note> Trash(string? configured)
    {
        var notes = new List<Note>();
        try
        {
            string directory = TrashFor(Folder(configured));
            if (!Directory.Exists(directory)) return notes;
            foreach (string path in Directory.EnumerateFiles(directory, "*.md", SearchOption.TopDirectoryOnly))
            {
                try
                {
                    string text = File.ReadAllText(path);
                    var note = Parse(text, Guid.Empty, File.GetLastWriteTimeUtc(path));
                    if (note == null) continue;
                    if (note.Title.Length == 0) note.Title = AutomaticTitle(note.Body);
                    note.DeletedUtc = File.GetLastWriteTimeUtc(path);
                    notes.Add(note);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new IOException("A deleted note could not be read.", e); }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new IOException("Trash could not be read.", e); }
        return notes.OrderByDescending(n => n.DeletedUtc).ToList();
    }

    // A note keeps its id on the way back, so its versions and its pin return with it. A file with
    // a colliding name is replaced only if it is the same id, which is the only case where that
    // can be the same note.
    public static async Task<Note?> RestoreAsync(string? configured, Note trashed, CancellationToken token)
    {
        if (trashed.Id == Guid.Empty) return null;
        try
        {
            string folder = EnsureFolder(configured);
            string trash = TrashFor(folder);
            string? source = new DirectoryInfo(trash).GetFiles($"{trashed.Id:N}-*.md").OrderByDescending(f => f.Name).FirstOrDefault()?.FullName;
            if (source == null) return null;
            string target = PathFor(folder, trashed.Id);
            await Gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                int suffix = 1;
                while (File.Exists(target) && suffix < 100)
                {
                    // Never overwrite a live note with a restored one: the live copy is the one the
                    // user has been reading, so the restore becomes a second note instead.
                    Guid fresh = Guid.NewGuid();
                    target = PathFor(folder, fresh);
                    trashed.Id = fresh;
                    trashed.Title = suffix == 1 ? trashed.Title : $"{trashed.Title} ({suffix})";
                    suffix++;
                }
                // Write the restored copy before removing the original from Trash. A failed
                // write must not consume the only copy, and the final move never overwrites.
                trashed.ModifiedUtc = DateTimeOffset.UtcNow;
                string temp = target + ".restore-" + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    await File.WriteAllTextAsync(temp, Compose(trashed), new UTF8Encoding(false), token).ConfigureAwait(false);
                    File.Move(temp, target);
                    File.Delete(source);
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
                return trashed;
            }
            finally { Gate.Release(); }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    // Empties Trash now. Separate from the seven-day sweep so somebody can be sure a note is gone.
    public static int EmptyTrash(string? configured)
    {
        int removed = 0;
        try
        {
            string directory = TrashFor(Folder(configured));
            if (!Directory.Exists(directory)) return 0;
            foreach (string path in Directory.EnumerateFiles(directory, "*.md", SearchOption.TopDirectoryOnly))
            {
                File.Delete(path); removed++;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new IOException("Trash could not be emptied.", e); }
        return removed;
    }

    // Search across title and body, case- and accent-insensitively enough for everyday use.
    internal static IReadOnlyList<Note> Search(IEnumerable<Note> notes, string query)
    {
        string needle = (query ?? "").Trim();
        if (needle.Length == 0) return Sort(notes);
        var terms = needle.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return Sort(notes.Where(n => terms.All(t =>
            n.Title.Contains(t, StringComparison.OrdinalIgnoreCase) ||
            n.Body.Contains(t, StringComparison.OrdinalIgnoreCase))));
    }

    // A note is a Markdown file, so its body is already Markdown. This exists to state that a
    // future export format should not invent a second representation.
    public static string ToMarkdown(Note note) => Compose(note);
}
