# Living Ivy UI: what carried over, and what is missing

The v3 design covers five surfaces: the Bud (pill), the Garden (home), the settings drawer,
onboarding, and the review window, plus the Settings pages, the comparison view and history. The
app has more than that, and it also has fewer things than the mocks show. This file is the audit
the change was asked to produce: every existing feature and where it now lives, and every element
the mocks imply that the app does not have.

Nothing was deleted to make the design fit. Where a feature had no place in the mocks, it was given
one; where a mock showed something that does not exist, the UI says so instead of pretending.

## Existing features, and where they live now

| Feature | Was | Now |
| --- | --- | --- |
| Dictation status, stop, level, elapsed | pill only | pill (Bud + state word + meter + timer + stop) and the Garden's Canopy card |
| Right-click menu | pill | pill: Open Ivy Say, Settings, Session recovery (only while there is text to recover), Notes, Cancel processing, version, Quit |
| Session recovery / "Get last text back" | pill chip, menu, tray | unchanged, plus the Garden's Canopy card |
| Formatting style (Clean / Concise / Structured) | pill menu | the pill's style chip and the Garden's Voice page (which explains what the three do); the menu row was removed |
| Settings: 3 tabs | Settings window | **a page of the Garden** (`SettingsView`, hosted in `SettingsHost`), reached from the Garden drawer, the tray and the pill menu; no second window, no native title bar |
| Shortcut and undo-shortcut capture | Settings → Start here | unchanged; the Garden shows the current shortcut as a fact, not a control |
| Microphone picker, language, trigger mode | Settings → Start here | unchanged; the Garden's Voice page shows what they are set to and links to them |
| Personal words, corrections, learning, app styles | Your words | the Garden's Your words page owns them; Settings no longer duplicates an editor |
| Snippets and smart phrases | Your words | on the Garden's Your words page, under Saved phrases |
| Notes and note versions | tray, Settings, pill menu | unchanged windows; still reachable from the tray, the pill menu and Settings |
| Seven-day WPM and Clear stats | Your words | on the Garden's Your words page; Home shows today's count |
| History (opt-in, encrypted) | Settings → Advanced | unchanged; the Garden's Today page links straight to it |
| Updates | Settings → Advanced | unchanged |
| Comparison window (diagnostics) | Settings → Advanced switch | unchanged |
| Review peek | compact window above the pill | warning banner, Keep mine / Use cleaned, Enter to insert, Details on demand |
| Onboarding | Welcome window | restyled: the Bud is the mark, and the last step shows the before-and-after sentence |
| Tray menu | WinForms menu | Moss colours, and "Open Ivy Say" is the first row |
| Reduced motion, high contrast | everywhere | honoured by the Bud's growth, the drawer, the tab underline and the pill morph |
| Vine navigation | n/a (added) | `VineNode` per page: a 120 px gutter inside the content column, a filled leaf and a bold word for the current page |

## What the app has that the mocks do not show

These are all still reachable; the list exists so the placement can be decided deliberately rather
than discovered later.

1. **Notes and note versions** — a whole surface (create, open, dictate into, export, versions).
   The mocks have no notes page. It stays a window, opened from the tray, the pill menu and
   Settings.
2. **Snippets / smart phrases** — "say a phrase, get a paragraph". Shown in the Words page only as a
   link, because the mocks give Words entirely to corrections.
3. **Correction and app-style learning, with its status line** — opt-in learning needs somewhere to
   explain itself; it lives on in Your words.
4. **The comparison window** — the per-stage diagnostic (raw transcript, corrections, formatter
   output, timings). Deliberately not in the Garden: it is a debugging surface.
5. **The recovery window** — paste-or-copy of the last text when insertion could not be confirmed.
6. **Encrypted history with audio** — the mocks show a "History" row in the drawer but no history
   surface; the real one is a window with playback and deletion.
7. **Vocabulary / spelling hints (160 characters)** — sent with every dictation. Advanced only.
8. **Audio compression choice** — Advanced only; the mocks do not mention audio at all.
9. **The updater** — check, download, install, and its failure states.
10. **Quit, and the tray icon as the fallback entry point** — survives a hidden or broken pill.
11. **The undo shortcut and the one-minute undo window** — shown in Settings and in copy, not in the
    Garden.
