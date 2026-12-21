# Ivy Say — Remaining Work Plan

> **Superseded for implementation:** use `docs/REMAINING-WORK-PRD.md`. This file is retained only as the original sequencing note.

**Status:** Execution plan for founder review  
**Base:** `main` at `53717b2`  
**Scope:** The eight outstanding product items: atomic commit and one-click undo, memory-only failed-audio retry, pre-roll offer, earlier transcription, per-app language, eight-language UI localization, verified code-switching and RTL, and the offline engine/model manager.  
**Constraint:** ₹0 cash. No paid certificate, backend, translation vendor, model host or paid signing.

---

## 1. Verdict

This is not one release. It is three different kinds of work:

1. **Trust fixes** — small, local, shippable in days. One-click undo, memory-only retry, pre-roll offer, earlier transcription.
2. **Language work** — a translation and QA program, not a coding sprint. Per-app language is small; eight-language UI, RTL and verified code-switching are weeks.
3. **A second product** — the offline engine and model manager. It needs a spike, a go/no-go, and its own release.

**Do them in that order.** The fastest route to “complete” is not the order in the list. Start with the trust loop. Leave offline and eight-language UI for last.

**Realistic effort for one experienced .NET/WPF developer:** 100–150 working days. The P0 trust loop is 3–4 weeks. Eight-language UI plus RTL and code-switch verification is another 6–10 weeks. Offline is 6–10 weeks on its own. At ₹0 cash, the only real cost is time and native-speaker review.

---

## 2. What already exists — do not rebuild it

| Capability | Current state | What is actually missing |
|---|---|---|
| Atomic-style commit | `ProductDefaults.StreamDirect = false`; the app waits for the complete result and sends it through `Native.TypeTextBatch` in one `SendInput` call. `BatchInsertion` detects partial acceptance and refuses to retry. | A visible “not inserted yet” preview, a one-click Undo control, and tests that prove the direct-stream path cannot turn itself back on. |
| Quick undo | `UndoBuffer` remembers the last insertion for 60 seconds; `Ctrl+Alt+Z` replaces the polished text with the raw words; it refuses if the window or field changed. | A visible button in the pill and tray, a clear failure message, long-text limits, and tests. |
| Audio in memory | `MicrophoneKeeper` and `AudioRecorder` already hold 16 kHz PCM in memory, capped at 32 minutes; nothing is written to disk. | Retaining the last failed recording after the session ends, and a retry action. |
| Microphone always ready | `MicrophoneKeeper` keeps one handle open by default and discards idle samples. | A 300–500 ms ring buffer, opt-in, and the complaint-triggered offer. |
| Long dictation | `ChunkedTranscription` transcribes past two minutes and has a memory-safety stop near 32 minutes. | Starting earlier than 14 seconds; measuring whether it helps. |
| Per-app style | `AppStyleProfiles` already maps a process to learned style signals. | Per-app language mapping using the same pattern. |
| One-time offer hook | `ReviewOffer` and `OfferReviewModeOnce()` exist, but the offer is now a no-op because review is always on. | Reuse that exact moment for the pre-roll offer. |
| Local diagnostics | `DiagnosticsStore` is local and opt-in. | Add retry/pre-roll/chunk timing fields; never add audio. |

The important correction: **atomic commit is already the shipped design.** The missing work is making it legible and undoable, not rewriting the insertion pipeline.

---

## 3. Execution order

