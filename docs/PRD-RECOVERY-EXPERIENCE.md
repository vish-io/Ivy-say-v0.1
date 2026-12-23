# PRD: Effortless recovery for Ivy Say

**Status:** Proposed  
**Audience:** Product, design, engineering, QA, accessibility, privacy  
**Scope:** Windows desktop app; existing dictation, Ask Ivy, Notes, history, settings, and update flows

## 1. Problem

Ivy Say can fail at the microphone, network, speech service, target app, local storage, or operating system. The most consequential failures are not always complete failures: text may be partly typed, an undo may partly remove content, audio may exist only in memory, or a note may look saved when the write failed. Users should not have to diagnose the pipeline to know whether their work is safe or what to do next.

This document proposes a consistent recovery experience. It is not a claim that every behavior below already exists or has been tested.

## 2. Product outcome

When a task cannot finish safely, users can quickly answer:

1. **What happened?** In plain language, without exposing sensitive technical details.
2. **What happened to my work?** Nothing inserted, fully inserted, partly inserted, or **unknown**—never a guess.
3. **What can I do now?** One safe, context-appropriate primary action and clearly labeled alternatives.
4. **How long is recovery available?** State the deadline or condition when it matters.

### Success measures

Establish a baseline before setting numerical targets. Measure with consent-based usability studies and existing local test diagnostics; do not add telemetry or transmit user content for this project.

- **Recovery completion:** proportion of test participants who restore or safely copy their work without help.
- **Correct mental model:** proportion who correctly identify whether text may already be in the destination.
- **No duplicate or unintended edits:** count of repeated insertions, extra deletions, wrong-target edits, and unintended command execution in test scenarios. Target: zero in the release-blocking test suite.
- **Time to next safe action:** time from error to a user-selected safe action, measured in research sessions.
- **Recovery visibility:** proportion who can find recovery using mouse, keyboard, and screen reader.
- **No silent loss:** count of tested failures in which unsaved work disappears or a save is reported as successful despite failing. Target: zero in supported test scenarios.

## 3. Principles and non-negotiables

- **Protect work first.** Stop before an unsafe operation; preserve the best available artifact under existing retention and privacy rules.
- **Be honest about uncertainty.** If the destination may have received text, say so. Do not promise nothing was typed unless the app can establish it.
- **Never automatically retry a potentially non-idempotent edit.** Insertion, undo, Ask Ivy acceptance, Enter, and other commands require explicit, safety-checked user action after ambiguity.
- **Recovery is not a new dictation.** Never silently replace retained audio, alter its settings snapshot, or extend its expiry.
- **Keep privacy choices intact.** No new telemetry, accounts, paid services, inference dependencies, or background uploads. Do not weaken pre-roll protections, retry provenance, history retention, or existing UI-smoke assertions.
- **No destructive surprise.** A new recording, discard, quit, or overwrite must not silently erase the only recoverable work when the app can warn in time. Never delay emergency exit indefinitely.
- **Accessible by default.** Every essential action must have a keyboard and screen-reader route, visible focus, meaningful labels, sufficient contrast, and reduced-motion support. Do not steal focus from the destination merely to display an error.
- **Respect the user's environment.** Do not simulate clicks or send keys to regain focus. Do not bypass security boundaries, overwrite clipboard contents without an explicit copy action, or auto-execute suggested fixes.
- **Prefer one clear action.** Reveal technical details only on request, sanitized of content and secrets.

## 4. Scope and exclusions

### In scope

Recovery and communication for capture, transcription and formatting, insertion and undo, Ask Ivy, failed-audio retry, session recovery, Notes, history and playback, startup, app visibility, and update failures. Define behavior for interruption and state transitions, not just error messages.

### Out of scope

A new transcription provider or dependency; cloud backup; persistent failed-audio storage; changes to history retention; changes to pre-roll policy; automatic recreation of unrecoverable data; telemetry; Store submission; and redesigning the normal dictation workflow. This PRD does not authorize a release or claim third-party app compatibility.

## 5. Recovery model

### 5.1 Track separate facts

Do not infer one fact from another. Each operation should expose, where known:

- **Work:** none, recording, transcript, formatted text, selected-text candidate, or unsaved note.
- **Durability:** in memory, saved locally under existing policy, or unknown. An app restart is not a recovery guarantee.
- **Destination outcome:** not attempted, confirmed complete, partial/possibly partial, or unknown. “Confirmed complete” must be limited to what the app can actually observe; sending input does not prove a third-party app saved it.
- **Available actions:** based on current artifact, target safety, retention, and operation state.
- **Expiration:** actual expiry and remaining time if applicable; no artificial extension after retry.

Keep this state internal and ephemeral unless an existing feature already persists it. Avoid inventing an audit trail containing user content.

