# Ivy Say — Remaining Features PRD

**Product:** Ivy Say for Windows  
**Document:** Product requirements for the eight outstanding features  
**Version:** 1.0  
**Status:** Ready for implementation  
**Base:** `main` at `53717b2`  
**Audience:** the implementing agent, and the founder reviewing each pull request  
**Normative words:** MUST, MUST NOT, SHOULD, MAY

---

## 0. How the implementing agent must use this document

1. Work from `main`, not from a docs-only branch. One pull request per feature in section 7. Do not combine features into one PR.
2. Implement only what this PRD specifies. If a requirement conflicts with the current code or with another requirement, stop and ask. Do not guess.
3. A feature is not complete until its functional requirements, acceptance criteria, unit tests, manual test notes, and documentation updates are all present.
4. Run `dotnet build`, `dotnet test`, and the UI smoke test before opening a PR. Put the commands and results in the PR description.
5. No paid service, certificate, backend, translation vendor, analytics service, or model host may be added. The cash budget is ₹0.
6. No telemetry. Diagnostics remain local and opt-in.
7. No new network request may carry audio except the existing explicit Groq transcription request. Model downloads are the only new network feature.
8. Do not claim a feature is “verified”, “atomic”, “offline”, “RTL”, or “code-switching ready” unless its acceptance gate in this document has passed.
9. Do not put audio, transcripts, keys, or user text in logs, crash reports, diagnostics, test fixtures, or the repository.
10. When a requirement names a default, that default is a product decision. Do not change it without a written decision in section 18.
11. This PRD may live on a docs-only branch. Read it there, then create the implementation branch from `origin/main`. Do not use the docs branch as the implementation base, and do not commit this PRD into a feature PR.

### 0.1 Clean branch requirement

- Base every feature branch on `origin/main` at `53717b2` or newer.
- One feature per branch. A branch must contain only that feature's commits.
- Before starting, confirm the branch has no unrelated commits:

```text
git fetch origin
git switch --create feat/a1-commit-undo origin/main
git log --oneline origin/main..HEAD   # must be empty before work starts
```

- The PRD is a reference. Read it from the docs branch without copying it into the feature branch:

```text
git show origin/arena/6e2bfcff-ivy-say-v0-1:docs/REMAINING-WORK-PRD.md > /tmp/ivy-remaining-work-prd.md
```

- A1 and A2 are separate branches and separate PRs. Do not stack them or reuse a branch that already contains pre-roll, language, or other feature work.
- If a branch already contains unrelated feature work, discard it. Do not try to split a dirty branch; create a fresh one from `origin/main`.
- Group A may use existing English literals because the localization framework lands in B2. A1–A4 MUST list their new strings in the PR description so B2 can extract them. Do not add `Strings.resx` just for A1.

---

## 1. Summary

Ivy Say has a working Windows dictation core: one-key capture, cloud transcription, cleanup, insertion, recovery, quick undo, local diagnostics, long-session chunking, per-app style learning, and a first-run flow. The remaining work closes the gaps that decide whether the product feels trustworthy, multilingual, and usable without a network.

This PRD covers eight items:

1. Atomic commit and one-click undo.
2. Memory-only failed-audio retry.
3. Pre-roll and the complaint-triggered offer.
4. Earlier transcription.
5. Per-app language settings.
6. Eight-language UI localization and RTL support.
7. Verified code-switching.
8. Offline engine and model management.

The requirements are grouped into three delivery groups by dependency, not by calendar:

- **Group A — Trust:** items 1–4.
- **Group B — Language:** items 5–7.
- **Group C — Offline:** item 8.

Group A must be complete before Group B. Group C must not begin until Group A is merged and stable.

---

## 2. Problem

A user can dictate, but the product still loses trust at the edges:

- Text is inserted only after formatting, but the app does not show that clearly, and undo is a hidden keyboard shortcut.
- A network failure loses the recording; the user must speak again.
- The first phoneme can be clipped because capture starts on the shortcut.
- Long dictations wait until a 14-second threshold before background transcription starts.
- Language is global; a user cannot keep WhatsApp in mixed Hindi/English and VS Code in English.
- The UI is English-only and has no RTL layout.
- Code-switching is advertised in the interface but has never been measured.
- The app is internet-only; there is no local engine, no model management, and no usable offline path.

These are not cosmetic gaps. They are the difference between “a promising dictation app” and “the dictation app I trust with my work.”

---

## 3. Goals and non-goals

### 3.1 Goals

| ID | Goal | Measure |
|---|---|---|
| G1 | A completed dictation is visibly one commit and can be undone in one click | Undo succeeds in the same field; no partial text is typed while formatting |
| G2 | A transient failure does not force the user to speak again | Retry succeeds without re-recording; no audio file is created |
| G3 | The first word is not clipped | Pre-roll captures the 500 ms before the shortcut when enabled |
| G4 | Long dictation feels faster | p95 stop-to-text improves without a word-error regression |
| G5 | Language can follow the app | Per-app override resolves correctly and is local-only |
| G6 | The UI works in eight languages, including one RTL language | No clipped text at 150%; Urdu is usable end to end |
| G7 | Code-switching claims are evidence-based | Published internal evaluation with native review |
| G8 | Dictation works without a network | Airplane-mode dictation with a verified local model; local-only sends zero audio bytes |
| G9 | The product remains private and account-free | No telemetry, no account, no audio on disk |

### 3.2 Non-goals

- No web app, mobile app, team admin, billing, or accounts.
- No cloud sync, meeting transcription, speaker diarization, or translation.
- No model training or fine-tuning.
- No GPU acceleration in this scope.
- No ARM64 build in this scope.
- No real-time UI language switching; a restart is acceptable.
- No bundled model in the installer.
- No automatic cloud upload in Local only mode.
- No telemetry or remote feature flags.
- No paid translation or model hosting.
- No visual redesign. Use the existing design system and window structure.

---

## 4. Users and jobs

### Persona 1 — Anika, marketing manager, Chandigarh

Writes in WhatsApp, Gmail and Word. Mixes English, Hindi and Punjabi in one sentence. Wants the first word captured, the text cleaned, and a visible way to take it back. Does not want an account.

### Persona 2 — Rohan, developer, Bengaluru

Dictates commit messages and Slack replies in English; occasionally Hindi. Wants VS Code to stay English while chat can auto-detect. Cares about no partial text in a terminal and about undo being obvious.

### Persona 3 — Simran, consultant, travels weekly

Works on flights and in client offices with restricted networks. Wants a local model, a clear download, and a local-only switch that provably sends no audio.

### Persona 4 — Meera, Punjabi-first user

Wants a Punjabi UI, Punjabi dictation, and no English-only error messages. Uses a right-to-left language at home and expects the interface not to break.

### Jobs to be done

- “When I finish speaking, show me that nothing was typed until the whole result was ready, and let me undo it in one click.”
- “When the network fails, let me retry the same recording instead of saying it again.”
- “When the first word is missing, offer a fix once, without turning on always-listening by surprise.”
- “When I dictate for a minute, start transcribing before I stop.”
- “When I switch apps, use the language I chose for that app.”
- “When I use the app in my language, everything is translated and laid out correctly.”
- “When I dictate mixed languages, tell me honestly how well it works.”
- “When I have no network, let me install a local model and dictate.”

---

## 5. Product principles

1. **Nothing is typed until it is ready.** The target app never receives partial formatting output.
2. **The user can always take it back.** The last insertion has a visible, one-click undo within its safe window.
3. **Failed audio is never written to disk.** It lives in memory only, for as long as a retry is plausible.
4. **Privacy changes are opt-in.** Pre-roll, local models, and cloud fallback are explicit.
5. **No silent uploads.** In Local only mode, no audio leaves the PC. In Auto, a local failure never silently uploads to the cloud.
6. **Claims require evidence.** “Verified code-switching,” “RTL,” and “offline” are test results, not labels.
7. **One source of truth per setting.** Do not duplicate a language or model setting across screens.
8. **English is the source language, not the only language.** Every user-facing string goes through the localization layer.
9. **Accessibility is part of done.** Keyboard access, screen-reader names, contrast, and reduced motion are acceptance criteria.
10. **₹0 means no new recurring cost.** MIT/OSS runtimes, free model hosting, community translation review.

---

## 6. Current state and assumptions

