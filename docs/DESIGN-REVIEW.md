# Ivy Say — a design review, and what was done about it

Written as an iOS design team would review it: started from what a person actually experiences,
in order, on a machine they have never used before. Then a triage of what could be fixed now,
what needed a decision from the owner, and what is out of scope for a Windows dictation tool.

Nothing here is a wish list. Every item marked **Done** is in this release and covered by a test.

---

## The short version

The app's engineering is stronger than its interface. The pipeline is careful — retraction
handling, focus verification, encrypted stores, a fallback chain — and almost none of that care
was reaching the screen. A first-time user met a settings window with five tabs before they had
seen a single word typed, could configure their way into a paragraph about "formatter routing",
and had no way to look at a note after deleting it.

The fixes fall into four groups: **one first run instead of a control panel**, **one line per
explanation instead of a paragraph**, **motion that shows state instead of sitting still**, and
**closing the loops the app opened** (Trash existed on disk but not on screen; the bar forgot
where it was put; the safest mode was hidden under a paragraph).

---

## What a new user met, in order

### 1. The first launch was a settings screen · **Done**

No key meant Settings opened with the key field expanded. Correct instinct, wrong container: five
tabs of every decision the product would ever ask, presented before the user had any model of what
the product is.

**Current implementation:** startup decides whether setup is needed before constructing the main
window, then opens the Home onboarding flow. A clean install is offered a three-step key, shortcut
and practice flow. It checks the key's shape locally; it does not verify the key with Groq until
use. The shortcut is tested against the registered binding and registration failures are shown,
with a path to choose another. The old standalone welcome window is not the startup flow.

The Windows first-run integration smoke test launches `App` with a clean local profile, checks
that Home onboarding is visible, confirms Windows registered the shortcut, and exercises the
shortcut message handler and practice completion. Its shortcut message and practice result are
simulated; a physical keyboard, live microphone and Groq request still need manual testing.

### 2. Five tabs, and the useful ones were last · **Done**

Order was General · Writing · Updates · My words · Advanced — version information before the
user's own vocabulary, and a tab called "Advanced" that was really "everything else".

**Now:** Start here · Extras · My words · Writing · Updates · Advanced. The two tabs a new user
can act on come first; the reference material comes last. Split out of the old General, which was
three unrelated cards in one scroll.

A UI smoke test asserts the order, because ordering is a design decision, not an implementation
detail.

### 3. Tab strip read as six buttons · **Done**

Every tab was a filled pill, so six items competed for attention with the one being read, and the
selection jumped between blocks.

**Now:** tabs sit on the same black as the page, separated by weight and an underline that grows
in over 220 ms. One accent, one indicator, nothing else competing.

### 4. Every change needed a Save button · **Partially done, deliberately**

**Now:** ordinary switches apply themselves 900 ms after the last change, and the footer says
what happened with a colour-coded dot. "Save" is still there for anyone who would rather press it.

Switches whose save path raises a confirmation dialog, and typed numbers, still wait for the
button — a dialog appearing under somebody who is still deciding is worse than the click it saves.
`NeedsConfirmation` is the explicit list, and `SaveState` says "Not saved yet. Press Save." rather
than "Saving…" while one of those is pending.

### 5. "Quit" sat next to "Close" and looked identical · **Done**

The most destructive control in the footer was one misclick from the most common one, and closing
the window did not quit the app — which is correct, and which made Quit worse for looking the same.
It also ignored unsaved work.

**Now:** labelled **Quit Ivy Say**, quiet grey rather than competing, tooltip explains it stops
dictation, and it asks first — with a different question if there is unsaved work. **Close** has a
tooltip saying it keeps the app running, and `Esc` closes the window.

### 6. Nothing anywhere said how to start dictating · **Done**

The shortcut appeared in a card, in a hint, in a menu badge and in a tooltip — never as a step.

**Now:** the welcome screen states the whole gesture in one sentence: *click any text box, press
<binding>, speak, then press it again.* It reads the shortcut that will actually be registered
rather than stating the default and being wrong for anyone who changed it.

---

## The writing

Already considerably shortened in the previous release; this pass finished the job and, more
importantly, fixed the vocabulary at the level a person actually thinks in.

| Was | Now |
|---|---|
| Personal Words & Corrections | Your words |
| How your words are formatted | How your words are tidied |
| Snippets | Things you can say |
| Make snippets from a note | Turn a note into a phrase |
| Spelling hints (optional) | Names it keeps getting wrong |
| Session Recovery | Get last text back |
| Formatting Style | Tone of the tidy-up |
| Optional Learning | Let Ivy Say learn from your fixes |
| Context Ivy Say uses | What Ivy Say can see |

**"Snippet" is gone from the interface entirely.** It is the word the code uses; it was never the
word a person uses. What a user has is a phrase they can say.

Three tests hold the line: no line over fifteen words, no internal vocabulary, and the settings
page under a word ceiling.

---

## Motion

The app was static in a way that read as unfinished rather than calm.

- The resting bar breathes; the level meter keeps a gentle motion at rest instead of dying between
  words; a finished dictation gets one small outward pulse; buttons press in with a spring; cards
  brighten their hairline under the pointer; note rows fade and rise when they change.