12. **Escape and keyboard routes** — every window still closes on Esc; the Garden adds Ctrl+1–5.
13. **Automatic stop at two minutes**, the microphone guard, and the terminal/settings guards —
    behaviour without a screen, unchanged.
14. **The practice box** — the mocks show one on Canopy; the app did not have one, and it was added
    rather than dropped, because "press your key anywhere" is untestable before trusting it.

## What the mocks imply that the app does not have

Each of these is now either implemented honestly or shown as absent in the UI. None is faked.

1. **Paper theme** — **built.** Every window is drawn on the mock's Paper palette (`#F3F6EC` page,
   `#FFFFFF` cards, `#14221B` ink, `#2F6B3A` accent). Moss is kept only for the Bud, its menu and
   the tray, which float over other applications. The drawer's Look row still names both, but it
   now describes what each one covers instead of offering a disabled switch.
2. **A plan, quota and Pro tier** — the mocks show "Free · ₹0", "1,240 / 2,000 words this week" and
   "Pro ₹199". Ivy Say has no billing, no quota and no server of its own; it uses the user's Groq
   key. The Plan page says exactly that and shows local usage instead of a limit.
3. **Per-dictation word/leaf counters in the pill** — the mocks put a "Sent · 1.4s" and a branch
   card beside the caret. The pill shows the state word, an elapsed chip and a recovery chip; a
   word count would be a second timer competing with the one that matters.
4. **A branch card with two full sentence alternatives** — partially implemented: the review window
   now offers *Keep mine* and *Use cleaned* for a sentence whose meaning changed. A general
   multi-branch editor in the pill would need a different review flow, and the app already has one.
5. **An edge tab at the caret when the target is unknown** (12×64, right edge) — not implemented.
   The pill already appears at a fixed, draggable position and never covers the caret; a second
   floating surface would need its own focus and placement rules.
6. **"Ctrl+1–5 to jump settings" printed on the Garden** — implemented in the Garden. The mocks'
   implication that these are global shortcuts is not: they work while the Garden has focus, like
   every other in-window key, because the app deliberately registers only two global shortcuts.
7. **A "`" (backtick) dictation shortcut** — the mocks advertise it. The app ships the dictation
   shortcut **unbound** (the user chooses one) and undo on `Ctrl+Alt+Z`. No default backtick was added:
   backtick is a common typing key, and the product decision was to stop pre-assigning shortcuts.
8. **A "Play" button on the review draft** — implemented as playback of the captured audio, which
   already existed; the mock's inline scrubber with a duration is not, because the review window
   shows a single recording with play and stop.
9. **A live level meter rendered as an inline pill** — implemented as the Bud's tendril inside the
   pill, which is the same information in the product's own mark.
10. **The "7 min saved (estimate)" line** — implemented as a minutes-of-typing estimate on the
    Garden's Today card, computed from the words actually dictated today (40 wpm). It is labelled
    as an estimate, and it is not a claim about the user's typing speed.

## Known gaps in this pass

- The Garden's Voice page has no microphone level meter of its own; "Test mic" opens Settings,
  where the test lives.
- History, Notes, Recovery and the comparison view keep their own windows rather than becoming
  Garden pages. Review and Ask Ivy now open as compact peeks anchored above the pill, with the
  full transcript, change list, audio and tone controls behind one Details action. Ask Ivy uses
  the dark command palette with a sea-glass Accept so the rewrite card reads as part of the pill,
  not as another Paper page. Settings is the one surface the design puts inside the Garden, and
  it is the one that moved.
- The drawer's Plan row is not shown: the mock's quota card describes a product that does not
  exist (see 2 above). The Garden's Settings page has no Plan tab for the same reason.
- The mock's per-section vine is a stem that runs the length of each section. It is drawn that way
  now, and the last node's stem stops at the node rather than running to the window edge.
- The layout assertions are structural: `ThemeTests` pins the 720 px column, the 120 px gutter,
  the hosted Settings page and both palettes, and `IvySay.UiSmoke` renders the Garden and every
  Settings tab at 960 × 680 **and** at 760 × 520, checks that opening Settings creates no window,
  and checks that each vine node laid out with its full label.
- Nothing in this document was verified by rendering it. CI checks layout, colour tokens, control
  presence and the absence of banned vocabulary; a desktop pass (DPI 100–200 %, contrast,
  reduced motion) is still needed. `docs/TESTING.md` lists what to look at.