| Area | Current implementation | Implication |
|---|---|---|
| Insertion | `ProductDefaults.StreamDirect = false`; `Native.TypeTextBatch` sends one `SendInput` array; `BatchInsertion` refuses partial retry | Atomic-style commit already exists; add visibility and undo, do not rebuild |
| Undo | `UndoBuffer` remembers 60 s; `Ctrl+Alt+Z`; same window/control; raw text restored | Add one-click UI, tray item, long-text policy, tests |
| Recording | `AudioRecorder` / `MicrophoneKeeper` hold 16 kHz mono PCM in memory; 32-minute ceiling | Add failed-audio retention and pre-roll ring buffer |
| Mic lifetime | `MicrophoneKeeper` keeps one handle open by default; idle samples discarded | Pre-roll can reuse the stream; it is a privacy change and must be opt-in |
| Chunking | `ChunkedTranscription` clamps threshold to 14–120 s; 350 ms quiet cut; 250 ms overlap; 2 s tail | Lower to 10 s behind a measured gate |
| Language | `Preferences.Language` supports `auto/en/hi/pa`; global only | Add language registry and per-app profiles |
| UI strings | Hardcoded in XAML and C#; roughly 879 quoted C# literals and 113 `Text=` attributes | Add `.resx`, triage user-facing strings, do not translate diagnostics |
| RTL | No `FlowDirection` handling; custom pill geometry | Audit and implement |
| Offline | None; Groq is the only transcriber | Add local transcriber + model manager behind the existing `ITranscriber` interface |
| Offers | `ReviewOffer` / `OfferReviewModeOnce()` is now a no-op | Reuse the recovery moment for the pre-roll offer |
| Diagnostics | `DiagnosticsStore` local, opt-in | Add non-content metrics for the new features |

**Assumption:** the app remains Windows 10/11 x64, .NET 8 WPF, per-user install. No new backend.

---

## 7. Delivery groups and pull-request boundaries

This is a dependency grouping, not a schedule.

### Group A — Trust

| PR | Feature | Depends on |
|---|---|---|
| A1 | Atomic commit state + one-click undo | none |
| A2 | Memory-only failed-audio retry | A1 |
| A3 | Pre-roll + complaint-triggered offer | A1, A2 |
| A4 | Earlier transcription | A1, A2; evaluation corpus |

**A1 boundary:** `IvySay/MainWindow.xaml`, `IvySay/MainWindow.xaml.cs`, `IvySay/NotificationArea.cs`, `IvySay/UndoBuffer.cs`, and the related tests. A1 MUST NOT include pre-roll, retry, language, model, or localization-framework changes. If the base branch already contains any of those, A1 is being built on the wrong branch.

### Group B — Language

| PR | Feature | Depends on |
|---|---|---|
| B1 | Per-app language | language registry from B2 can land first or with it |
| B2 | Localization foundation + eight locales | none, but must not start before Group A is stable |
| B3 | RTL layout + Urdu end-to-end | B2 |
| B4 | Code-switching evaluation and claims | B2, corpus recordings |

### Group C — Offline

| PR | Feature | Depends on |
|---|---|---|
| C1 | Local engine spike + `LocalWhisperTranscriber` | Group A stable |
| C2 | Model catalogue and download manager | C1 |
| C3 | Provider modes, fallback, UI, docs | C1, C2 |

**Rule:** each PR must be independently reviewable and revertible. A1 and A2 must not be combined; their privacy tests are different.

---

## 8. Cross-cutting requirements

### 8.1 Privacy and data

- **XR-01** No feature may write audio, transcripts, keys, or window titles to disk unless the user has explicitly enabled encrypted history.
- **XR-02** Failed audio is memory-only. It must not be serialized, cached, paged to a temp file, or included in crash reports.
- **XR-03** Pre-roll audio is memory-only, opt-in, and cleared continuously and on exit.
- **XR-04** In Local only mode, no audio, no warmup request, and no transcription request may reach Groq. Prove with a network capture or a local proxy.
- **XR-05** A local-model failure in Auto mode must not silently upload to the cloud. Offer an explicit “Try cloud” action.
- **XR-06** Diagnostics may record counts, timings, categories, engine IDs, and model IDs. Diagnostics must never record text, audio, keys, window titles, file paths, or website names.
- **XR-07** Any new setting that changes data handling defaults to the privacy-preserving value.
- **XR-08** Update `README.md`, `docs/SECURITY.md`, `docs/UPDATES.md` where relevant, and create `docs/PRIVACY.md` with the data map before release.

### 8.2 Localization and accessibility

- **XR-09** From Group B onward, every user-facing string added by these features MUST go through `Strings.resx`; no new hardcoded English in XAML or C#. Group A is exempt because B2 owns the localization foundation; A1–A4 strings are added in English and listed for extraction in the PR.
- **XR-10** Every new control must have an accessible name, keyboard access, visible focus, and high-contrast behavior.
- **XR-11** All animations must respect Windows “Show animations” and high contrast; the unanimated interface must be complete.
- **XR-12** Layouts must survive 30% text expansion and 150% display scaling without clipping or overlapping.

### 8.3 Reliability

- **XR-13** No new feature may block the UI thread for longer than 50 ms. Model downloads and local inference must be asynchronous and cancellable.
- **XR-14** No feature may auto-retry an insertion. Retrying typed text can duplicate or execute it.
- **XR-15** Every new failure path must leave the user with either a retry, a recovery copy, or a clear next action.
- **XR-16** The app must still start and dictate through Groq when no local model is installed.

### 8.4 Dependencies and licensing

- **XR-17** New dependencies must be MIT/BSD/Apache-compatible, free, and recorded in `docs/THIRD-PARTY-NOTICES.md`.
- **XR-18** Model licences must be recorded in the catalogue and shown before download.
- **XR-19** No new dependency may phone home, collect analytics, or require an account.
- **XR-20** Model files are never committed to Git.

---

## 9. Feature requirements

### 9.1 Atomic commit and one-click undo

#### 9.1.1 Summary

The user sees that Ivy Say is still preparing text and that nothing has been typed yet. When the whole result is ready, it is sent to the target as one commit. The last commit can be taken back with a visible Undo control, the existing shortcut, or the tray menu.

#### 9.1.2 User stories

- As a user, I want to know that the text is not being typed while it is still being cleaned, so I do not worry about half-written sentences.
- As a user, I want one obvious control to remove the last thing Ivy Say typed and put my raw words back.
- As a user, if the text went into the wrong place or I changed my mind, I want the app to refuse to remove anything it cannot prove is still mine.

#### 9.1.3 Functional requirements

- **AC-01** The target app MUST NOT receive any text while transcription or formatting is still running. `StreamDirect` MUST remain `false`.
- **AC-02** A saved preference file MUST NOT be able to enable direct streaming. The dead direct-stream path MUST be either removed or guarded by a compile-time constant that tests assert is false.
- **AC-03** While processing, the pill MUST show a working state with the plain-language detail “Not inserted yet” (localized).
- **AC-04** If a preview is shown, it MUST be inside Ivy Say’s own UI, MUST be truncated to 120 characters with an ellipsis, and MUST NOT be sent to the target. A preview is optional; the “not inserted yet” state is required.
- **AC-05** On completion, the app MUST insert the complete result through `TypeTextBatch` in one `SendInput` batch. If Windows accepts fewer events than expected, the app MUST throw, MUST NOT retry, and MUST preserve the result in Session recovery.
- **AC-06** After a successful insertion, the pill MUST show an Undo button for 10 seconds. The pill button MUST be pointer-only and MUST NOT take focus, because activating the non-activated pill would steal focus from the target app. The Undo action MUST be keyboard reachable through `Ctrl+Alt+Z` and the tray menu. The button MUST expose the accelerator key and help text naming both routes, and MUST have the accessible name that matches its current action.
- **AC-07** The tray menu MUST include “Undo last dictation”. It MUST be disabled when no undo is available.
- **AC-08** The existing `Ctrl+Alt+Z` shortcut MUST continue to work.
- **AC-09** Undo MUST replace the inserted text with the raw transcript, not with the polished text.
- **AC-10** Undo MUST be available only when all of these are true: an entry exists; the app is not busy or recording; the insertion is at most 60 seconds old; the original window is foreground; the original control is still focused (when a control handle was captured).
- **AC-11** If undo is not available, the app MUST say why in one sentence: “Nothing to undo yet”, “Finish, then undo”, “Too long ago to undo”, or “Click back where the text went, then undo.”
- **AC-12** If the original target is no longer focused, the app MUST NOT remove any text. It MUST NOT send a synthetic click, Escape, or selection to the target.
- **AC-13** Automated undo MUST be limited to insertions of at most 1,000 text elements. Above that, the control MUST become “Copy original words” and MUST NOT send 1,000+ backspaces. The exact cap is a constant with a test.
- **AC-14** If undo fails partway, the app MUST stop, MUST NOT retry, MUST clear the undo entry, and MUST save the raw words to Session recovery with an explanation.
- **AC-15** Undo MUST NOT be offered for in-app Notes or the Garden practice field; those surfaces have their own editing model. The app MUST NOT try to backspace an in-app editor through the global path.
- **AC-16** Diagnostics MAY record commit duration, inserted text-element count, undo offered/used/failed, and failure category. They MUST NOT record the text.
- **AC-17** The pill MUST hide the Undo button when a new recording starts, when the window is collapsed to idle, or after the 10-second visibility window.