| # | Work | Size | Why this position | Exit gate |
|---|---|---|---|---|
| 1 | One-click undo + commit state | S (4–6 days) | Highest trust gain per day; builds on existing `UndoBuffer` | A user can undo the last insertion with one click and see why when it cannot be undone |
| 2 | Memory-only failed-audio retry | S/M (5–7 days) | Turns a lost dictation into a recoverable one; no privacy regression | A failed cloud call can be retried without re-recording; no audio file appears anywhere |
| 3 | Pre-roll offer | S/M (4–6 days) | Fixes clipped first words; `MicrophoneKeeper` already has the stream | Opt-in pre-roll works; the offer appears only after a real complaint and only once |
| 4 | Earlier transcription trial | M (5–8 days) | Perceived latency; must be measured, not guessed | p95 stop-to-text improves without a word-error regression; otherwise revert |
| 5 | Per-app language | S/M (3–5 days) | High value for code-switching; reuses app-style plumbing | WhatsApp can use auto/Hindi while VS Code stays English |
| 6 | Localization foundation + 3 languages | L (3–4 weeks) | Must exist before eight languages | Pseudo-locale passes, English/Hindi/Punjabi ship, no clipped layout |
| 7 | RTL + code-switch verification | M/L (3–5 weeks) | Needs a real RTL language and a recorded corpus | One RTL language tested end to end; code-switch accuracy measured and labelled |
| 8 | Eight-language UI | L (4–6 weeks after #6) | Translation and review, not code | Eight languages with review sign-off, not machine translation alone |
| 9 | Offline engine + model manager | XL (6–10 weeks) | Separate product risk; needs a spike | Airplane-mode dictation, verified model download, local-only mode proven |

**Do not run 8 and 9 in parallel with one developer.** Both are full-time tracks.

---

## 4. P0 — the trust loop (weeks 1–4)

### 4.1 One-click undo and visible commit state

**What exists**

- `IvySay/ProductDefaults.cs`: `StreamDirect = false`; the comment already says typing while words appear is unacceptable.
- `IvySay/Native.cs`: `TypeTextBatch` submits all Unicode key events in one `SendInput` array.
- `IvySay/BatchInsertion.cs`: checks the accepted count; never retries a partial submission.
- `IvySay/UndoBuffer.cs`: 60-second window, same window/control, restores raw text.
- `IvySay/MainWindow.xaml.cs`: `UndoLastDictation()` does the backspace-and-retype operation.

**What to change**

1. Add an `UndoButton` to `MainWindow.xaml` beside `RecoveryButton`, same 28 px size, visible for 10 seconds after a successful insertion. Click calls `UndoLastDictation()`.
2. Add “Undo last dictation” to the pill menu and the tray menu (`IvySay/NotificationArea.cs`).
3. Set the button’s `AutomationProperties.Name` and keep keyboard access; do not make it hover-only.
4. Show the state in plain words: `Typed. Undo` / `Not inserted yet` while formatting. Do not stream partial text into the target.
5. Add a test that asserts `ProductDefaults.StreamDirect` is false and that a fake direct path cannot be enabled by a preference file.
6. Add tests for: same field, focus moved, elapsed >60 s, recording active, emoji/surrogate pairs, RTL text, and a 500+ character insertion.
7. Decide what one-click undo does for very long text. Backspacing 5,000 characters is slow and can partially fail. Recommendation: show Undo only for insertions under a tested limit; above it, offer “Copy original words” with a clear explanation.

**Acceptance**

- After a normal insertion, one click restores the raw transcript in the same field.
- If focus moved, nothing is removed and the message says: “Click back where the text went, then undo.”
- If removal fails partway, the raw words are in Session recovery; no automatic retry.
- No bare punctuation key is registered globally.
- No partial text is ever typed while formatting is still running.

**Do not claim OS-level atomicity.** Say “nothing is typed until the whole result is ready.” Windows can still accept only part of a `SendInput` batch; the app handles that as a failure, not a guarantee.

### 4.2 Memory-only failed-audio retry

**What exists**

- The recorder holds PCM in memory.
- `SaveRecovery` holds failed *text*, not failed *audio*.
- `DictationHistory` is off by default and only runs after a successful insertion.
- After a network failure, the README tells the user to start a new dictation.

**What to change**

1. Add `IvySay/FailedDictation.cs`: an in-memory record with `byte[] Wav`, language, hints, microphone, formatting preferences, target window/control/process, failure category, and timestamp. **No file APIs, no JSON serialization, no history call.**
2. Retain only the most recent failed recording. Clear it on a new recording, successful retry, explicit discard, app exit, or a short timeout (10 minutes).
3. Show a `Retry` action only for transient failures: network, timeout, 5xx, 429. Do not offer it for invalid key, cancelled recording, review-required, or a partial insertion.
4. On retry:
   - If the original target is still foreground and the same control is focused, transcribe and insert normally.
   - If the target changed, transcribe and open `RecoveryWindow`; do not type into a different app.
   - Reuse the saved language/hints snapshot so the retry is the same request, not a new one with changed settings.
5. Add a `Discard` action. The pill must never silently keep audio after the user moves on.
6. Update README/privacy copy: “A failed recording is held in memory so you can retry it. It is never written to disk and is gone when Ivy Say exits.”
7. Tests:
   - Fake transcriber throws; assert the WAV is retained and can be retried.
   - Scan `%LOCALAPPDATA%\IvySay` and `%TEMP%` after the failure; assert no new WAV/Opus files.
   - `CrashGuard` output contains no audio or base64.
   - Retry with a changed foreground window opens recovery, never inserts.
   - New recording clears the previous failed buffer.

**Acceptance**

- A failed 30-second dictation can be retried without speaking again.
- The retry works after a network reconnect.
- No audio leaves memory except the explicit retry request to the provider.
- The failed audio is gone after exit or a new recording.

**Why not automatic retry:** a silent second upload can surprise the user and double-bill their Groq key. Manual retry is the zero-surprise default. If you later add automatic retry, do it once, with a visible status and a cancel action.

### 4.3 Pre-roll and the complaint-triggered offer

**What exists**

- `MicrophoneKeeper` keeps one handle open while Ivy Say runs; `OnData` currently discards every buffer when no dictation is active.
- `TryBeginCapture` clears the capture buffer.
- `OfferReviewModeOnce()` is called after recovery, but it only records a flag; there is no offer left.
- `Preferences.KeepMicrophoneReady` defaults to true.

**What to change**

1. Add a 500 ms ring buffer in `MicrophoneKeeper`. Only fill it when `PreRollEnabled` is true and no dictation is active.
2. On `TryBeginCapture`, prepend the ring buffer to the capture, then clear it. Mark `preRollUsed` in diagnostics (no audio).
3. Add `Preferences.PreRollEnabled = false` and `PreRollOfferSeen = false`. **Off by default.**
4. If `KeepMicrophoneReady` is false, pre-roll cannot work; the offer must say so and offer to turn the keeper on first, not silently fail.
5. Add a complaint path:
   - After `RecoverLast()` or a “Recording was too short” failure, call `PreRollOffer.ShouldOffer(...)`.
   - Show one dialog: “Lose the first word? Ivy Say can hold half a second of audio before you press the key, so the first sound is not clipped. It stays in memory, is never saved, and is only used when you dictate.”
   - Buttons: `Turn on pre-roll`, `Not now`, `Don't ask again`.
   - Never show it on first launch, never twice.
6. Show the mic state honestly. The microphone is already open when the keeper is on; pre-roll adds short retention, not a new always-listening claim.
7. Update `docs/SECURITY.md`, `README.md` and the settings copy. This is a privacy-relevant change and must be documented before shipping.
8. Tests:
   - Ring buffer length is exactly 500 ms; older audio is evicted.
   - Buffer is empty when pre-roll is off.
   - Buffer is cleared after capture, pause, discard, exit.
   - No disk write.
   - Offer appears once, only after a complaint, and not when pre-roll is already on.
   - With `KeepMicrophoneReady=false`, the offer explains the dependency.

**Acceptance**

- A first phoneme spoken just before the shortcut is present in the transcription.
- The app does not retain idle audio when the option is off.
- The option cannot be enabled without an explicit user action.
- The offer is one-time and dismissible.

### 4.4 Earlier transcription trial

**What exists**

- `IvySay/Preferences.cs`: `TranscribeAfterSeconds = 14`.
- `IvySay/ChunkedTranscription.cs`: threshold is clamped to `Math.Clamp(thresholdSeconds, 14, 120)`.
- Chunking starts only at a 350 ms quiet interval, with 250 ms overlap and a 2-second minimum tail.
- The connection is warmed when recording starts.

**What to change**

1. Replace the hard clamp with a named policy: `FirstChunkSeconds = 10`, `MinimumFirstChunk = 7`, `Tail = 2`, `Overlap = 0.25`.
2. Add local diagnostics: first chunk start, chunk count, post-stop wait, full-recording fallback count, and whether the transcript needed review.
3. Run a 20-recording comparison: 14 s vs 10 s, same microphone, same language, same model, same text. Include short (10–15 s), medium (30 s), long (60 s+), mixed Hindi/Punjabi/English, names, numbers, and self-corrections.
4. Measure:
   - p50/p95 stop-to-text wait
   - number of requests
   - word error rate against a manually corrected reference
   - full-recording fallback rate
5. Gate: ship 10 s only if p95 stop-to-text improves by at least 20% and WER does not regress by more than 2 points. Otherwise keep 14 s and publish the result internally.
6. Do not lower below 8 s without a VAD. The current energy gate is not a word-boundary detector; shorter fragments increase hallucinations and cost.

**Acceptance**

- A measured improvement, not a guessed one.
- No increase in “ambiguous chunk boundary” reviews.
- The setting is visible in diagnostics, not a hidden experiment.
- One-line rollback to 14 s.

---

## 5. P1 — language work (weeks 4–10)

### 5.1 Per-app language

**What exists**

- `AppStyleProfiles` maps a process name to learned style signals.
- `AppLabels` maps process names to human labels.
- `Preferences.Language` is global and limited to `auto`, `en`, `hi`, `pa`.

**What to change**

1. Add `AppLanguageProfiles` to `PersonalizationStore`: process name → language code. It is local, non-sensitive, and never uploaded except as the selected language hint.
2. Add a “Language for this app” list in Settings or the Garden’s Voice page, using `AppLabels` for names. Default: “Use global language.”
3. Resolve the language at recording start from the target process; fall back to the global choice.
4. Show the resolved language in the pill tooltip and diagnostics. Do not show a second chip unless it fits.
5. Expand the supported language registry before adding per-app entries. Do not store a code the transcriber cannot use.
6. Tests: known app override, unknown app fallback, app closed mid-recording, settings changed mid-recording (snapshot semantics), and no override leaking to another app.

**Acceptance**

- A user can set WhatsApp to auto/Hindi and VS Code to English.
- The override is local and visible.
- The global language still works for every other app.

**Effort:** 3–5 days.

### 5.2 Localization foundation and the first three languages

**What exists**

- No `.resx`, no resource files, no UI-language preference.
- Roughly 879 quoted strings in C# (many diagnostic/internal) and 113 `Text=` attributes in XAML.
- `Preferences.Language` is the **dictation** language, not the UI language. Do not conflate them.

**What to change**

1. Add `Preferences.UiLanguage` (default: system culture, fallback English) and a separate `SupportedUiLanguages` list.
2. Add `Strings.resx` plus a generated `Strings` accessor. Use `{x:Static}` in XAML and `Strings.Key` in code.
3. Do not externalize diagnostics, log text, provider prompts, or internal exception messages. Externalize only user-facing UI, onboarding, settings, errors, buttons, and recovery copy.
4. Require a restart for a UI-language change in v1. Dynamic switching adds complexity for little value.
5. Add a pseudo-locale (`qps-ploc`) with 30% expansion and test every window at 100%, 125%, and 150% scaling.
6. Add screenshots to the QA checklist for: first run, settings, Garden, pill, recovery, history, notes, update dialog, and error states.
7. Ship English, Hindi, Punjabi first. These are the languages the product can actually transcribe and the founder can review.
8. Add a visible “Translation reviewed by …” or “Community translation” note. Never machine-translate legal, privacy, or security copy without human review.

**Acceptance**

- No hardcoded user-facing string remains in the localized surfaces.
- No clipped or overlapping text at 150% scaling.
- Keyboard navigation and screen-reader names still work.
- A missing key falls back to English, never to a blank control.

**Effort:** 6–10 days for the foundation; 2–4 days per language after that.

### 5.3 The eight-language question

The list says “eight-language UI localization,” but the app currently transcribes three languages. A Tamil UI that cannot type Tamil is a broken promise. Decide one of these:

- **Recommended:** eight Indian languages with matching dictation coverage — English, Hindi, Punjabi, Bengali, Marathi, Tamil, Telugu, Urdu. Urdu gives you a real RTL test. This fits the wedge.
- **Global option:** English, Hindi, Punjabi, Spanish, Portuguese, Arabic, French, Indonesian. This is a different product and needs different speech QA.

Do not localize the UI into eight languages before the transcriber supports the same eight at least in beta. Otherwise the translation is cosmetic.

At ₹0, use design partners and community review. Machine translation is acceptable for low-risk strings only. Professional review of 4,000 strings across seven languages is not a ₹0 item; it is a later paid step.

---

## 6. P2 — RTL and verified code-switching

### 6.1 RTL support

**What exists**

- No `FlowDirection` handling.
- Custom-drawn pill geometry and fixed margins.
- `InsertionGuard` rejects Unicode bidi control characters, but not Arabic/Hebrew letters.
- Custom fonts are Latin-first; WPF will fall back for missing glyphs, but the result is untested.

**What to change**

1. Choose one RTL language. Urdu is the best fit for the Indian wedge; Arabic is the global choice.
2. Set `FlowDirection` on each window root from the UI culture; mirror layout, not the brand mark.
3. Audit `MainWindow.xaml`’s `Canvas.Left` and `IslandGeometry` math. The pill is centered; the menu and text alignment still need mirroring.
4. Audit `SettingsView`, `GardenWindow`, `NotesWindow`, `HistoryWindow`, `RecoveryWindow`, `IvyDialog`, and the tray menu.
5. Test font fallback for Arabic/Urdu glyphs at 100–150% scaling.
6. Test insertion into Notepad, Word, Chrome, and a chat app with mixed RTL/LTR text, numbers, and punctuation. Do not inject invisible bidi control characters.
7. Add bidi unit tests for `InsertionGuard`, `UndoBuffer.InsertedLength`, and `DirectStreamBuffer` surrogate handling.

**Acceptance**

- The UI is usable right-to-left without clipped labels or reversed controls.
- Mixed RTL/LTR dictation inserts in the expected order.
- Undo removes the correct number of text elements.
- One RTL language is tested end to end before claiming RTL support.

**Effort:** 5–8 days after localization.

### 6.2 Verified code-switching

This is not a code change first. It is a corpus and a review process.

1. Build a manifest of 50 utterances per pair (English–Hindi, Hindi–Punjabi, English–Punjabi), three speakers, quiet and noisy, with names, numbers, dates, and code terms.
2. Store only consented recordings outside the repo; keep the manifest and expected text in `docs/` or a private folder.
3. Add a local harness: WAV + manifest → Groq transcription with `auto`, `en`, `hi`, `pa` → CSV of WER/CER and human notes.
4. Compare `auto` against explicit languages. Decide the default from evidence, not preference.
5. Label results “beta” until native reviewers sign off. Do not write “verified code-switching” in marketing before then.
6. If `auto` wins for mixed speech and ties for monolingual, make it the default for new installs; otherwise keep `en` and let per-app overrides handle mixed use.

**Acceptance**

- A repeatable evaluation exists.
- The default language choice is justified by the corpus.
- Marketing uses “supports mixed English/Hindi/Punjabi” only after review, and never claims perfect accuracy.

**Effort:** 10–15 days, mostly recording and review, not coding.

---

## 7. P3 — offline engine and model management

### 7.1 Do a five-day spike first

Do not start with a model manager. Prove the engine on the target hardware.

1. Prototype `Whisper.net` (MIT) or `whisper.cpp` (MIT) outside the WPF app.
2. Test `ggml-small` and `ggml-large-v3-turbo` quantized models on at least three machines: a modern laptop, a 4-year-old i5, and a low-power device.
3. Measure real-time factor (RTF), RAM, cold-start, and accuracy on the code-switch corpus.
4. Gate: local transcription must be faster than real time for the selected model on the minimum supported CPU; otherwise it is an “offline batch” feature, not a dictation engine.
5. Check licences and redistribution terms before shipping any binary or model.

If the gate fails, stop. Put the time into cloud reliability and the trust loop instead. Do not ship a slow offline mode to win a checklist.

### 7.2 If the gate passes

1. Add `LocalWhisperTranscriber : ITranscriber` behind the existing interface. `SessionCoordinator` already accepts an `ITranscriber`.
2. Add a model manager:
   - catalogue with size, RAM, languages, licence, source URL and SHA-256
   - download with resume and checksum verification
   - disk usage, delete, and “verify files”
   - no model bundled in the installer
3. Add provider choice: `Auto`, `Cloud`, `Local only`. Show the active engine in the pill and diagnostics.
4. Fallback order: local → cloud only when the user chose Auto; never send audio to the cloud in Local only.
5. Keep failed audio in memory for retry, exactly as in 4.2. If a local model is installed, offer “Try on this PC” as a retry path.
6. Add an offline queue only if it can be memory-only. A disk queue of failed audio contradicts the privacy promise.
7. Update privacy, security, README and website copy before the first build ships.

**Acceptance**

- Airplane mode: install a model, dictate, get text.
- Local-only mode sends zero audio bytes to Groq (prove with a proxy or network capture).
- A corrupt or partial model is rejected by checksum and never loaded.
- Uninstalling the app offers to remove downloaded models.
- The UI says which engine produced the text.

**Effort:** 6–10 weeks after the spike, including packaging and QA.

---

## 8. What not to do now

- **Do not start with the offline engine.** It is the largest item and the easiest to sink six weeks into before the trust loop is finished.
- **Do not start with eight-language UI.** Localize only the languages the transcriber supports; otherwise the UI promises more than the product can do.
- **Do not auto-enable pre-roll.** It changes the privacy story. Offer it after a real complaint, once.
- **Do not call `SendInput` atomic.** Say “nothing is inserted until the result is ready.” Test partial acceptance.
- **Do not backspace 5,000 characters for undo.** Cap automated undo at a tested length; offer copy-original above it.
- **Do not machine-translate privacy, security or legal copy.**
- **Do not claim “verified code-switching” or “RTL support” without the corpus and the end-to-end test.**
- **Do not add telemetry to measure any of this.** Use local diagnostics and consented design-partner tests.

---

## 9. The first PR

**Branch from `main` at `53717b2`.** The current session branch is a docs branch; do not build app code on top of it.

**PR 1: “Make the commit visible and undoable”**

1. `IvySay/MainWindow.xaml`: add the Undo button and `AutomationProperties.Name`.
2. `IvySay/MainWindow.xaml.cs`: show it after `undoBuffer.Remember`; hide on new recording/idle; route to `UndoLastDictation`; add the tray/menu entry.
3. `IvySay/NotificationArea.cs`: add “Undo last dictation,” enabled only when undo is available.
4. `IvySay.Tests/UndoBufferTests.cs`: add the focus/time/busy/long-text/RTL cases.
5. `IvySay.Tests/BatchInsertionTests.cs`: assert partial acceptance throws and is never retried.
6. `IvySay.Tests/ProductDefaultsTests.cs`: assert `StreamDirect` stays false.
7. No new dependency, no settings, no migration.

**Done when:** on a clean Windows 11 install, dictate one sentence, click Undo once, and the raw words are back. Move focus first and confirm nothing is removed and the message is clear.

Then PR 2 is memory-only retry. Do not combine them; the privacy tests need to stand alone.

---

## 10. Open decisions

| ID | Decision | Recommendation |
|---|---|---|
| R1 | Is undo one click, a keyboard shortcut, or both? | Both; button for discovery, `Ctrl+Alt+Z` for speed |
| R2 | Long-text undo limit? | Test; above the limit, copy original instead of backspacing |
| R3 | Retry automatic or manual? | Manual first; one automatic retry only with visible status and cancel |
| R4 | Pre-roll default? | Off; opt-in after a complaint |
| R5 | Pre-roll length? | 500 ms; measure before increasing |
| R6 | Eight UI languages? | Eight Indian languages with matching dictation, or defer |
| R7 | RTL language? | Urdu for the Indian wedge; Arabic if going global |
| R8 | Earlier transcription default? | 10 s only after the 20-recording gate; otherwise 14 s |
| R9 | Local model target? | Small quantized for low-end; large-v3-turbo for quality; never bundle |
| R10 | Remove the dead `StreamDirect` path? | Keep it behind a test-only constant or delete it; do not let a preference enable it |

---

## 11. Definition of done for the whole list

A new user on a clean Windows 11 PC can:

1. Install from the Store and finish onboarding without a terminal.
2. Dictate into any app in under 90 seconds from launch.
3. See that text is not inserted until it is ready.
4. Undo the last insertion with one click.
5. Retry a failed cloud dictation without speaking again, with no failed audio on disk.
6. Enable pre-roll after a real first-word complaint, not before.
7. Use per-app language overrides.
8. Use the UI in eight languages without clipped layout.
9. Dictate RTL text in one tested language.
10. Install a local model, switch to Local only, and dictate in airplane mode.
11. Read a published, honest code-switch evaluation instead of a marketing claim.

That is the complete list. The order in section 3 is the shortest path to it.
