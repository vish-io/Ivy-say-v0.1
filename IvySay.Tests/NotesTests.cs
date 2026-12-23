using System.IO;
using IvySay;
using Xunit;

namespace IvySay.Tests;

/// <summary>
/// Notes have one non-negotiable property: the folder is always there, and it never has to be
/// chosen. Everything else follows from that — titles, autosave, search, and the fact that
/// deleting a note is recoverable.
/// </summary>
public class NotesStoreTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "ivy-notes-" + Guid.NewGuid().ToString("N"));

    public NotesStoreTests() => Directory.CreateDirectory(root);
    public void Dispose() { try { Directory.Delete(root, true); } catch { } }

    private Note New(string body, string title = "", bool pinned = false) => new()
    {
        Id = Guid.NewGuid(),
        Title = title,
        Body = body,
        Pinned = pinned,
        CreatedUtc = DateTimeOffset.UtcNow,
        ModifiedUtc = DateTimeOffset.UtcNow
    };

    [Fact]
    public void TheFolderIsCreatedRatherThanChosen()
    {
        string folder = Path.Combine(root, "Documents", "Ivy Say Notes");
        Assert.False(Directory.Exists(folder));
        string created = NotesStore.EnsureFolder(folder);
        Assert.Equal(folder, created);
        Assert.True(Directory.Exists(folder));
        // Idempotent: a second call is not an error, and neither is one after the folder vanished.
        Directory.Delete(folder, true);
        Assert.True(Directory.Exists(NotesStore.EnsureFolder(folder)));
    }

    [Fact]
    public void ANoteRoundTripsThroughMarkdownWithoutAskingForAName()
    {
        var note = New("The security review is the real blocker, not price.");
        var saved = NotesStore.SaveAsync(root, note, CancellationToken.None).GetAwaiter().GetResult();
        // An automatic title appears; nobody was asked for one.
        Assert.Equal("The security review", saved.Title);
        var listed = NotesStore.List(root);
        Assert.Single(listed);
        Assert.Equal(saved.Id, listed[0].Id);
        Assert.Equal(note.Body, listed[0].Body);
        Assert.Equal(saved.Title, listed[0].Title);
    }

    [Fact]
    public void ShortNotesAreNotTitledYet()
    {
        Assert.Equal("", NotesStore.AutomaticTitle("hello"));
        Assert.Equal("first three words", NotesStore.AutomaticTitle("first three words are enough"));
        // Only three, and sanitized so a title can never be a path.
        Assert.DoesNotContain('<', NotesStore.AutomaticTitle("a<b> c d"));
    }

    [Fact]
    public void AUsersOwnTitleIsNeverReplacedByAnAutomaticOne()
    {
        var note = New("a long body that would otherwise be titled automatically", "My own name");
        note.TitleSetByUser = true;
        var saved = NotesStore.SaveAsync(root, note, CancellationToken.None).GetAwaiter().GetResult();
        Assert.Equal("My own name", saved.Title);
        var again = NotesStore.List(root).Single();
        Assert.Equal("My own name", again.Title);
        Assert.True(again.TitleSetByUser);
    }

    [Fact]
    public void PinnedNotesSortFirstThenNewestModified()
    {
        var old = New("old note body here", "Old", pinned: false);
        var pinned = New("pinned note body here", "Pinned", pinned: true);
        var newest = New("newest note body here", "Newest", pinned: false);
        var older = NotesStore.SaveAsync(root, old, CancellationToken.None).GetAwaiter().GetResult();
        var pinnedSaved = NotesStore.SaveAsync(root, pinned, CancellationToken.None).GetAwaiter().GetResult();
        var newestSaved = NotesStore.SaveAsync(root, newest, CancellationToken.None).GetAwaiter().GetResult();
        var list = NotesStore.List(root);
        Assert.Equal(pinnedSaved.Id, list[0].Id);
        Assert.Equal(newestSaved.Id, list[1].Id);
        Assert.Equal(older.Id, list[2].Id);
    }

    [Fact]
    public void SearchLooksAtTitleAndBodyAndIgnoresCase()
    {
        var a = New("the pricing call went well", "Pricing");
        var b = New("hiring notes for the backend role", "Hiring");
        var one = NotesStore.SaveAsync(root, a, CancellationToken.None).GetAwaiter().GetResult();
        NotesStore.SaveAsync(root, b, CancellationToken.None).GetAwaiter().GetResult();
        var all = NotesStore.List(root);
        Assert.Single(NotesStore.Search(all, "PRICING"));
        Assert.Single(NotesStore.Search(all, "backend"));
        // Every word must match somewhere: "pricing backend" is not in either note.
        Assert.Empty(NotesStore.Search(all, "pricing backend"));
        Assert.Equal(2, NotesStore.Search(all, "").Count);
        _ = one;
    }

    [Fact]
    public void DeletingANoteMovesItToTrashInsteadOfErasingIt()
    {
        var saved = NotesStore.SaveAsync(root, New("something worth keeping"), CancellationToken.None).GetAwaiter().GetResult();
        NotesStore.DeleteAsync(root, saved.Id, CancellationToken.None).GetAwaiter().GetResult();
        Assert.Empty(NotesStore.List(root));
        var trash = Directory.GetFiles(Path.Combine(root, "Trash"), "*.md");
        Assert.Single(trash);
        Assert.Contains("worth keeping", File.ReadAllText(trash[0]));
    }

    [Fact]
    public async Task RestoreDoesNotOverwriteAnExistingNote()
    {
        var first = await NotesStore.SaveAsync(root, New("trashed words"), CancellationToken.None);
        await NotesStore.DeleteAsync(root, first.Id, CancellationToken.None);
        var trashed = NotesStore.Trash(root).Single();
        var replacement = New("new words"); replacement.Id = first.Id;
        await NotesStore.SaveAsync(root, replacement, CancellationToken.None);
        var restored = await NotesStore.RestoreAsync(root, trashed, CancellationToken.None);
        Assert.NotNull(restored);
        Assert.NotEqual(first.Id, restored!.Id);
        Assert.Contains(NotesStore.List(root), note => note.Body == "trashed words");
        Assert.Contains(NotesStore.List(root), note => note.Body == "new words");
    }

    [Fact]
    public void OverwritingANoteKeepsAnEarlierVersion()
    {
        var note = New("first body", "Note");
        var saved = NotesStore.SaveAsync(root, note, CancellationToken.None).GetAwaiter().GetResult();
        saved.Body = "second body";
        NotesStore.SaveAsync(root, saved, CancellationToken.None).GetAwaiter().GetResult();
        var versions = NotesStore.Versions(root, saved.Id);
        Assert.NotEmpty(versions);
        Assert.Contains(versions, v => v.Body.Contains("first body"));
    }

    [Fact]
    public async Task OversizedEditFailsWithoutTruncatingTheStoredNote()
    {
        var saved = await NotesStore.SaveAsync(root, New("keep the original"), CancellationToken.None);
        saved.Body = new string('x', 200_001);
        await Assert.ThrowsAsync<ArgumentException>(() => NotesStore.SaveAsync(root, saved, CancellationToken.None));
        Assert.Equal("keep the original", NotesStore.List(root).Single().Body);
        Assert.Equal(200_001, saved.Body.Length);
    }

    [Fact]
    public void InaccessibleNoteCannotAppearAsAnEmptyFolder()
    {
        string path = Path.Combine(root, "blocked.md");
        File.WriteAllText(path, "not available");
        using var locked = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.Throws<IOException>(() => NotesStore.List(root));
    }

    [Fact]
    public void TheListSurvivesADamagedFile()
    {
        var good = NotesStore.SaveAsync(root, New("a perfectly fine note"), CancellationToken.None).GetAwaiter().GetResult();
        File.WriteAllText(Path.Combine(root, "broken.md"), "no front matter at all");
        var list = NotesStore.List(root);
        Assert.Contains(list, n => n.Id == good.Id);
    }
}