#### 9.1.4 UX and copy

| State | Title | Detail | Control |
|---|---|---|---|
| Preparing | “Tidying…” | “Not inserted yet” | none |
| Inserted | “Typed” | “Undo if that was wrong” | `Undo` |
| Undo unavailable | “Nothing undone” | reason from AC-11 | none |
| Undoing | “Retracting…” | “Removing that last dictation” | disabled |
| Undone | “Undone” | “Your original words are back” | none |
| Partial failure | “Needs a quick look” | “Some text may have been removed; your original words are in recovery” | `View` |

#### 9.1.5 Acceptance criteria

1. Dictate one sentence into Notepad. While the pill says “Tidying…”, confirm Notepad receives nothing. After completion, confirm the full sentence appears once.
2. Click `Undo` once. Confirm the polished sentence is replaced by the raw transcript, with one space, and the pill says “Undone”.
3. Move focus to another app before clicking Undo. Confirm nothing is removed and the message says to click back.
4. Wait more than 60 seconds. Confirm Undo reports “Too long ago to undo”.
5. Start a recording. Confirm Undo is unavailable and reports “Finish, then undo”.
6. Dictate a sentence where cleanup changes nothing. Confirm no Undo is offered.
7. Insert 1,001 text elements; confirm automated undo is not offered and “Copy original words” is available.
8. Insert an emoji and a surrogate pair; confirm undo removes one text element per character and does not split the pair.
9. Insert RTL text; confirm the undo count matches the target’s text elements.
10. Force a fake inserter to accept only half the batch. Confirm the app throws, does not retry, and opens recovery.
11. Confirm `ProductDefaults.StreamDirect` is false and a test fails if it changes.
12. Confirm the tray item is disabled before any insertion and enabled after one.
13. Confirm the pill Undo button is pointer-only: it cannot take keyboard focus and does not activate the pill. Confirm its help text names `Ctrl+Alt+Z` and the tray menu.
14. Use `Ctrl+Alt+Z` and the tray item separately; confirm both perform the same Undo or Copy action as the pill button.

#### 9.1.6 Out of scope

- OS-level transactional insertion.
- Clipboard-based paste as the default path.
- Undo history beyond the last insertion.
- Undo across app restarts.

---

### 9.2 Memory-only failed-audio retry

#### 9.2.1 Summary

When a recording has been captured but transcription or formatting fails for a transient reason, Ivy Say keeps that recording in memory and offers a Retry action. The user does not have to speak again, and no audio file is created.

#### 9.2.2 User stories

- As a user, when the network drops after I speak, I want to retry the same recording.
- As a privacy-conscious user, I want the failed recording gone when I discard it, start a new one, or quit.
- As a user, I do not want the app to type into a different app because I clicked Retry after switching windows.

#### 9.2.3 Functional requirements

- **RT-01** The app MUST retain the most recent failed recording in memory as PCM/WAV bytes. No file APIs, no JSON, no history, no crash-report attachment.
- **RT-02** Retention MUST apply only after capture succeeded and a transient failure occurred during transcription, formatting, or the provider request.
- **RT-03** The following are NOT retryable: missing/invalid key, cancelled recording, recording too short, review-required target, partial insertion, non-transient 4xx other than 429, and explicit user cancellation. The app MAY still show Session recovery for text.
- **RT-04** Transient categories are: network/transport failure, timeout, HTTP 408, HTTP 429, HTTP 5xx, and an unreadable provider response.
- **RT-05** Only one failed recording may be retained. A new recording MUST clear the previous one.
- **RT-06** The buffer MUST be cleared on successful retry, explicit discard, new recording, app exit, and 10 minutes after the failure.
- **RT-07** The Retry action MUST be visible in the pill and in the tray/menu while the buffer exists. It MUST be keyboard reachable and localized.
- **RT-08** A retry MUST use the saved language, hints, microphone, model, compression, and formatting snapshot from the failed session, not the current settings.
- **RT-09** A retry MUST re-check the original foreground window and focused control before inserting.
- **RT-10** If the original target is no longer foreground, the retry MUST transcribe the audio and open `RecoveryWindow`; it MUST NOT insert into the new foreground app.
- **RT-11** A retry MUST be cancellable. Cancellation MUST keep or clear the buffer according to the user’s action: “Cancel retry” keeps it; “Discard” clears it.
- **RT-12** The app MUST NOT automatically re-upload on network reconnect. Retry is user-initiated.
- **RT-13** The failed audio MUST be capped at 64 MiB. If a recording exceeds the cap, the app MUST not retain it and MUST say that the recording was too large to retry.
- **RT-14** Diagnostics MAY record failure category, retry offered/used/succeeded/failed, byte size bucket, and elapsed time. They MUST NOT record audio, text, or a hash of the audio.
- **RT-15** `CrashGuard` MUST NOT receive or serialize the failed-audio object.
- **RT-16** Memory-only retention MUST be covered by a test that scans `%LOCALAPPDATA%\IvySay` and `%TEMP%` before and after a simulated failure and asserts no new audio file.

#### 9.2.4 UX and copy

| State | Title | Detail | Action |
|---|---|---|---|
| Failure, retryable | “Couldn’t send that” | “Your recording is still safe here” | `Retry` / `Discard` |
| Retrying | “Retrying…” | “Sending the same recording again” | `Cancel` |
| Retry failed | “Still not sent” | “Your recording is still safe here” | `Retry` / `Discard` |
| Target changed | “Your words are ready” | “The app you started in is no longer active. Review before pasting.” | `Review` |
| Too large | “Recording too large to retry” | “This recording is over the retry limit. Nothing was saved.” | none |
| Expired | “Recording released” | “Failed recordings are kept for 10 minutes” | none |
| Retry cancelled | “Retry cancelled” | “Your recording is still safe here” | `Retry` / `Discard` |
| Discarded | “Recording removed” | “Nothing was kept” | none |

While the pill is working, including while a retry is running, it MUST show a visible `Cancel` control in the pill itself, not only in the context menu. The control MUST be pointer-only so it does not move focus away from the target application; the context-menu row remains the keyboard route.

#### 9.2.5 Acceptance criteria

1. Simulate a network failure after a 10-second recording. Confirm Retry appears.
2. Retry with the network restored. Confirm the same audio is transcribed and inserted without re-recording.
3. Change the foreground window before Retry. Confirm recovery opens and no text is inserted into the new window.
4. Scan `%LOCALAPPDATA%\IvySay` and `%TEMP%` after the failure. Confirm no new WAV, Opus, or temp file exists.
5. Discard. Confirm the buffer is cleared and Retry disappears.
6. Start a new recording. Confirm the previous buffer is cleared.
7. Quit and relaunch. Confirm no failed audio is restored.
8. Simulate HTTP 401. Confirm Retry is not offered and the user sees the key error.
9. Simulate cancellation. Confirm Retry is not offered.
10. Retry after 10 minutes. Confirm the buffer has expired.
11. Simulate a 65 MiB recording. Confirm no retention and the correct message.
12. Inspect diagnostics and crash output. Confirm no audio, text, or audio hash.

#### 9.2.6 Out of scope

- Disk queue.
- Automatic retry.
- Retrying a recording after app restart.
- Retrying a partial insertion.
- Uploading failed audio in Local only mode.

---

### 9.3 Pre-roll and the complaint-triggered offer

#### 9.3.1 Summary

Pre-roll keeps the last 500 ms of microphone audio in memory so the first phoneme is not clipped when the user presses the shortcut. It is off by default. After a real first-word complaint — a recovery or a “recording too short” failure — the app offers to turn it on once.

#### 9.3.2 User stories

- As a fast speaker, I want the first sound to be included.
- As a privacy-conscious user, I want pre-roll off until I choose it, and I want to know it is memory-only.
- As a user who just lost the first word, I want a one-time offer that explains the trade-off.

#### 9.3.3 Functional requirements