### 5.2 Recovery surface

A shared recovery panel, reachable from the pill and tray/menu, presents the best available work with:

- A brief status and outcome, e.g. **“Some text may already be in the app.”**
- The recoverable text where safe to display; clearly distinguish original words, formatted result, and marked missing/uncertain sections. Never silently substitute one for another.
- A safe primary action such as **Copy text**, **Review text**, **Retry recording**, **Open Settings**, or **Restore note**, depending on state. Never label re-recording as a retry of retained audio.
- Relevant secondary actions, including **Discard** with a confirmation where work would be irretrievably lost.
- Remaining time for memory-only audio; display a non-alarming expiry warning before it expires when feasible. Re-check expiry when the user acts.
- A concise explanation of what will be sent again when retrying audio. No automatic resubmission.
- A persistent, non-focus-stealing entry point while recovery remains available. If the tray is unavailable, retain another reachable entry point.

Do not disable a user's ability to quit indefinitely. Offer **Keep working** and **Quit and discard** when memory-only work would otherwise be lost; system shutdown or a crash may prevent a prompt.

### 5.3 Prioritization and ownership

One active operation owns its recovery state. If a new failure competes with existing recoverable work, do not silently overwrite it: explain the trade-off, allow the user to copy or discard the existing item, or cancel the new operation. Do not promise multiple retained recordings or persist audio as a workaround.

## 6. Functional requirements

### A. Capture and setup

**R1. Shortcut and target.** If a shortcut cannot be registered, explain that it is unavailable and offer Settings. Preserve the last working shortcut where feasible. If the destination is not editable or is prohibited, stop before capture/insertion and explain what to select.

**R2. Microphone unavailable.** Distinguish permission denied, no device, disconnected or disabled selected device, device busy, unsupported format, timeout/no audio, and unexpected failure when the OS provides enough information. Offer the appropriate Settings destination or device picker, not a generic network diagnosis. Do not silently substitute a pinned device.

**R3. Short, silent, or cut-off speech.** Explain short capture or low signal without asserting an unverified cause. Offer another attempt and an optional explanation of first-word settings. Never silently enable pre-roll. A recording stopped at the memory limit must be marked possibly incomplete and reviewed before insertion.

**R4. Interruption.** On disconnect, cancellation, sleep, shutdown, or crash, report only what is known. If captured audio is incomplete or unavailable, do not promise a retry. If the process has already exited, do not claim in-memory work survived.

### B. Transcription, formatting, and retry

**R5. Service and connection errors.** Differentiate transient network/timeout/rate-limit/service errors from rejected configuration or keys where reliable. Offer explicit retry only when policy permits and the original audio is actually available. Provide a route to key, language, engine, or network settings where appropriate; never display keys or raw provider error bodies.

**R6. Retry contract.** Keep the existing single in-memory recording, original settings/provenance, ten-minute expiry from the original failure, and 64 MiB cap. Retry never extends expiry, happens automatically, or changes the source target without revalidation. Starting a new recording must first warn if it would discard recoverable audio; cancelling that prompt leaves it intact. Discard clears it immediately. Respect existing retry eligibility, including cancellation behavior and pre-roll provenance.

**R7. Long recordings.** If segments fail or joins are uncertain after existing fallback, show marked sections in review and do not auto-insert the uncertain result. Explain that markers indicate missing or uncertain speech, not a complete transcript. A successful fallback may still contain transcription errors.

**R8. Formatting failure.** When a usable transcript exists, identify which version is available and whether it has already been typed. If the app uses untidied text, label it accurately. Do not silently discard the only usable result or describe it as fully formatted.

### C. Insertion and undo

**R9. Before insertion.** Revalidate destination window and control, including risky-target rules. If validation fails before input is sent, retain text for review/copy and say nothing was typed **only if known**. Do not retarget automatically.

**R10. Ambiguous or partial insertion.** Stop sending input. Show **“Some text may already be in the app. Check it before copying or trying again.”** Provide review and explicit copy; do not automatically resend, replace, or delete. Do not imply that a whole retry is safe merely because the app holds the full text.

**R11. Cancellation and timeout.** If no input was sent and that fact is known, say so. Otherwise use the ambiguous-outcome wording and preserve available text under existing recovery rules. Never promise cancellation reverses provider requests or already inserted content.

**R12. Undo.** Explain when undo is unavailable because the target changed, the action expired, the app is busy, or automatic removal exceeds the existing limit. Offer copy of original words when permitted. If undo may be partial, stop; warn that some text may already be removed and offer original words to copy. Never automatically send a second sequence of backspaces.

**R13. Clipboard.** Copy only on explicit action. Report failure without claiming a copy occurred; keep the recovery text available while its policy allows. Do not overwrite or restore the clipboard as an implicit side effect of retrying insertion.