/// <summary>
/// Snippets are the most useful feature in the app and the hardest to start using. These tests
/// pin the two halves of the fix: notes become sensible drafts automatically, and merging them
/// into the existing settings can never damage a snippet that is already there.
/// </summary>
public class NoteSnippetsTests
{
    private static Note Note(string title, string body, bool pinned = false) => new()
    {
        Id = Guid.NewGuid(), Title = title, Body = body, Pinned = pinned,
        CreatedUtc = DateTimeOffset.UtcNow, ModifiedUtc = DateTimeOffset.UtcNow
    };

    [Fact]
    public void EveryNoteBecomesADraftWithASpokenPhraseAndAPreview()
    {
        var drafts = NoteSnippets.Drafts(new[] { Note("my sign off", "Best wishes,\nAlex") }, Array.Empty<KeyValuePair<string, string>>());
        Assert.Single(drafts);
        Assert.Equal("my sign off", drafts[0].Phrase);
        Assert.Equal("Best wishes,\nAlex", drafts[0].Expansion);
        Assert.Equal("", drafts[0].Problem);
    }

    [Fact]
    public void MarkdownIsRemovedBecauseASnippetIsInsertedIntoAnotherApp()
    {
        string collapsed = NoteSnippets.Collapse("## Heading\n\n- **bold** item\n- [x] done thing");
        Assert.DoesNotContain("#", collapsed);
        Assert.DoesNotContain("*", collapsed);
        Assert.DoesNotContain("[x]", collapsed);
        Assert.Contains("Heading", collapsed);
        Assert.Contains("bold item", collapsed);
        Assert.Contains("done thing", collapsed);
        Assert.DoesNotContain("- ", collapsed);
        // A heading that is not the first line must also lose its markers: \A only anchors the
        // start of the string, which is exactly the mistake this pins.
        string later = NoteSnippets.Collapse("intro line\n\n### Later heading\n- a bullet");
        Assert.DoesNotContain("#", later);
        Assert.Contains("Later heading", later);
        Assert.DoesNotContain("- a bullet", later);
    }