- **PR-01** `PreRollEnabled` MUST default to `false`.
- **PR-02** When enabled and `KeepMicrophoneReady` is true, `MicrophoneKeeper` MUST keep a rolling 500 ms buffer of 16 kHz mono 16-bit PCM (approximately 16,000 bytes).
- **PR-03** The buffer MUST contain only the most recent 500 ms. Older audio MUST be evicted.
- **PR-04** On `TryBeginCapture`, the buffer MUST be prepended to the capture, then cleared. The pre-roll audio MUST be included in the WAV sent for transcription.
- **PR-05** If `KeepMicrophoneReady` is false, pre-roll MUST be unavailable. The app MUST NOT silently turn the keeper on.
- **PR-06** Pre-roll MUST be disabled while a dictation is active, while paused, while the app is exiting, and when the microphone handle is not running.
- **PR-07** Pre-roll audio MUST NOT be written to disk, included in history, sent anywhere before a dictation, or included in diagnostics.
- **PR-08** The app MUST offer pre-roll only after a complaint: `RecoverLast()` was used, a “recording too short” failure occurred, or the user chose “Missed the first word?” from the pill menu. It MUST NOT be offered on first launch or without a trigger.
- **PR-09** The offer MUST appear at most once per installation. `PreRollOfferSeen` MUST persist only after the user dismisses or accepts.
- **PR-10** The offer MUST explain: what it does, that it is memory-only, that the microphone is already kept ready, and how to turn it off.
- **PR-11** Accepting the offer MUST enable pre-roll and, if needed, explain that Keep Microphone Ready must also be on. The app MUST NOT enable the keeper without consent.
- **PR-12** The Settings switch MUST include a one-sentence explanation and a “Delete buffered audio” action that clears the buffer immediately.
- **PR-13** The tray tooltip or Garden status MUST indicate when pre-roll is active. Do not add a second always-on indicator that claims more than the app does.
- **PR-14** Diagnostics MAY record pre-roll enabled, bytes prepended, and offer shown/accepted/declined. They MUST NOT record audio or a hash.
- **PR-15** The feature MUST be documented in `README.md`, `docs/SECURITY.md`, and `docs/PRIVACY.md`.
- **PR-16** Existing opt-in encrypted dictation history and audio history MUST be retained. Removing audio history is not part of this scope.
- **PR-17** When pre-roll is used for a dictation, that history entry MUST save no audio. It MAY still save the transcript and result. Track a per-session `preRollUsed` flag; pass `includeAudio: preferences.HistoryAudioEnabled && !preRollUsed` at both history call sites.
- **PR-18** The History view MUST explain a missing audio track in plain language: “Audio was not saved for this dictation because pre-roll was used.”

#### 9.3.3.1 Audio-history decision

The existing `HistoryEnabled` and `HistoryAudioEnabled` settings are an explicit, encrypted, local opt-in. They stay. The blanket rule in this PRD is narrower than it may look:

- **Failed audio** is never written to disk.
- **Pre-roll audio** is never written to disk and never enters history.
- **Successful dictation audio** may be saved only when the user has enabled encrypted audio history. That is an existing product feature, not a regression.

When pre-roll is used, the full capture contains bytes from before the shortcut. Those bytes must not reach `DictationHistory.RecordAsync`. The simplest and safest implementation is to save the transcript and result with no audio for that session, even when `HistoryAudioEnabled` is on. Do not slice the pre-roll off and save the rest: the saved audio would begin mid-word and no longer match the transcript.

This decision preserves the existing feature for normal dictations and keeps the pre-roll promise exact. It does not require a history migration. Existing entries keep their audio.

#### 9.3.4 Copy

**Offer title:** “Keep the first word?”  
**Body:** “Ivy Say can hold the last half-second of microphone audio in memory, so the first sound is not clipped when you press the key. It is never saved, and it is only used when you dictate. The microphone is already kept ready for instant start.”  
**Buttons:** `Turn on pre-roll` / `Not now` / `Don’t ask again`  
**Settings label:** “Keep the first word (pre-roll)”  
**Settings help:** “Holds 500 ms of audio in memory before you press the shortcut. Never saved. Requires Keep Microphone Ready.”

#### 9.3.5 Acceptance criteria

1. With pre-roll off, speak immediately before pressing the shortcut. Confirm the buffer is empty and no audio is retained.
2. With pre-roll on, speak a known first word immediately before pressing. Confirm the word appears in the transcription.
3. Confirm the buffer never exceeds 500 ms.
4. Confirm the buffer is cleared after capture, pause, discard, and exit.
5. Confirm no file is created.
6. Trigger a “recording too short” failure. Confirm the offer appears once.
7. Dismiss the offer. Confirm it never appears again.
8. Accept the offer with `KeepMicrophoneReady` off. Confirm the app explains the dependency and does not silently enable the keeper.
9. Turn pre-roll off. Confirm the buffer is cleared immediately.
10. Confirm no offer appears on first launch or after a normal successful dictation.
11. Enable history and audio history. Dictate without pre-roll. Confirm the entry has playable audio.
12. Enable history, audio history, and pre-roll. Dictate. Confirm the entry has no audio, the transcript is present, and the History view explains why audio is missing.
13. Disable audio history. Dictate with and without pre-roll. Confirm no entry has audio.

#### 9.3.6 Out of scope

- More than 500 ms of pre-roll.
- Always-on transcription.
- VAD.
- Cloud buffering.
- Pre-roll while the app is not running.

---

### 9.4 Earlier transcription

#### 9.4.1 Summary

Background chunk transcription starts at 10 seconds instead of 14 when a safe pause exists, so a long dictation has less left to transcribe after the user stops. This is a measured change, not a blind constant change.

#### 9.4.2 Functional requirements

- **ET-01** The first-chunk threshold MUST be a named constant `FirstChunkSeconds = 10` with a rollback value of 14.
- **ET-02** `ChunkedTranscription` MUST accept a threshold in the range 8–120 seconds, but the shipped value MUST be 10 only if the gate passes.
- **ET-03** A chunk MUST start only at a detected quiet interval of at least 350 ms, after at least 7 seconds of audio.
- **ET-04** A chunk MUST NOT be manufactured inside speech. If no pause is found, the app MUST wait.
- **ET-05** The minimum tail MUST remain 2 seconds; the overlap MUST remain 250 ms.
- **ET-06** A short dictation with no safe cut MUST remain one full-recording request.
- **ET-07** A failed chunk MUST preserve the existing full-recording fallback and review behavior. The app MUST NOT insert a partial transcript.
- **ET-08** The app MUST record local diagnostics: first-chunk start time, chunk count, post-stop wait, fallback count, review count, and request count. No audio or text.
- **ET-09** The feature MUST include a 20-recording comparison harness and a written result in `docs/TRANSCRIPTION-TIMING.md`.
- **ET-10** The 10-second default MUST ship only if p95 stop-to-text improves by at least 20% and word error rate does not regress by more than 2 percentage points. Otherwise the default MUST remain 14 seconds and the result MUST be documented.
- **ET-11** The app MUST provide a one-line rollback to 14 seconds without a schema or settings migration.
- **ET-12** The UI MUST NOT claim “instant” or “real-time” transcription.

#### 9.4.3 Acceptance criteria

1. A 10-second dictation with no safe pause remains one request.
2. A 10-second dictation with a 400 ms pause after 7 seconds may split once; the tail is at least 2 seconds.
3. A 30-second dictation starts a chunk before the user stops when a pause exists.
4. No chunk boundary cuts inside speech.
5. A failed chunk falls back to the full recording and does not insert partial text.
6. The 20-recording report contains p50/p95 wait, request count, WER, fallback rate, and review rate.
7. If the gate fails, the default is 14 and the report says why.
8. Diagnostics show the new timings.

#### 9.4.4 Out of scope

- VAD-based segmentation.
- Streaming partial transcripts into the target.
- Local streaming inference.
- A user-facing seconds control.

---

### 9.5 Per-app language

#### 9.5.1 Summary

A user can choose a dictation language per application. The setting is local, resolved at the start of each dictation, and falls back to the global language.

#### 9.5.2 Functional requirements