- All of it is skipped when Windows animations are off or high contrast is on, and the still
  interface is complete without it.
- **A correctness bug found on the way:** the bar's visual state was *guessed from the words in its
  status message* — it decided "processing" if the text contained "Thinking". Any rewording would
  have silently killed the animation. The state is now passed explicitly (`PillState`), which is
  what made the plain-language pass safe.

**Not done, and why:** a sound-toggle button placed on the bar itself. The bar is 10 px tall at
rest and every pixel of it is load-bearing. The setting is one line in Extras.

---

## Loops the app opened and did not close

### Trash existed on disk and nowhere on screen · **Done**

Delete a note and the window said *"You can bring it back"* — to a `Trash` folder with no
interface. A promise with no affordance is worse than no promise.

**Now:** a **Trash** button beside the search field. Deleted notes list there with their deletion
time, **Put back** restores one with its id intact (so its pin and its earlier copies return with
it), **Empty Trash** is explicit and confirmed. Restoring onto an existing note creates a second
note rather than overwriting something the user has been reading. Escape backs out of Trash before
it closes the window.

Seven-day retention was already implemented and is unchanged.

### The bar forgot where it was put · **Done**

Drag it, quit, relaunch: back to the middle. Moving something is a preference, and people put it
where their cursor lives.

**Now:** the horizontal anchor is remembered and restored, clamped to the current work area so a
position from a monitor that is no longer connected can never strand the bar off screen. Both the
remembering and the clamping are tested; the clamped-first-launch case is what a naive
implementation gets wrong.

### Dictation only reached the note while Notes had focus · **Done (with one deliberate limit)**

Reading a source in a browser with a note open and pressing the shortcut — the most likely thing
the feature is for — typed into the browser.

**Now:** with Notes open, a dictation goes to the note when Notes is in front, or when it was
started with **Speak this note**. The pill says *"Goes into your open note"* before you speak, so
the destination is never a surprise. The note does **not** steal focus when the text arrives.

**The limit:** dictating into a *different* app while a note happens to be open still goes to that
app, because intercepting it would be the exact opposite of what make the feature worth using.
This is the right default; it is worth knowing.

### The safest mode was hidden under a paragraph · **Done**

"How should Ivy Say insert text?" — the option that makes every dictation wait for an explicit
Insert — lived in Advanced, described in a sentence nobody reads. It is the app's best safety
feature and the hardest to find.

**Now:** the first time somebody recovers text — the one moment they have visibly needed a safety
net — the app offers review mode once, in plain words, without blocking the recovery they just
asked for. Declining is remembered. `ReviewOffer.ShouldOffer` is tested so it can never become a
nag or be offered to somebody already using it.

The real fix would be a proper first-run choice between "type it for me" and "let me check". That
needs a decision from the owner: it is a product promise, not a UI detail, and it would change
what a new user's first dictation feels like. **Not done on purpose.**

### Notes opened by silently creating a blank note · **Done**

First visit put the caret in an empty document with no explanation, and the "empty state" text was
invisible whenever it was needed — a single muted line floating in a large panel.

**Now:** opening on an empty folder shows a real empty state — a heading and a sentence — and
creating a note is one click or one keystroke. Deleting the last note returns to that state instead
of spawning a replacement.

---

## Smaller things, all Done

- **Escape** closes every secondary window (Comparison, History, Review, Recovery, Snippet draft,
  Note versions) and Settings, and backs out of Trash first. Not while a text field has focus.
- **The tray menu** now says "Get last text back" and "Tone of the tidy-up", matching the pill.
- **Notes rows** have a hover state and a left accent bar for the open note.
- **The settings footer** gained a save-state dot and lost the ambiguous button widths.
- **A "Make snippets" orphan**: three windows used the word; all now use "phrase".

---

## What was deliberately not done

- **A first-run choice of insertion mode.** See above: it changes the product's promise and needs
  an owner decision.
- **A microphone test button on the welcome screen.** It would help the minority whose mic is
  muted — but a brand-new user cannot fail it and read anything useful from it, and it delays the
  one thing that matters. The first dictation already reports a flat signal.
- **Redesigning the pill into a floating capsule with a notch affordance.** Ambitious and
  attractive, but it would break the top-edge anchoring, the centring contract and the collapsed
  bar's hit target, all of which are load-bearing and user-specified.
- **Notes sync, images, per-note sharing, meeting capture.** Out of scope for this release; the
  reference product does them, and they are a different project.
- **Localising the new copy.** The old strings were not localised either; doing half of it would
  be worse than doing none.

---

## Test coverage added

- `FirstRunTests` — welcome shown once, never to an existing install.
- The review offer (same file) — fires once, only after a recovery.
- `IslandGeometryTests` — a remembered bar position is clamped; a stale one cannot strand the bar.
- `PlainLanguageTests` — no line over fifteen words, no internal vocabulary, settings under budget.
- `UiSmoke` — tab order, welcome screen layout, key-shape rejection, and that the finish button
  does not appear before a key is saved.

389 unit tests and the full Windows UI smoke pass on CI.