### D. Ask Ivy

**R14. Review before application.** Show original and candidate where appropriate, preserve explicit accept/discard, and prevent automatic application if selection or destination validation fails. Reject unsafe control characters and do not offer command execution in prohibited targets.

**R15. Failed acceptance.** Distinguish no insertion from uncertain/partial insertion. Preserve the candidate for recovery where permitted; do not automatically retry acceptance or send Enter. Explicitly tell the user to inspect the target before copying.

### E. History, privacy, and Notes

**R16. History availability.** Explain separately when a transcript is unavailable, audio was not saved, retention expired, an entry was deleted, or playback cannot run. Pre-roll dictations and their retries must continue to omit saved history audio even when audio history is enabled. Do not suggest audio can be restored when it cannot.

**R17. Sensitive data.** Explain the difference between a memory-only recovery artifact and existing opt-in history. Clearly communicate that cloud retries resend audio and that pre-roll becomes part of normal transcription once used. Do not store pre-roll audio or its hash in Ivy Say history or diagnostic files; do not weaken existing retention or deletion policy.

**R18. Note saves.** Show pending, saved, and failed states based on the actual write result. On save failure, retain editable content in the window and offer **Retry save** and **Copy note**. Before an in-app close or switch would discard unsaved changes, offer **Keep editing**, **Retry save**, and an explicit discard path. Do not claim a save succeeded while a write is pending or failed. An OS crash or forced termination may still lose unsaved content.

**R19. Notes recovery and deletion.** Make Trash and restore discoverable, explain the existing seven-day cleanup and permanent deletion, and confirm emptying Trash. State separately whether versions are available; do not promise a deleted version can be recovered. If a notes folder or file cannot be read, surface the failure rather than interpreting an empty list as proof that notes are gone.

**R20. Local storage and encryption errors.** Explain unavailable/unreadable settings, key, personalization, or history without exposing paths or secrets unnecessarily. Do not overwrite an unreadable encrypted store automatically. Guide the user toward restoring access or a known backup where one exists; never claim decryption or recovery is guaranteed.

### F. Application and updates

**R21. Updates.** Distinguish check, download, verification, installation, permissions, and restart failure. Never bypass verification. If an automatic retry is paused, say so and explain the next available safe action; do not claim an update succeeded until installation can be verified.

**R22. App access.** If the tray is unavailable, keep a usable window/pill route. Respond to display and scaling changes so recovery controls remain reachable; provide keyboard access to essential recovery without requiring drag or precise pointer placement.

**R23. Failure of recovery itself.** If a recovery action fails, keep the current artifact whenever possible, say what failed, and provide the next safe alternative. Do not recursively replace the original error or discard work. If retention expires during an open panel or an action races with discard, re-check and explain the actual outcome.

## 7. UX copy and interaction examples

| Moment | Headline | Supporting text | Primary action | Secondary action |
|---|---|---|---|---|
| Transient service failure with retained audio | “Couldn't transcribe yet” | “Your recording is held in memory until [time]. Retry sends the same audio again.” | Retry | Discard |
| User starts a new recording while old audio is retained | “Keep your previous recording?” | “Starting a new recording will discard the recording waiting to retry.” | Keep previous recording | Start new and discard |
| Insertion outcome uncertain | “Check the app first” | “Some text may already be there. Check before copying or trying again.” | Review text | Copy text |
| Partial undo | “Undo couldn't finish” | “Some text may have been removed. Your original words are available to copy.” | Review original | Copy original |
| Missing long-audio segment | “Review the missing section” | “Some audio couldn't be transcribed. Marked sections need your attention; nothing was inserted automatically.” | Review text | Copy text |
| Note save failure | “Note not saved” | “Your changes are still in this window. Check access to your Notes folder.” | Retry save | Copy note |
| Audio expired | “Recording no longer available” | “The retry window ended. Start a new dictation.” | Dismiss | — |

Copy is illustrative. Never use “nothing was inserted” when an insertion attempt might have partially succeeded. Display the actual expiry, not a fresh ten-minute estimate on each retry. Avoid showing a false precise countdown if the clock or state cannot be trusted.

## 8. Accessibility and interaction requirements

- A screen reader announces a concise change in status without repeatedly reading private transcript content. Recovery panel title, outcome, and actions have clear accessible names.
- Essential recovery actions are reachable with the keyboard, including when the pill intentionally avoids stealing target focus. Clearly document the menu/tray keyboard route; test it with the tray unavailable.
- Focus follows the user's explicit navigation into a recovery panel; closing it returns focus predictably where possible without simulating clicks in other apps.
- Distinguish outcomes with words and structure, not color, icon shape, or motion alone. Support high contrast, text scaling, and reduced motion.
- Recovery content reflows at supported display scales and screen sizes; long text can be selected and scrolled without hiding actions. Test multi-monitor changes and off-screen recovery.
- Countdown updates must not repeatedly interrupt assistive technology. Announce meaningful thresholds and expiry once.