- **AL-01** Add `AppLanguageProfiles` to the local personalization store: process name → language code. It MUST NOT store window titles, paths, or website names.
- **AL-02** The supported language codes MUST come from the shared registry: `auto`, `en`, `hi`, `pa`, `bn`, `mr`, `ta`, `te`, `ur`. A profile MUST NOT store an unsupported code.
- **AL-03** The UI MUST list detected apps with their `AppLabels` names, a search field, and a “Use global language” default.
- **AL-04** The user MUST be able to set, change, and clear an override. Clearing restores the global language.
- **AL-05** Resolution MUST happen once at capture start, from the foreground target's process. The resolved language MUST be snapshotted for the whole session.
- **AL-06** Unknown, unreadable, or zero process IDs MUST use the global language.
- **AL-07** A changed global language MUST apply to apps without an override on the next dictation.
- **AL-08** The resolved language and source (`app override` or `global`) MUST appear in diagnostics and in the pill tooltip.
- **AL-09** The UI MUST NOT imply that an app override changes the UI language. It changes dictation only.
- **AL-10** Profiles MUST survive restart and MUST be removed when the user clears personalization data.
- **AL-11** Tests MUST cover known app, unknown app, unreadable process, app closed mid-recording, settings changed mid-recording, and no cross-app leakage.

#### 9.5.3 UX

- Location: Garden → Voice, or Settings → Voice. One canonical surface only.
- Row: app label, current language, “Change”, “Use global”.
- Empty state: “Apps you dictate into will appear here.”
- If an app is missing: allow adding it from the detected-app list; do not require a file picker.

#### 9.5.4 Acceptance criteria

1. Set WhatsApp to `auto` and VS Code to `en`. Dictate into each. Confirm the request language matches.
2. Set an override to Hindi, then change the global language to Punjabi. Confirm the override still uses Hindi.
3. Clear the override. Confirm the next dictation uses the global language.
4. Dictate into an unknown process. Confirm `auto`/global fallback and a diagnostic note.
5. Change settings during a recording. Confirm the current session keeps its snapshot.
6. Close the target app mid-recording. Confirm no crash and no insertion into a different app.
7. Inspect the store. Confirm only process names and language codes are persisted.

---

### 9.6 Eight-language UI localization and RTL

#### 9.6.1 Summary

The interface is available in eight languages, with one right-to-left locale tested end to end. The dictation language and the UI language are separate settings.

#### 9.6.2 Language set

The launch set is:

| Code | Language | Script | Direction | Status |
|---|---|---|---|---|
| `en` | English | Latin | LTR | Source |
| `hi` | Hindi | Devanagari | LTR | Human review required |
| `pa` | Punjabi | Gurmukhi | LTR | Human review required |
| `bn` | Bengali | Bengali | LTR | Community review required |
| `mr` | Marathi | Devanagari | LTR | Community review required |
| `ta` | Tamil | Tamil | LTR | Community review required |
| `te` | Telugu | Telugu | LTR | Community review required |
| `ur` | Urdu | Arabic | **RTL** | Community review required |

Changing this list MUST require only a locale registry and translation-file change, not code changes.

#### 9.6.3 Functional requirements

- **L10N-01** Add `Preferences.UiLanguage`, default `system`, fallback `en`. It MUST be separate from `Preferences.Language` (dictation).
- **L10N-02** Add `Strings.resx` and a `Strings` accessor. XAML uses `{x:Static}`; C# uses `Strings.Key`.
- **L10N-03** Externalize all user-facing strings: windows, menus, buttons, labels, help text, onboarding, errors, dialogs, tray, recovery, update prompts, empty states, and accessibility names.
- **L10N-04** Do NOT externalize diagnostics, logs, provider prompts, HTTP details, internal exception messages, or developer-only text. Those remain English.
- **L10N-05** A UI-language change MUST apply on restart in v1. The settings UI MUST say “Restart Ivy Say to apply.”
- **L10N-06** Missing keys MUST fall back to English, never to a blank control or a key name.
- **L10N-07** Add a pseudo-locale `qps-ploc` with 30% expansion for layout testing. It MUST NOT be selectable by normal users.
- **L10N-08** Every window MUST be tested at 100%, 125%, and 150% scaling in every locale.
- **L10N-09** The language picker MUST show each language in its own script and in English (for example, “ਪੰਜਾਬੀ — Punjabi”).
- **L10N-10** UI language MUST NOT change the dictation language, model, key, or history.
- **L10N-11** Translation files MUST record status: machine seed, community reviewed, or verified, plus reviewer name/date in `docs/TRANSLATIONS.md`.
- **L10N-12** Privacy, security, legal, and key-handling copy MUST have human review before release. Machine-only translation of these surfaces is forbidden.
- **L10N-13** The installer MAY remain English in this scope. The Store listing is out of scope.
- **L10N-14** Accessibility names and automation properties MUST be localized with the visible label.

#### 9.6.4 RTL requirements

- **RTL-01** Every window root MUST set `FlowDirection` from the UI culture: `RightToLeft` for Urdu, `LeftToRight` otherwise.
- **RTL-02** Layout MUST mirror controls, margins, alignment, and navigation order. The Ivy Say brand mark, the Bud, and the vine MUST NOT be mirrored.
- **RTL-03** Fixed `Canvas.Left` geometry in `MainWindow.xaml` and `IslandGeometry` MUST be audited. The pill remains centered; menus and text align RTL.
- **RTL-04** The tray menu MUST set WinForms `RightToLeft`/`RightToLeftLayout` for Urdu.
- **RTL-05** Font fallback MUST render Urdu glyphs correctly at 100–150%. Do not rely on the Latin display font for Arabic script.
- **RTL-06** Text insertion MUST support mixed Urdu/English, Arabic-Indic digits, Western digits, and punctuation. The app MUST NOT inject Unicode bidi control characters.
- **RTL-07** Undo MUST count text elements correctly for RTL text and mixed-direction text.
- **RTL-08** Keyboard navigation, tab order, and access keys MUST remain usable in RTL.
- **RTL-09** RTL is not “done” until one full pass of first run, settings, Garden, pill, recovery, history, notes, and errors is completed in Urdu.

#### 9.6.5 Acceptance criteria

1. The app starts in each of the eight UI languages with no untranslated visible string on the main surfaces.
2. At 150% scaling, no label is clipped, no button overlaps, and no dialog requires horizontal scrolling.
3. The pseudo-locale reveals no truncation on the main surfaces.
4. The language picker changes the UI after restart and leaves dictation language unchanged.
5. Urdu renders RTL across all windows; controls are mirrored; the Bud is not.
6. Urdu first run, settings, Garden, pill, recovery, history, notes, and error dialog are usable with keyboard only.
7. Mixed Urdu/English dictation inserts in the correct order in Notepad and Word.
8. Undo removes the correct number of text elements in Urdu.
9. Missing keys fall back to English.
10. `docs/TRANSLATIONS.md` lists reviewer status for every locale; unreviewed privacy/security copy blocks release.

#### 9.6.6 Out of scope

- Dynamic language switching without restart.
- Localized installer.
- Localized Store listing.
- Additional locales beyond the eight.
- Translating developer diagnostics.

---

### 9.7 Verified code-switching

#### 9.7.1 Summary

Code-switching is a claim that must be measured. The app supports `auto` language detection, but “verified” requires a consented corpus, native review, and a repeatable evaluation.

#### 9.7.2 Functional requirements

- **CS-01** The speech-language registry MUST include `auto` plus the eight locale codes. `auto` MUST pass the provider's automatic language detection.
- **CS-02** The existing “Detect automatically” option MUST remain available. Its label MUST describe it as best for mixed speech.
- **CS-03** A local evaluation harness MUST accept a manifest of WAV files, expected text, language pair, speaker, and noise condition, and produce CSV results.
- **CS-04** The corpus MUST contain at least 50 utterances per pair for `en–hi`, `hi–pa`, and `en–pa`, from at least three speakers, in quiet and noisy conditions. Recordings MUST be consented and stored outside Git.
- **CS-05** The harness MUST compare `auto` against `en`, `hi`, and `pa` on the same clips and report WER/CER, critical-entity accuracy, language-collapse rate, and human acceptability.
- **CS-06** Release gate for a “verified” label:
  - semantic acceptability ≥90% by a native reviewer;
  - critical-entity (names, numbers, dates) accuracy ≥95%;
  - language-collapse rate ≤5%;
  - mixed-utterance WER no more than 5 points worse than the best monolingual baseline.