    [Fact]
    public void ANoteThatCannotBecomeASnippetSaysWhy()
    {
        var drafts = NoteSnippets.Drafts(new[]
        {
            Note("empty", "   "),
            Note("too long", new string('x', NoteSnippets.MaxExpansion + 1)),
            Note("collides", "body"),
        }, new[] { new KeyValuePair<string, string>("Collides", "already here") });
        Assert.Contains("empty", drafts[0].Problem);
        Assert.Contains("Too long", drafts[1].Problem);

        // Reworded for plain language; the meaning is what matters.
        Assert.Contains("already have a snippet", drafts[2].Problem);
        // A phrase is never silently truncated: the note is reported instead, because a shortened
        // expansion would insert the wrong words later.
        Assert.All(drafts, d => Assert.True(d.Expansion.Length <= NoteSnippets.MaxExpansion + 1));
    }

    [Fact]
    public void MergingAddsToExistingSnippetsAndNeverOverwritesOne()
    {
        string existing = "my sign off => Best regards";
        var (merged, added, skipped) = NoteSnippets.Merge(existing, new[]
        {
            ("my sign off", "Something else entirely"),
            ("meeting recap", "We agreed to ship on Friday.")
        }, candidate => SnippetRules.Parse(candidate));
        Assert.Equal(1, added);
        Assert.Single(skipped);
        // The original expansion survives untouched, and the new one is appended.
        Assert.Contains("my sign off => Best regards", merged);
        Assert.Contains("meeting recap => We agreed to ship on Friday.", merged);
        // And the result is a valid snippet file, not something the app will refuse to load later.
        SnippetRules.Parse(merged);
    }

    [Fact]
    public void MergingRefusesToExceedTheSnippetLimit()
    {
        string existing = string.Join("\n", Enumerable.Range(0, NoteSnippets.MaxSnippets).Select(i => $"phrase {i} => text {i}"));
        var (merged, added, skipped) = NoteSnippets.Merge(existing, new[] { ("one more", "text") }, candidate => SnippetRules.Parse(candidate));
        Assert.Equal(0, added);
        Assert.Single(skipped);
        Assert.Equal(existing, merged);
    }

    [Fact]
    public void TheMergedSnippetsActuallyExpandWhenSpoken()
    {
        // The end-to-end promise: after merging, saying the phrase really does insert the note.
        var (merged, _, _) = NoteSnippets.Merge("", new[] { ("my sign off", "Best wishes, Alex") }, c => SnippetRules.Parse(c));
        var rules = SnippetRules.Parse(merged);
        Assert.True(rules.TryMatch("my sign off.", out string value));
        Assert.Equal("Best wishes, Alex", value);
    }
}