## 9. Acceptance criteria and test plan

The following are release gates for the relevant implementation, not claims of completed testing.

### Automated tests

1. Table-test the recovery state matrix: artifact type, destination outcome, retry eligibility, expiry, cancellation, discard, new recording, and concurrent action races. Assertions must prevent an unsafe “nothing inserted” message after possible partial input.
2. Inject failures before, during, and after a multi-batch insertion and undo. Verify input stops, no automatic replay/backspaces occur, recovery survives, and outcome copy is accurate.
3. Test retry classification, same-audio/settings provenance, original expiry, one-recording cap, 64 MiB cap, cancel/discard/expiry races, and warning before replacing retained audio. Verify no automatic retry or persistence.
4. Test long-audio chunk failures, uncertain joins, full-recording fallback, memory limit, review markers, and prohibition on automatic insertion of uncertain text.
5. Test Ask Ivy target/selection changes, forbidden targets, unsafe content, cancel, failed accept and ambiguous partial insertion.
6. Test note read/write failures, full disk or access-denied simulations, pending saves, failed close/switch, retry, copy, Trash, permanent deletion, and unavailable versions. Never report success before the write succeeds.
7. Test existing history retention and deletion, missing audio, playback failures, pre-roll omission including retry provenance, and encrypted-store failure without destructive reset. Preserve existing privacy and UI-smoke assertions.
8. Test update check/download/verification/install failure without bypassing verification; ensure prior failed-install pause is accurately communicated.
9. UI automation verifies every recovery action has a name, keyboard route, clear destination outcome, and usable focus; tests layout at multiple scales, high contrast, reduced motion, long strings, expiry, and unavailable tray.
10. Confirm errors and diagnostics do not include audio, transcript, API keys, provider response bodies, pre-roll hashes, or new telemetry. Test existing diagnostics behavior rather than disabling diagnostics or weakening assertions.

### Manual / real-device validation

- Test denied permissions, mute, device unplug/replug, exclusive-mode contention, changed default/pinned input, sleep and wake, and display changes on real Windows devices.
- Test network disconnect during upload, timeouts and rate limits with controlled mocks or test infrastructure; verify user-initiated retry and no duplicate insertion.
- Test browser editors, Office-style editors, terminals, elevated targets, remote desktops, and applications with unusual input behavior. Record unsupported or ambiguous cases rather than claiming universal compatibility.
- Exercise screen reader, keyboard-only, high contrast, large text, reduced motion, and multi-monitor scenarios.
- Test note save failure, app close, update failure, and process termination with disposable test data. Do not claim recovery after power loss or forced termination unless observed and supported.
- Run moderated, consent-based usability sessions using non-sensitive sample content; test whether participants identify the safe next action and avoid duplicate text.

## 10. Rollout and sequencing

1. **Inventory and instrumentation of facts:** map current states, failure paths, and existing persistence rules; build the test matrix without changing retention or adding telemetry.
2. **Safety-critical recovery:** ambiguous insertion/undo, retained-audio replacement warning, retry expiry, long-audio review, and recovery action failures.
3. **Storage and content:** unsaved Notes, history/playback explanations, encrypted-store failures, and accessibility coverage.
4. **System resilience:** microphone guidance, tray/display availability, update failure communication, and interruption scenarios.
5. **Validation and release decision:** run automated gates and documented real-device/accessibility checks. List residual limitations and untested environments explicitly; do not release on the basis of visual mockups alone.

Each phase can ship only if its changes preserve the existing privacy and data-retention invariants. Feature flags, if needed, must not create a less-safe fallback path.

## 11. Open decisions

1. Should the shared recovery panel replace the existing recovery window or extend it? Prototype both while preserving all current access routes.
2. What warning thresholds are useful for audio expiry without distracting users? Validate with assistive-technology users and avoid changing retention.
3. How should multiple competing recoverable text artifacts be presented within the existing memory and privacy policy? Define a bounded policy before implementation; do not silently discard either item.
4. Which Windows versions, target applications, screen readers, and scaling settings form the officially supported release matrix?
5. What constitutes sufficient evidence that input was fully delivered to a third-party editor? Separate “input sent” from “document saved” in all copy.
6. Should a first-run pre-roll offer be presented? This remains a separate product decision and must not silently enable pre-roll.
7. What approved, user-supplied backup guidance is appropriate for encrypted local data and plain-text Notes without introducing a new backup service?