- **CS-07** If a pair fails, it MUST be labelled “beta” in the UI and must not be marketed as verified. Language pairs without a corpus (including pairs involving Bengali, Marathi, Tamil, Telugu, or Urdu) MUST be labelled Beta until tested.
- **CS-08** The default language for new installs MUST be chosen from the evaluation, not from preference. If `auto` wins overall, it becomes the default; otherwise `en` remains the default with per-app overrides.
- **CS-09** The app MUST NOT translate. Code-switched words must remain in the language spoken.
- **CS-10** The evaluation report MUST be stored in `docs/CODE-SWITCHING.md` with method, corpus description, dates, and results.
- **CS-11** The harness MUST NOT upload corpus audio anywhere except the explicit provider request. It MUST not add recordings to diagnostics or history.
- **CS-12** Marketing and UI copy MUST link to the report or use only the label the report supports.
- **CS-13** The regression suite MUST include mixed-language clips before any change to chunking, language hints, or model defaults.

#### 9.7.3 Acceptance criteria

1. The harness runs from a clean checkout with a manifest and a Groq key.
2. It produces a CSV with one row per clip and aggregate metrics.
3. At least 150 clips are represented (50 × 3 pairs), with speaker and noise metadata.
4. Native review covers at least 30% of clips per pair and 100% of failures.
5. The report states pass/fail per pair against CS-06.
6. The UI and website use only supported labels.
7. No corpus audio is in Git, diagnostics, or history.

#### 9.7.4 Out of scope

- Training or fine-tuning.
- Automatic language identification beyond the provider's `auto`.
- Translation.
- Claims for languages without a corpus.

---

### 9.8 Offline engine and model management

#### 9.8.1 Summary

Ivy Say can transcribe on the PC with a user-downloaded Whisper model. Models are never bundled. The user chooses Auto, Cloud, or Local only. Local only never sends audio anywhere. The engine is optional and must not slow down or complicate the cloud path.

#### 9.8.2 Runtime decision

- Use `Whisper.net` (MIT) with its CPU runtime for `win-x64`, or a direct P/Invoke to `whisper.cpp` (MIT) if `Whisper.net` cannot be packaged cleanly.
- Models are GGML/GGUF Whisper conversions from a pinned, allowlisted source.
- The first release supports x64 CPU only. GPU and ARM64 are out of scope.
- Minimum hardware: 4-core x64 with AVX2, 8 GB RAM. The app MUST detect and warn below this, not crash.
- The local engine MUST implement the existing `ITranscriber` interface.

#### 9.8.3 Functional requirements

- **OF-01** Add `LocalWhisperTranscriber : ITranscriber`. `SessionCoordinator` MUST be able to use it without changing its lifecycle contract.
- **OF-02** Add a provider setting with exactly three values: `auto`, `cloud`, `local`. Default `auto`.
- **OF-03** `local`: no audio, no warmup request, and no transcription request may leave the PC. If the model is missing or fails, show an error; do not fall back silently.
- **OF-04** `cloud`: use Groq only. Local models may remain installed.
- **OF-05** `auto`: if a verified local model is installed and ready, try local first. If local fails, do not upload automatically; show “Try cloud” as an explicit action. If no local model is installed, use cloud.
- **OF-06** A cloud failure in `auto` MAY fall back to local if a model is installed, because the audio stays on the PC. It MUST show that the local engine is being used.
- **OF-07** Add a model catalogue with at least:
  - a small multilingual model for low-end machines;
  - a large-v3-turbo quantized multilingual model for quality.
  The catalogue MUST list display name, file name, size, languages, RAM guidance, licence, source URL, SHA-256, and runtime compatibility.
- **OF-08** The model manager MUST support: browse, download, pause, resume, cancel, verify checksum, delete, and show disk usage.
- **OF-09** Downloads MUST use HTTPS to an allowlisted host, follow no arbitrary redirects, and verify SHA-256 before the model is usable.
- **OF-10** A partial or corrupt download MUST never be loaded. It MUST be marked failed and offer retry or delete.
- **OF-11** Models MUST be stored under `%LOCALAPPDATA%\IvySay\models` with a manifest. They MUST NOT be committed to Git or bundled in the installer.
- **OF-12** The app MUST check free disk space before download and refuse with a clear message if insufficient.
- **OF-13** The model manager MUST show the licence and source before download. The user must be able to delete a model and reclaim space.
- **OF-14** The app MUST show the active engine and model ID in the pill tooltip and Garden status. During processing, the pill MAY say “On this PC” when local is used.
- **OF-15** Diagnostics MAY record engine, model ID, load time, real-time factor, fallback reason, and failure category. They MUST NOT record audio or text.
- **OF-16** The first local transcription MUST show a one-time explanation: “This runs on your PC. No audio leaves your device in Local only.”
- **OF-17** Local inference MUST be asynchronous, cancellable, and must not block the UI thread.
- **OF-18** The app MUST work normally with no model installed. Offline UI must not appear if the feature is unavailable.
- **OF-19** Uninstall MUST offer to remove downloaded models. If the installer cannot do this, the app MUST provide “Delete all models” and document the folder.
- **OF-20** The feature MUST include `docs/OFFLINE.md` with model list, hardware requirements, licences, storage, and privacy behavior.
- **OF-21** The app MUST NOT claim “offline” until an airplane-mode test passes on a clean machine with no network.
- **OF-22** Local-only mode MUST be provable: a network capture or local proxy test must show zero requests carrying audio. A warmup request is also forbidden.
- **OF-23** The model manager MUST not download in the background without an explicit user action. It MAY resume a user-started download after restart with consent.

#### 9.8.4 Model performance gate

- Measure real-time factor (RTF) on the minimum hardware for the default model.
- The default local model MUST transcribe faster than real time (RTF < 1.0) on the minimum machine for a 30-second clip.
- If no model meets that gate, the feature ships as **offline batch** only, clearly labelled, or does not ship.
- Do not ship a local mode that takes longer than the recording to transcribe and call it dictation.

#### 9.8.5 UX

- Settings → Offline & models.
- Provider cards: `Auto` (recommended), `Cloud`, `Local only`, each with a one-sentence explanation.
- Model cards: name, size, languages, RAM, status, action.
- Download row: progress, bytes, cancel, resume, verify.
- Disk row: used/free, “Delete all models”.
- Empty state: “No local model installed. Dictation uses Groq.”
- Local-only empty state: “Install a model before choosing Local only.”
- Error states: no disk, checksum failed, model missing, unsupported CPU, model load failed, local inference failed.

#### 9.8.6 Acceptance criteria

1. With no model, the app works exactly as today through Groq.
2. Download a model, interrupt it, resume, and verify checksum. Confirm it becomes usable only after verification.
3. Corrupt one byte. Confirm the model is rejected and never loaded.
4. Fill the disk. Confirm download refuses before writing a partial file or cleans up.
5. Switch to Local only, disconnect the network, dictate, and get text.
6. Capture network traffic in Local only. Confirm zero audio requests and zero warmup requests.
7. Switch to Cloud with a model installed. Confirm Groq is used.
8. Switch to Auto with a model installed. Confirm local is tried first and the pill says so.
9. Make local fail in Auto. Confirm no silent cloud upload and a “Try cloud” action.
10. Delete a model while selected. Confirm the app falls back safely and tells the user.
11. Run on a machine below minimum spec. Confirm a warning, not a crash.
12. Run the RTF benchmark and record the result in `docs/OFFLINE.md`.
13. Confirm no model file is in Git or the installer.
14. Confirm uninstall/cleanup removes or documents model storage.

#### 9.8.7 Out of scope

- Bundled models.
- GPU acceleration.
- ARM64.
- Model training or fine-tuning.
- Speech translation.
- Meeting transcription.
- A disk queue of failed audio.
- Downloading models without user action.

---

## 10. Settings and data model

### 10.1 New or changed preferences

```csharp
// UI language, separate from dictation language.
public string UiLanguage { get; set; } = "system";

// Pre-roll is opt-in.
public bool PreRollEnabled { get; set; } = false;
public bool PreRollOfferSeen { get; set; } = false;

// Offline provider.
public string ProviderMode { get; set; } = "auto"; // auto | cloud | local
public string LocalModelId { get; set; } = "";

// Existing: dictation language remains Preferences.Language.
```

### 10.2 Per-app language store

```json
{
  "AppLanguages": {
    "whatsapp": "auto",
    "code": "en",
    "slack": "en"
  }
}
```

- Keys are normalized process names, matching `AppContextData.Normalize`.
- Values are from the shared language registry.
- No titles, paths, URLs, or content.

### 10.3 Failed audio (not persisted)

```csharp
internal sealed class FailedDictation
{
    public byte[] Wav { get; init; } = Array.Empty<byte>();
    public string Language { get; init; } = "auto";
    public string Hints { get; init; } = "";
    public string Microphone { get; init; } = "";
    public string Model { get; init; } = "";
    public bool Compressed { get; init; }
    public IntPtr Window { get; init; }
    public IntPtr Control { get; init; }
    public uint ProcessId { get; init; }
    public string FailureCategory { get; init; } = "";
    public DateTimeOffset CapturedAt { get; init; }
}
```

