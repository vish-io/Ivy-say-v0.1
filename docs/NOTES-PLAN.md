# Notes — the plan

## What Wisp's note-taking actually is

Researched from Wispr Flow's own documentation (help centre, Notetaker pages, August 2026 launch post;
the feature is called **Scratchpad** for typed/dictated drafts and **Notetaker** for meetings). What
they built, in the order a new user meets it:

1. **One entry point.** A shortcut opens a scratchpad window. *(Ivy Say reaches Notes from the pill and the tray instead: it ships only two shortcuts, and both are the user's to choose.)*
   If nothing is open it opens a fresh tab; a short tap hides it; holding it starts dictating into
   a new tab. No folder chooser, no file naming, no format decision.
2. **Dictation lands in the editor, not in another app.** You speak, the transcript appears at the
   cursor, and a green check inserts it. Notes are created for you.
3. **Automatic titles.** A note is named from its first three words once it reaches 10 characters —
   unless you typed a title yourself. Nobody is ever asked to name a note.
4. **Autosave, always.** Two seconds after typing stops. Blank notes are not saved. There is no Save
   button and no "where should this go?" question.
5. **A list you can search and pin.** Notes sort newest-first, pinned first, with `j/k` navigation,
   `Enter` to open, `c` to create, `/` to search. Version history keeps 50 versions.
6. **Rich text with a formatting bar** that reflects the cursor, Ctrl+B/I/U, and markdown-style
   typing (`:::` for a toggle block).
7. **Transforms.** Select text (or the whole note) and ask AI to rewrite it, with three suggested
   transforms shown first.
8. **Copy in one click**, from the note card.
9. **Notes are separate from summaries and transcripts**, and the user's own words are never
   silently overwritten.

## What we should take, and what we should not

Take: the zero-configuration entry, the "dictation lands in the note" flow, automatic titles,
autosave, search, pin, copy, version history, and a real editor.

Do **not** take: cloud sync, calendar integration, meeting capture, sharing links, or AI
transforms on every note. Those need accounts and infrastructure we do not have, and the last one
would send note text to Groq on a button press without a strong reason. Notes stay local.

## The one place we deliberately differ

Wispr Flow syncs to their cloud. Ivy Say's promise is local-first and encrypted-at-rest, and your
instruction was explicit: **do not make the user choose a folder — create it ourselves.**

So: `%USERPROFILE%\Documents\Ivy Say Notes\`, created on first use, one Markdown file per note, plus
an `index.json` that holds titles, pins and the search cache. Plain Markdown on purpose, so the
folder is readable in any editor, backed up by whatever already backs up Documents (OneDrive,
File History, a NAS sync), and meaningful if Ivy Say is ever uninstalled. If the user *wants* a
different folder there is one "Change folder…" button, but it is never a prerequisite.

The existing `inbox.md`-only Quick Notes becomes a compatibility path: if a user already has it
configured, it keeps working; new users never see it.

## Feature-by-feature implementation

| Wisp feature | Ivy Say |

|---|---|
| Global shortcut opens notes | **Deliberately not shipped.** Notes has no pre-assigned key: the app ships two shortcuts (undo and dictation) and the user chooses both. Notes opens from the pill and the tray. |
| Short tap hides, hold dictates | **New:** tap toggles the window; a second shortcut inside Notes records straight into the open note. |
| Auto titles | **New:** first three words at 10+ characters, never overwriting a title the user typed. |
| Autosave, blank notes skipped | **New:** 1.2 s after the last keystroke; empty notes are discarded. |
| Note list, search, pin, sort | **New:** search-as-you-type across title and body, pin sorts first, newest-modified next. |
| `j/k`, `Enter`, `c`, `/` | **New:** same keys, plus `Ctrl+N`, `Ctrl+F`, `Esc`, `Ctrl+W`. |
| Version history | **New:** last 20 versions per note, pruned by count and age. |
| One-click copy | **New:** Copy on each note card, with a confirmation. |
| Formatting bar, Ctrl+B/I/U | **Partial by design:** notes are Markdown and support bold, italic, headings, bullets, checkboxes and code as *text*. A rich-text engine is a separate project; pretending otherwise would be worse than saying so. |
| Transforms | **Not implemented.** Sending note text to a model on a button press is a privacy decision the user should make explicitly, and it is not needed for the feature to be useful. |
| Cloud sync, calendar, sharing | **Not implemented.** No account exists; notes are local. |

## Accessibility and friction removal

- **Nothing is a prerequisite.** The folder exists before the window opens; the window is reachable
  from the tray icon, the pill menu, and a shortcut; Quick Notes no longer demands a folder.
- **Every control is reachable from the keyboard**, with mnemonics, `AutomationProperties.Name` on
  every input, and a visible focus order.
- **Empty states tell you what to do** rather than showing an empty box: the first-run view offers
  "Start a note" and "Dictate this note".
- **Destructive actions are reversible** for seven days (a deleted note moves to a `Trash` subfolder)
  and confirm first.
- **Status is announced**, not implied: saving state, note count and search results are text.

## The genuinely new feature: notes → snippets, in bulk

Snippets today are a text box where you type `spoken phrase => text`, one per line, on the Garden’s
Your words page, with two separate checkboxes to enable. That is a high bar for the value they give.

**New:** in the Notes window, select one or more notes (or open one), press **"Make snippets…"**.
Every note becomes a snippet draft: the note's title (or first few words) becomes the spoken phrase,
the note's body becomes the expansion. The dialog lists them with editable phrase text, a checkbox
each, and a live character count against the real limits (80/300 per snippet, 25 total). It shows a
**spoken example** for each ("say: *my sign off*") so the concept is concrete before you commit, and
one button adds all of them and turns snippet expansion on. Existing snippets are never overwritten
silently; a colliding phrase is reported and left untouched.