- No `[Serializable]`, no JSON attributes, no file path, no logging.
- Cleared as specified in RT-06.

### 10.4 Model catalogue schema

```json
{
  "id": "whisper-large-v3-turbo-q5",
  "displayName": "Large v3 Turbo (quantized)",
  "fileName": "ggml-large-v3-turbo-q5_0.bin",
  "sizeBytes": 0,
  "sha256": "filled-at-build-time",
  "languages": ["en", "hi", "pa", "bn", "mr", "ta", "te", "ur"],
  "license": "MIT",
  "sourceUrl": "https://allowlisted.example/path",
  "runtime": "whisper.net",
  "minRamMb": 4096,
  "quantization": "q5_0"
}
```

- `sizeBytes` and `sha256` MUST be real values, not placeholders, before release.
- The catalogue is local and versioned with the app. Do not fetch a remote catalogue.

---

## 11. Copy deck

All strings are English source text and MUST go through `Strings.resx`.

### 11.1 Commit and undo

- `Tidying…` / `Not inserted yet`
- `Typed` / `Undo if that was wrong`
- `Undo`
- `Undo last dictation`
- `Keyboard route: Ctrl+Alt+Z or tray menu`
- `Nothing to undo yet`
- `Finish, then undo`
- `Too long ago to undo`
- `Click back where the text went, then undo`
- `Undoing…` / `Removing that last dictation`
- `Undone` / `Your original words are back`
- `Some text may have been removed; your original words are in recovery`

### 11.2 Retry

- `Couldn’t send that` / `Your recording is still safe here`
- `Retry`
- `Discard`
- `Retrying…` / `Sending the same recording again`
- `Still not sent` / `Your recording is still safe here`
- `Your words are ready` / `The app you started in is no longer active. Review before pasting.`
- `Recording too large to retry`
- `Recording released` / `Failed recordings are kept for 10 minutes`

### 11.3 Pre-roll

- `Keep the first word?`
- `Ivy Say can hold the last half-second of microphone audio in memory, so the first sound is not clipped when you press the key. It is never saved, and it is only used when you dictate. The microphone is already kept ready for instant start.`
- `Turn on pre-roll`
- `Not now`
- `Don’t ask again`
- `Keep the first word (pre-roll)`
- `Holds 500 ms of audio in memory before you press the shortcut. Never saved. Requires Keep Microphone Ready.`
- `Delete buffered audio`
- `Audio was not saved for this dictation because pre-roll was used.`

### 11.4 Offline

- `Offline & models`
- `Auto` / `Use a local model when available; otherwise use Groq.`
- `Cloud` / `Send audio to Groq only while you dictate.`
- `Local only` / `Transcribe on this PC. No audio leaves your device.`
- `No local model installed. Dictation uses Groq.`
- `Install a model before choosing Local only.`
- `Downloading…` / `Verifying…` / `Ready` / `Download failed` / `Checksum failed`
- `Delete model`
- `This runs on your PC. No audio leaves your device in Local only.`

### 11.5 Language

- `App language`
- `Restart Ivy Say to apply.`
- `Spoken language`
- `Use global language`
- `Language for this app`
- `Apps you dictate into will appear here.`
- `Detect automatically — best for mixed speech`
- `Verified` / `Beta` / `Community translation`

---

## 12. Accessibility requirements

- **AX-01** Every new button, switch, dialog, model card, and download control MUST have an accessible name.
- **AX-02** All actions MUST be reachable by keyboard alone, in a logical tab order.
- **AX-03** Focus MUST be visible in normal and high-contrast themes.
- **AX-04** The Undo button MUST not rely on hover. It MAY be pointer-only; keyboard users MUST have the registered `Ctrl+Alt+Z` shortcut and the tray menu, and the button MUST expose both in its accessible help text.
- **AX-05** Status changes MUST be announced to screen readers without stealing focus. Use a polite live region or an equivalent WPF automation pattern.
- **AX-06** Progress MUST be exposed as a value, not only as a colored bar.
- **AX-07** Error text MUST be programmatically associated with the control that failed.
- **AX-08** RTL layouts MUST preserve reading order and keyboard order.
- **AX-09** Reduced motion and high contrast MUST leave a complete interface.
- **AX-10** The UI must pass the existing UI smoke test with no new accessibility regressions.

---

## 13. Privacy and security requirements

### 13.1 Data map

| Data | Where it lives | Leaves the PC? | Retention |
|---|---|---|---|
| Audio during dictation | Memory; encrypted history only if audio history is enabled | To Groq in Cloud/Auto cloud path | Until request completes; history per retention setting; pre-roll sessions save no audio |
| Pre-roll audio | Memory only | Only as part of the next dictation | 500 ms rolling; cleared on capture/exit; never history, never disk |
| Transcript | Memory; encrypted history only if enabled | To Groq for formatting | Per history setting |
| Failed audio | Memory only | Only on explicit Retry | Cleared as RT-06 |
| History audio | Encrypted local history only when `HistoryAudioEnabled` is on | No | `HistoryDays`; never for a pre-roll session |
| Key | DPAPI-protected local store | To Groq | Until deleted |
| Per-app language | Local personalization JSON | No | Until cleared |
| UI language | Local preferences | No | Until changed |
| Model files | Local models folder | No | Until deleted |
| Diagnostics | Local opt-in store | No | Per diagnostics policy |

### 13.2 Security requirements

- **SEC-01** Model downloads use HTTPS and a pinned allowlist. No arbitrary URL, no redirect to another host, no HTTP fallback.
- **SEC-02** SHA-256 is verified before a model is loaded. A mismatch deletes or quarantines the file.
- **SEC-03** Model paths are fixed under the app's local data folder; reject path traversal and user-supplied file names.
- **SEC-04** The local runtime must not execute model content. It is data only.
- **SEC-05** Local-only mode must not send even a warmup request.
- **SEC-06** Failed audio must not be included in `CrashGuard`, diagnostics, or update payloads.
- **SEC-07** Pre-roll must not be enabled by default or by a hidden migration.
- **SEC-08** Translation files are data, not executable resources. Validate locale codes against the registry.
- **SEC-09** Third-party notices and model licences must ship with the app.
- **SEC-10** No new telemetry endpoint, SDK, or analytics dependency.
- **SEC-11** Encrypted audio history remains an explicit opt-in. Pre-roll audio and failed audio must never enter a history entry. A pre-roll session must save no audio even when `HistoryAudioEnabled` is on.

---

## 14. Performance and reliability requirements

- **PERF-01** The pill must respond to the shortcut within 100 ms; no new synchronous work on the UI thread.
- **PERF-02** A 500 ms pre-roll buffer must not increase idle CPU above the existing microphone keeper cost by more than 1%.
- **PERF-03** The undo button must appear within one frame of a successful insertion.
- **PERF-04** A model download must not block dictation; the user can keep using cloud dictation while it downloads.
- **PERF-05** Local inference must be cancellable within 500 ms.
- **PERF-06** The app must not retain more than one failed recording and must release the byte array on clear.
- **PERF-07** The localization layer must not add more than 50 ms to window construction.
- **PERF-08** A missing translation or model must never crash the app.
- **PERF-09** The app must start and dictate without network if a local model is installed and Local only is selected.
- **PERF-10** The existing 32-minute memory ceiling and full-recording fallback must remain intact.

---

## 15. Test plan

### 15.1 Automated

| Area | Tests |
|---|---|
| Undo | window/control match, 60 s expiry, busy/recording, no-op text, 1,000-element cap, emoji/surrogate, RTL text, partial removal |
| Commit | one batch, partial acceptance throws, no retry, recovery preserved, `StreamDirect` false |
| Retry | transient vs permanent categories, snapshot reuse, target change, clear triggers, 64 MiB cap, expiry |
| Privacy | no WAV/Opus/temp file after failure, no audio in diagnostics/crash, pre-roll clear |
| Pre-roll | ring size, eviction, disabled path, keeper dependency, one-time offer |
| Chunking | 10 s boundary, quiet cut, no cut in speech, 2 s tail, full fallback, request count |
| Per-app language | known/unknown/unreadable process, global fallback, snapshot, clear |
| Localization | key coverage, fallback, pseudo-locale, locale registry, RTL direction |
| Offline | checksum, partial download, disk full, missing model, provider modes, no-network local-only |
| RTL | FlowDirection, text element count, mixed bidi insertion, tray menu |

### 15.2 Manual matrix

| Surface | en | hi | pa | bn | mr | ta | te | ur |
|---|---|---|---|---|---|---|---|---|
| First run | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| Pill idle/listening/working/done/problem | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| Settings tabs | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| Garden pages | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| Recovery/history/notes | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| Tray menu | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| Error dialogs | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| 100/125/150% scaling | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| Keyboard-only pass | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |

### 15.3 Hardware and network matrix

- Windows 10 21H2+ x64 and Windows 11 x64.
- 8 GB RAM minimum; 16 GB recommended for large model.
- 4-core CPU with AVX2; test a below-minimum machine for a warning.
- Online, offline, captive portal, high-latency, and 429 conditions.
- Groq success, timeout, 5xx, 401, and unreadable response.

### 15.4 Evidence required in the PR

- Commands run and results.
- Screenshots for the affected surfaces at 100% and 150%.
- For privacy features: a before/after file listing or a test log.
- For offline: the RTF benchmark and airplane-mode result.
- For code-switching: the report path and pass/fail per pair.
- For localization: reviewer status and missing-key report.

---

## 16. Documentation deliverables

| Document | Change |
|---|---|
| `README.md` | Commit/undo, retry, pre-roll, per-app language, UI language, offline provider, model install |
| `docs/SECURITY.md` | Failed audio, pre-roll, local-only network behavior, model downloads |
| `docs/PRIVACY.md` | New data map from section 13.1 |
| `docs/OFFLINE.md` | Models, hardware, licences, storage, RTF, local-only proof |
| `docs/TRANSCRIPTION-TIMING.md` | 14 s vs 10 s method and result |
| `docs/CODE-SWITCHING.md` | Corpus, method, metrics, pass/fail |
| `docs/TRANSLATIONS.md` | Locale status and reviewer sign-off |
| `docs/THIRD-PARTY-NOTICES.md` | Whisper runtime and model licences |
| `docs/REMAINING-WORK-PRD.md` | This document |

---

## 17. Out of scope

- Mobile, macOS, Linux, web.
- Accounts, sync, teams, billing.
- Meeting transcription, diarization, translation.
- GPU and ARM64.
- Bundled models.
- Real-time streaming into the target.
- A disk queue of failed audio.
- Removing the existing opt-in encrypted audio-history feature.
- Telemetry.
- Paid translation or paid model hosting.
- A full visual redesign.

---

## 18. Open decisions

These are decisions the founder must confirm. The defaults below are the implementation defaults until changed.

| ID | Decision | Default |
|---|---|---|
| D1 | The eight UI languages | `en, hi, pa, bn, mr, ta, te, ur` |
| D2 | Who reviews each translation | Founder for hi/pa; community/design partners for the rest |
| D3 | Who records the code-switch corpus | Founder + design partners; consent required |
| D4 | Pre-roll length | 500 ms |
| D5 | Undo cap for automated removal | 1,000 text elements |
| D6 | Failed-audio retention | 10 minutes, one recording, 64 MiB cap |
| D7 | Retry automatic or manual | Manual only |
| D8 | Auto provider order | Local first if installed; cloud only on explicit action after local failure |
| D9 | First-chunk threshold | 10 s if the gate passes; otherwise 14 s |
| D10 | Default dictation language | Decided by the code-switch report; `en` until then |
| D11 | Local model default | Small multilingual for low-end; turbo quantized for quality |
| D12 | Minimum hardware | 4-core x64, AVX2, 8 GB RAM |
| D13 | Uninstall removes models | Offer, do not silently delete |
| D14 | Keep `StreamDirect` code | Remove or guard with a test-only constant |
| D15 | Urdu vs Arabic for RTL | Urdu for the Indian wedge; Arabic later |
| D16 | Audio history when pre-roll is used | Keep audio history for normal dictations; save no audio for a pre-roll session |

---

## Appendix A — Language registry

```csharp
internal static class Languages
{
    // code, English name, native name, direction, speech-supported, ui-supported
    // auto is a speech mode, not a UI locale.
}
```

- `auto` is valid for dictation only.
- UI locales are the eight codes in section 9.6.2.
- A locale without a translation file MUST fall back to English.
- A speech language without an evaluation MUST be labelled Beta.

---

## Appendix B — Model manifest example

```json
{
  "models": [
    {
      "id": "whisper-small-q5",
      "displayName": "Small (quantized)",
      "fileName": "ggml-small-q5_1.bin",
      "sizeBytes": 0,
      "sha256": "",
      "languages": ["en", "hi", "pa", "bn", "mr", "ta", "te", "ur"],
      "license": "MIT",
      "sourceUrl": "https://allowlisted.example/ggml-small-q5_1.bin",
      "runtime": "whisper.net",
      "minRamMb": 4096,
      "quantization": "q5_1"
    },
    {
      "id": "whisper-large-v3-turbo-q5",
      "displayName": "Large v3 Turbo (quantized)",
      "fileName": "ggml-large-v3-turbo-q5_0.bin",
      "sizeBytes": 0,
      "sha256": "",
      "languages": ["en", "hi", "pa", "bn", "mr", "ta", "te", "ur"],
      "license": "MIT",
      "sourceUrl": "https://allowlisted.example/ggml-large-v3-turbo-q5_0.bin",
      "runtime": "whisper.net",
      "minRamMb": 8192,
      "quantization": "q5_0"
    }
  ]
}
```

`sizeBytes` and `sha256` MUST be replaced with real values before release.

---

## Appendix C — Code-switch corpus manifest

```json
{
  "version": 1,
  "clips": [
    {
      "id": "en-hi-001",
      "file": "audio/en-hi-001.wav",
      "languagePair": "en-hi",
      "speaker": "s1",
      "noise": "quiet",
      "expected": "Book the cab for 5:30, but call me first.",
      "notes": "name + time + code-switch"
    }
  ]
}
```

- Audio stays outside Git.
- The manifest and expected text may be committed if they contain no personal data.
- Recordings require consent and a deletion date.

---

## Appendix D — File map

| File | Purpose |
|---|---|
| `IvySay/MainWindow.xaml` | Undo button, preview/commit state, retry/pre-roll actions |
| `IvySay/MainWindow.xaml.cs` | Undo wiring, retry flow, offer hook, language resolution |
| `IvySay/UndoBuffer.cs` | Text-element cap, long-text policy |
| `IvySay/BatchInsertion.cs` | Partial acceptance behavior |
| `IvySay/ProductDefaults.cs` | `StreamDirect` guard |
| `IvySay/NotificationArea.cs` | Undo and retry menu items |
| `IvySay/FailedDictation.cs` | New in-memory failed audio |
| `IvySay/PreRollBuffer.cs` | New 500 ms ring buffer, or inside `MicrophoneKeeper` |
| `IvySay/MicrophoneKeeper.cs` | Ring buffer integration, clear rules |
| `IvySay/ChunkedTranscription.cs` | 10 s policy, metrics |
| `IvySay/Preferences.cs` | UiLanguage, PreRoll, ProviderMode, LocalModelId |
| `IvySay/AppLanguageProfiles.cs` | New per-app language store |
| `IvySay/Strings.resx` | New localization source |
| `IvySay/LocalWhisperTranscriber.cs` | New local engine |
| `IvySay/ModelCatalog.cs` | New model manifest/catalogue |
| `IvySay/ModelManager.cs` | New download/verify/delete |
| `IvySay/SettingsView.xaml(.cs)` | Offline, language, pre-roll settings |
| `IvySay/GardenWindow.*` | Voice/language surface, status |
| `IvySay.Tests/*` | Unit and integration tests |

---

## Appendix E — Agent checklist

Before opening any PR:

- [ ] Read the relevant feature section and its acceptance criteria.
- [ ] Confirm no paid dependency or telemetry is added.
- [ ] Add tests before or with the implementation.
- [ ] Run `dotnet build` and `dotnet test`.
- [ ] Run the UI smoke test.
- [ ] Check for hardcoded user-facing strings.
- [ ] Check for audio/text in logs and diagnostics.
- [ ] Update the documentation listed in section 16.
- [ ] Attach evidence as required by section 15.4.
- [ ] Do not mark a claim as verified until its gate passes.
- [ ] If a requirement cannot be met, stop and report the conflict.

**Definition of done:** all functional requirements and acceptance criteria for the feature pass, the tests exist and are green, the docs are updated, and the PR contains the evidence. A demo is not done; a passing gate is done.
