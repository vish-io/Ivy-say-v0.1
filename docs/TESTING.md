# Windows acceptance checklist

Use a test Groq account and non-sensitive sample text. Automated tests cover WAV, Ogg encoding, chunk logic and mocked provider requests, not OS integration or the live provider. Check current Groq model availability and costs before testing.

1. Build, run tests, and publish using the README commands. Launch the published app on a clean Windows 10/11 account with microphone permission enabled.
2. First launch opens settings. Save a valid key, close and reopen the app, and verify dictation works; confirm `groq.key` is ciphertext and contains no plaintext key. Replace and remove the key; restarting after removal should show settings. Check that another Windows account cannot decrypt the first account's key.
3. Focus Notepad; choose a dictation shortcut in Settings first, then press it, speak, and press it again. Check output for default prose and for Code, Email, and Bullet prefixes. Exercise punctuation, Unicode, multiline output, fast repeated shortcuts and very short or silent recordings.
4. Test both models and disable polishing. Confirm disabled polish returns raw transcript and does not interpret spoken mode prefixes. Check observed timings over a range of utterances and network conditions; do not assume a fixed latency.
5. Focus another window while processing. Verify nothing is injected into it and the recovery window shows the output. Change focus during a long insertion and verify the partial-insertion warning. Copy manually and check the target before pasting.
6. Exercise invalid key, network disconnect, provider rejection and formatter failure. Verify errors reveal neither keys nor response bodies; formatting failure should insert the raw transcript if the original target is still focused, and display a warning in the pill. With history and audio retention disabled, check that no audio or transcript files were written.
7. Leave Microphone on “Use Windows default”, connect a headset, dictate, then unplug it and dictate again: both attempts must record, the second through whatever input Windows falls back to. Then select a named device, unplug it, and dictate: the pill must say the device is not connected and that the Windows default is being used, and recording must still succeed. Plug it back in and confirm the next dictation returns to it. Open Settings with a headset attached, unplug it, and re-activate the window: the picker must drop the device and keep a valid selection. Check duplicate device names, no devices at all, denied microphone permission and unsupported formats still produce a useful error, and that automatic stop at 115 seconds and the memory cap still hold. Deny microphone permission, remove/disconnect the device, and test unsupported microphone formats. Confirm a useful error and that a subsequent valid attempt works. Check automatic stop at 115 seconds and maximum memory protection.
8. Occupy the hotkey with another app before launching, open a second Ivy Say instance, and test quitting while idle, recording, and processing. Verify no lingering microphone capture or process. Test standard and elevated targets, multiple monitors, DPI scaling and screen-reader access.
9. Review unsigned binaries, dependencies, update/distribution plan, privacy policy, provider terms, threat model and accessibility with your release team before deploying to users.

## Language and recognition checks

Test auto-detect and the selected spoken-language setting with the same phrase, including short clips and background noise. Compare the raw Whisper transcript to the AI output, and test Hindi and Punjabi only with appropriate speech. Check a name without hints and with an optional spelling hint; then clear the hint and verify it is no longer included. Inspect a synthetic multipart request in automated tests for the correct language and hint fields. Manually confirm non-sensitive hints are saved locally and transmitted to Groq, and review the output for invented name changes. Mixed-language speech and low-volume audio can still be misrecognized.

## Personalization checks

Use non-sensitive invented terms. Save vocabulary and a correction like `grindel wald => Grindelwald`, enable personalization, and confirm the comparison shows Whisper, local correction, and formatter output separately. Verify rules match whole phrases case-insensitively without replacing substrings or applying a second rule to already replaced text. Disable and save; verify no personal hints or corrections are used. Re-enable, restart, and confirm the profile survives. Delete data and verify it is gone after restart. Inspect `%LOCALAPPDATA%\IvySay\personalization.dat` for ciphertext, not the sample terms. Exercise unreadable/corrupt profile, duplicate rules, empty fields, and long hints. Test accents with representative recordings and measure accuracy and latency; no training occurs.

## Insertion and provider security

Use only harmless sample text. Check normal one-line dictation in Notepad remains automatic. There is one behaviour now, not levels: check that multi-line and tabbed output, and a known Windows Terminal window, show a review window without typing. Confirm the review window refuses to offer insertion into a terminal, that an unidentifiable process is typed into normally, and that there is no Settings control that can turn these checks off. Verify copying is explicit, and that control characters cannot be automatically typed or copied. Automated unit tests cover the guard itself (InsertionGuardTests); a signed-in Windows session is still needed for the UI half. Check target/focus switches during processing and insertion; confirm warnings and verify potential partial output. Test IDE integrated terminals, browsers, remote desktop, password fields and elevated applications: detection is incomplete, so level 2 is recommended. Automated tests use mock HTTP responses for oversized responses, unexpected finish reasons, and insertion policy; they are not a live provider or Windows UI test.

## Streaming output

With a test Groq key and harmless dictations, verify default preview shows fragments in the pill status tooltip, then inserts only once after completion. Verify multiline results are held for review, and that no setting exists to type them automatically. Direct streaming has been removed; the pill may show a preview but nothing is typed until the result is complete. Switch focus and disconnect the network after typing begins: verify no raw transcript is automatically inserted and the recovery window warns about already-inserted partial text. Test an error before the first fragment and the raw fallback, a long dictation, Unicode, Code/Bullet output, and optional comparison. Measure time-to-first-visible-text and total latency separately. Automated tests simulate server-sent events; they don't test live Groq, actual Windows focus behavior or partial insertion.

## First-word latency and WPM

Use a test key. Check the pill shows “Done in …s” after an AI-formatted result, measured from starting the AI request to successful SendInput of the first completed word, not recording or Whisper time. Compare the streamed first AI fragment timing in the comparison window: it measures a different event and can be lower. Try preview and direct-streaming modes, a single word, a focus change, formatting failure and AI disabled; no AI-first-word time should be reported if no formatted text was inserted. SendInput indicates Windows accepted input events, not that the application rendered them.

In My words, check the seven-day figure after multiple successfully inserted dictations of known word counts and audio duration. Verify weighted total words / total recording minutes, today plus six previous local calendar days, no count for review-only or partial failures, persistence after restart, and Clear stats. Inspect the stats file for aggregate counts and durations only, no transcription text. Check Unicode, punctuation, code, and no-speech behavior. Unit tests exercise the timer and daily aggregation, not actual OS insertion or live-provider timings.

## Formatter fallback

Automated mock tests simulate 429/503 and an interrupted stream on the primary, successful 120B fallback, errors from both models, bad credentials, cancellation and partial direct insertion. Manually with an authorized test account, verify 20B is selected for ordinary short speech, and 120B is selected for a long dictation or a supported explicit English correction cue. Test threshold boundaries, disabled smart selection, and comparison-window model/reason reporting. Verify both 20B-to-120B and 120B-to-20B fallback paths. If safe and feasible, use a controlled network/provider stub to simulate eligible failures: preview should clear before switching to 120B; a direct stream that has already typed any text must not retry or insert raw text. Check model indication, latency including both attempts, failure messaging, and account-specific quota/cost behavior. Compare quality and latency over identical raw transcripts; routing accuracy and model quality are not established by mock tests. Never share API keys or transcript data in test logs.

## Long dictations and compression

Use non-sensitive speech and a test key. Test below and above the fixed 14-second threshold, at 8 seconds and at 20 seconds, with each compression setting. There is no longer a switch or a seconds box to test; confirm neither exists in Settings. Inspect the comparison window for chunked/full/retry labels, and check that recording-time uploads happen only when chunking is enabled and the threshold has been reached. Test sustained speech with no pauses, pauses at boundaries, repeated phrases, numbers, names, mixed languages, silence and very short tails. Compare transcripts against manually corrected references and the full WAV baseline. Simulate an empty, failed or ambiguous chunk and ensure a full uncompressed retry occurs; cancellation must not retry. Test closing the app and losing the network mid-recording. Confirm audio remains in memory and no files are created. Live recognition quality, quota use, latency, microphone operation and focus/insertion require Windows and a real account.

## Capture integrity and restart diagnosis

Wait for Listening, then dictate a known phrase and play back the original audio in the comparison window. Repeat after reboot and a microphone reconnect, changing the Windows default device, and with an explicitly selected device. Verify the selected source, timing, words and playback level; a visible level does not establish that speech is intelligible. Check identical-name devices fail safely rather than silently selecting the first. Test muted and disconnected inputs, low-volume speech, constant DC, noisy silence and clipped speech. Nearly flat audio should be rejected without typing a Whisper hallucination; noisy silence is not guaranteed to be detected. Test closing comparison during playback, app shutdown during capture startup, and empty/failed chunk handling. With compression off and chunking disabled, use non-sensitive speech to compare captured playback against the raw Whisper transcript for both models and language settings, before and after reboot. Automated PCM and HTTP tests cannot validate actual Windows devices or Groq recognition.

## Simplified settings navigation

On a clean account, verify General shows the key input expanded and the user can save a key, choose a language, microphone, both shortcuts, AI polish and insertion safety mode. On an existing account, check the key section is collapsed but can be expanded to replace or remove the key. Verify My words saves separately and the global Save settings button is hidden on that tab; General and Advanced use the same Save settings button. For every advanced setting, select a non-default value, save, close and reopen; verify the value remains unchanged. Save a General-only change and verify it does not reset hidden Advanced values or personal words. Test all three safety levels and direct typing warning; retain the privacy notices and checks. Verify shortcut changes apply after saving and conflicts preserve the old shortcut. Test scroll, keyboard navigation, focus, high-DPI scaling, narrow windows and maximized windows.

## Animated pill and optional idle hiding

Verify the monochrome composing orb and single-line status against the reference, and right-click for Settings/Quit. With hiding off, the pill stays visible. With it on, close Settings and wait five seconds: the pill should hide, then the registered shortcut should show it without stealing focus and begin recording in Notepad; the next press stops recording. It must remain visible while listening or processing, show completion/errors for at least five seconds, then hide again. While hidden, click the Ivy Say notification-area icon (check the hidden-icons arrow) and confirm Settings opens without recording; right-click its icon to test Settings and Quit. Disable hiding and confirm the pill stays visible. Simulate tray creation failure and verify the pill remains visible; test Explorer restart, multiple monitors, and taskbar hidden-icon placement. Test first-run missing key, unavailable hotkey, failed microphone startup, cancelled/review dictations, automatic stop, shutdown, multiple DPI settings, reduced-motion Windows setting and drag. Test behavior across different foreground apps and focus changes; CI cannot validate real hotkeys, microphone, focus, desktop rendering or timing.

## Dictation with settings open

With a test key saved, leave Settings open, focus Notepad and dictate normally without closing or restarting Ivy Say. Then focus an editable settings text box, start and stop a dictation, and verify insertion occurs in that same box. Start a dictation and move focus to a different settings control before completion; ensure nothing is inserted there and recovery appears. Check the key/password box and buttons are not accepted as dictation destinations. Repeat with safe preview, level-0 direct streaming, change of external app focus, and the 115-second automatic stop while Settings stays open. Change and save a preference during recording: verify the recording uses its starting settings and subsequent dictation uses the saved change. Replace or remove the key during an in-progress recording: verify the recording uses its start-time key while the next uses the newly saved key or asks for one. Shortcut changes apply after saving when no dictation is active. Test actual Windows hotkeys, focus and SendInput: mock/unit tests cannot validate these.

## Night-mode settings appearance

On Windows, inspect General, My words and Advanced at 100%, 125%, 150%, 175% and 200% DPI, including moving between monitors, minimum size, maximized size and scrolling. Confirm no clipping or footer overlap. Check keyboard-only tab navigation, dropdown selection and focus ring, animated chevrons, and tab transition. Test input contrast on black and disabled states. Change a setting and confirm the saved feedback and persistence; shortcut changes still require a restart. Open the key drawer and check show/hide, replacement, removal and DPAPI storage; it must not allow dictation into either representation of the key. Verify all existing security warnings, review modes, My words save/delete and Advanced options retain their behavior. The image is a single reference frame, so visually compare the animation against the original video if available; exact visual parity cannot be verified by CI.

## Icon and themed dialogs

Check the Ivy Say icon on the executable, taskbar, Alt+Tab and Settings title bar on Windows. Windows may cache an old taskbar icon; unpin/re-pin after updating if needed. In Settings, test Clear stats and Delete my words with Yes, No, X, Escape, and Enter: only explicit Yes should clear data. Test the security and direct-streaming warnings, error/OK messages, and duplicate-instance prompt, including keyboard-only access, long text, DPI scaling and topmost pill interaction. Confirm dialogs stay on screen, are readable, and closing a dialog does not quit the application unexpectedly. Windows CI includes an off-screen rendering and button-result smoke test, not a full desktop or accessibility test.

## Living Ivy (Paper windows, Moss Bud)

The app has one design system, `IvySay/LivingIvyTheme.xaml`, in two palettes under the shadcn token names, plus three radii — leaf corners `20,6,20,6` for cards, `8` for controls, `12` for panels.

- **Paper**, every window: `#F3F6EC` page, `#FFFFFF` card, `#E8EEDD` raised, `#D5DEC8` hairline, `#718270` control outline, `#14221B` text, `#4D6155` muted, `#2F6B3A` accent, `#725400` warning, `#B3261E` danger.
- **Moss**, the Bud, its menu and the tray only: `#10201A` surface, `#1F372C` raised, `#2C4A3B` hairline, `#EEF3E6` text, `#A9BCAE` muted, `#B7E26B` lime, `#D8A13A`/`#F2D35E` warning, `#FF8A80` danger.

Every window merges it, and `IvySay/Palette.cs` mirrors it for anything painted from code, including the WinForms tray menu. The two palettes must not cross: a window rendered on the Bud's dark surface, or a Bud drawn in the window's green, is the failure this split exists to prevent, and `ThemeTests` pins both.

The Garden is 960 × 680 (minimum 760 × 520) with **one scrolling column capped at 720 px and centred**, and the vine is a 120 px gutter inside that column — not a sidebar beside it. Settings is a page of the Garden, hosted in `SettingsHost`, never a window of its own. Check both at the design size and at the minimum: the column must stay centred and ≤720 px, no vine label may truncate, no chip may cross the drawer's edge, and the drawer must cover the page only while it is open.

The signature mark is the Bud (`IvySay/IvyBudView.cs`): one parametric vine drawn in five shapes — Rest (seed), Grow (tendril whose length is the real microphone level), Stem (straight, working), Leaf (curled tip, text landed), Knot (loop, something failed). Shape carries the meaning; colour is the second cue, and every Bud on screen sits beside a word that says the same thing.

On Windows, check every window at 100%, 125%, 150%, 175% and 200% DPI, including moving between monitors, minimum size, maximized size and scrolling: no clipping, no footer overlap, no leaf corner cropped. Confirm cards are `#172B22` with a single `#2C4A3B` hairline and no shadow, that only one action per view is lime-filled, and that focus rings are the lime ring rather than the system default. Check keyboard-only tab navigation, dropdowns, switches, disabled states and text contrast on the pill over light and dark desktops. The pill must stay readable over any app: it is always Moss-on-dark, never inverted.

The pill is the Bud. Resting, it is a 34 × 12 capsule holding the 4 px seed and its 2.5 px echo; open, it is a 46 px capsule with the Bud, the state word, a level meter, an elapsed chip, a stop control and — on failure — a recovery chip. Watch one dictation end to end: the seed should grow into a tendril as the microphone opens, hold as a straight stem while the text is being written, curl into a leaf when it lands (one small outward breath), and rest again 0.6 s later. Deny microphone access and confirm the knot, the words "Can't hear you", and the recovery chip, all three.

CI asserts the two token sets and their agreement with `Palette.cs`, that the Garden is one centred ≤720 px column with a 120 px vine gutter, that `SettingsWindow` is gone and Settings is hosted as a page, that opening Settings creates no window, and that both the Garden and every Settings tab lay out at the design size and at the minimum., the absence of gradients/shadows, the card surface, the primary button's fill, the tray palette, the one-hue kinetic grid, that every window merges the theme and that the retired `ObsidianTheme.xaml` is gone, the seed's size and lime accent, and the capsule geometry on every morph frame (`IvySay.Tests/ThemeTests.cs`, `IvySay.UiSmoke`).

Three regressions from the last round of screenshots are now asserted rather than remembered. Every Settings tab must open with its own name at display size and a one-sentence lead, and every card on it must hold at least one real control — an explanatory card is a paragraph pretending to be a setting, so its text belongs in the collapsed "About this page" FAQ. The ghost button styles (`SecondaryButton`, `QuietButton`, `DestructiveButton`) must be declared *after* the implicit `Button` style they build on: a `BasedOn` that resolves to nothing paints black text on a transparent fill, which is what made "Change" and "Back to Ivy Say" read as stray labels instead of buttons. And the `TabPanel` that holds the five tab headers must be `HorizontalAlignment="Stretch"` — aligned `Left` it sizes to its own desired width and clips every label to "Start l / My wo / Advar". Every Garden page is held to the same introduction rule. Appearance, contrast and motion still need a desktop check.

## The two shortcuts, and quick undo

On a clean account, first launch must leave **Start dictation** reading *"Not set — click to choose"* and register no dictation key at all: pressing the old defaults must do nothing. **Undo the last dictation** must read `Oem3` by default. Choose a dictation key, save, quit and relaunch, and confirm both choices survive. Try to save the same combination for both; the second must be refused rather than silently shadowing the first.

Dictate a sentence into an ordinary editor, then press the undo key within a minute. The tidy sentence must be **removed** and the raw words typed in its place, with no selection, no clipboard use and no other text touched. Confirm undo says *"Nothing to undo yet"* before any dictation, *"Too long ago to undo"* after more than a minute, *"Click back where the text went, then undo"* while another window is focused, and *"Finish, then undo"* during a recording. Confirm it is not offered after a review-window insertion, a snippet, or a dictation tidy-up left unchanged. Send a sentence containing an emoji and confirm undo removes it cleanly (one backspace per character, not per UTF-16 unit). Change focus mid-undo if you can, and confirm it stops, says why, and offers the raw words through **Get last text back** instead of retrying.


On a real Windows desktop, record various shortcuts (F keys, letters and combinations with Ctrl, Alt, Shift and Win). Check toggle mode starts and stops without restart. Choose a conflicting or Windows-reserved shortcut and verify save fails without losing the prior binding. Escape and Enter may be captured as keys; click the capture button to cancel. Modifier-only and Fn keys are not supported. In hold mode, press and hold the selected trigger, speak, then release either the trigger or a required modifier: recording stops and insertion occurs once. Check the trigger is consumed, unrelated keys pass through, no unwanted typing or foreground action occurs, auto-repeat does not restart, and injected input does not trigger recording. Repeat with very quick release during microphone initialization, failed startup, settings open/closed, hidden pill, 115-second stop, key release outside the target, lock/unlock, focus change and network errors. Confirm shortcut changes are blocked during a recording and work after save without restart. Verify no keyboard activity is written to disk; only selected shortcut settings are persisted. Windows can intercept shortcuts, modifier actions can affect apps, and release delivery can fail on desktop/session transitions; automatic recording limit is a safety backstop. Automated tests cannot validate real device hooks or global shortcuts.

## Themed UI and idle diagnostics

On Windows check tabs and selected dropdown items, typography, animated scrollbar, custom arrow and hand cursor (text inputs must retain the I-beam), keyboard focus and text contrast. Move and click in Settings to check the supplied kinetic grid: dim grey lines and dots, monochrome cursor warp, glowing white nodes, smooth mouse following, and expanding click ripples without blocking controls. Check resize, minimize/restore, rapid clicks, CPU usage while idle, and Windows reduced-motion/high-contrast behavior. Check compact arrow and hand cursor hotspots at 100–200% scaling; text inputs should retain the I-beam. Test high DPI and reduced motion. For idle failure, leave the app idle for several minutes and then dictate with with connection preparation, after sleep/resume and with a disconnected network. Compare microphone startup and transcription messages; record the sanitized stage and HTTP code only. Never share your key, transcripts or audio. CI does not reproduce a user's network, device, audio power management or desktop behavior.

## App context

On Windows, opt in under Advanced and test toggle and hold shortcuts in multiple applications, changing focus immediately after activation. Verify Groq requests in a controlled test contain the original foreground process name only and no title, path, page or document content. Test disabled, missing/exited process, AI formatting off, unknown names, delayed lookups and fallback model; dictation must not wait on lookup or weaken insertion checks. A browser name must not imply a specific site. Never record real transcripts or credentials in test logs. Compare outputs using the same non-sensitive transcript with and without context; the model can still ignore the hint.

## Personal words and snippets

Verify enabled and disabled vocabulary requests and 160-character whole-term cap, hostile tag escaping and both formatter models. On Windows test Ctrl+Alt+Win+D in supported and unsupported apps, password controls, empty and long selections, focus changes, canceled confirmations, shortcut conflicts and inaccessible providers. No keystrokes or clipboard should be monitored. Confirm encrypted storage, reload and unchanged unsaved settings. For snippets test disabled, exact and near matches, formatter bypass, AI-off, guarded and review-all modes, direct streaming and focus changes. Test actual recognition separately; matching is based on Whisper's raw text.

## Whisper turbo, and large v3 behind it

In a real session, confirm ordinary dictations go to `whisper-large-v3-turbo` (the comparison window names it). There is no model picker in Settings: check that `Model` and any "Accuracy" control are gone. To exercise the fallback, point the client at a stub or temporarily make turbo fail: a 429 or 503 on turbo must be retried once on `whisper-large-v3` with the same audio, and the result must be used. A 401, a cancellation and a dropped connection must **not** be retried — the dictation fails once and says so. If both models fail, the user sees one failure, never two dialogs and never a partial transcript.


Test pill and mode hotkey through all styles, including app context and explicit format commands, snippets, disabled AI and direct streaming. Compare real transcripts for meaning preservation on both models. In Windows open a note from the bar and dictate into it with the notes window focused; confirm the text lands in the open note and not in another app, and that Escape and Close behave. Test a moved folder, an unwritable folder (permissions/full disk), a missing key, microphone errors, formatting failure, focus changes and held shortcuts, and confirm no automatic history file is created in ordinary dictation with history disabled. Confirm the retired Quick Notes switch and its shortcut are gone everywhere. Test speakers and headphones, failures, recording startup, completion and shortcut conflicts: exactly one sound — the cue when listening starts — and nothing when it stops or text lands.

## Buffered insertion and cues

Test Wait until the text is ready against Notepad, WPF editors, browsers and Unicode/emoji text, including large text, multiline, guarded review, focus switching, elevated targets and partial/blocked input. SendInput acceptance is not proof of target rendering. Confirm direct streaming remains incremental and that partial failures are never automatically retried. Test the start cue at different volume levels and speakers/headphones; it is always on and may be recorded by the microphone, but no cue plays when listening stops or a result lands. Check the style option on the pill context menu and Ctrl+Alt+Win+M.

## Formatter fallback, question guard and themed controls

Try questions such as “what day is it”, commands and quoted instructions in both preview and direct modes; verify recognized cases do not stream prematurely and false positives preserve the dictated text. Repeat multilingual, paraphrased, adversarial and benign samples; guard tests do not prove model safety. Test both GPT models and third fallback with a real account (preview access, pricing and behavior vary), timeouts, cancellation, partial streams and no retries after direct insertion. On Windows check right-click menu, keyboard navigation, dialog transparency, text input, selection, IME, password field, focus, disabled state and the focus ring at high DPI and reduced-motion settings.

## Network reconnect

On Windows start a dictation, disconnect Wi-Fi during the upload or idle, then reconnect; repeat dictations without restarting the app. Test DNS failure, VPN/proxy changes, sleep/resume and actual internet restoration. Include chunking on/off, connection preparation, formatting in flight, HTTP auth/rate errors and direct streaming interruption. Expect old in-flight requests to complete or fail normally, new requests to use a refreshed pool, no automatic transcription retry outside the existing full-recording chunk fallback, and no duplicate insertion. If it still fails, report the sanitized stage and whether it says DNS, secure connection, proxy or generic connection; do not share keys, audio or transcripts.

## New installation defaults

With an empty temporary LOCALAPPDATA, check that dictation is unbound and the undo key is Oem3, English, Whisper turbo, 24 kbps, transcription while speaking from 14 seconds, smart routing at 40 words, AI polish, unrestricted automatic insertion, app context, and sounds. The warm-connection option should not be present; connection preparation starts for every recording. Separately load existing preference files and verify their explicit settings and old missing-property defaults remain unchanged, while connection preparation runs.

## Correction learning (Windows interactive)

Confirm the option is off by default and saving it is explicit. With it enabled, in an accessible non-password text field, insert a short dictation with a misspelled name, wait at least one second, correct one word, leave the caret in the same field and wait 25 seconds; inspect My words for the candidate. Check empty fields, text between existing content, start/end boundaries, inaccessible apps, selection replacement, focus changes, passwords, repeated anchors, multiple edits, digits and long text. None should produce uncertain candidates. Disable learning or open Settings during observation and confirm nothing new is saved; remove individual candidates and verify they do not return as hints. Check that manual words, snippets and aliases survive learning and that Delete my words removes the candidates too. Confirm no observation for direct streaming, Quick Notes or snippets. Check Groq mock requests for bounded learned hints when enabled and none when disabled. Manual cross-app Windows testing is required; UI Automation providers differ.

## App-style learning (Windows interactive)

Verify the separate app-style checkbox is initially off. Enable it without enabling word correction or app-name sharing. In an accessible non-password text field in one app, perform three independent short formatted insertions, wait one second after each, consistently remove its final period, and keep the same field focused until the check around 25 seconds; verify the app profile appears and future Clean-mode requests contain only the fixed period hint. A different process must not receive it; browser tabs share one browser profile. Repeat with exact bullet-to-prose edits. Check the profile is omitted for explicit commands, spoken punctuation, questions, non-Clean modes and disabled preference; inspect requests to confirm process name is not sent when its separate setting is off. Check snippets, direct streaming, Quick Notes, inaccessible/password fields, focus changes, unsupported providers and Settings opening do not learn. Remove one profile and clear all; ensure words and other profiles remain intact. Confirm disabling preserves encrypted profiles but prevents learning/use. Cross-app UI Automation, Groq output quality and latency need manual testing; the automated smoke verifies opt-in and encrypted storage round-trip, not actual edit observation.

## Nearby context (Windows interactive)

With isolated settings confirm both choices default off and sharing requires separate confirmation. Enable local-only context, dictate into a supported non-password field containing a mid-sentence name with distinctive casing, and verify matching existing lowercase words can be recased without adding words; inspect network requests to verify the excerpt is absent. Change the target, caret or nearby text while recording, try selection ranges, an unsupported field, password and unknown-password providers, Quick Notes, snippets and Ivy Say settings: context should be omitted. Enable sharing and inspect a mocked request for the bounded escaped excerpt, including delimiter-spoofing text, on both formatter paths and retries; confirm direct mode buffers when sharing. Disable either option and verify no excerpt is sent. Check slow/hung providers never delay recording, and that context is not written to preferences, logs or the encrypted store. These tests require real Windows accessibility providers and should include multiple apps; UIA providers may report sensitivity and focus incorrectly.

## Encrypted history (Windows interactive)

With isolated LOCALAPPDATA confirm history and audio are off for new and existing preferences, and that neither file type is created with them disabled. Opt in to text only, then separately to audio; in an accessible regular text field dictate, check the transcript and inserted result appear only after successful insertion, play audio, and verify no plaintext content exists in history files. Verify Quick Notes, snippets, password/unknown-sensitive fields, inaccessible focus, failed/partial insertion and review-only results are not retained. Check deletion of one entry, audio only, all history, and disabling either preference without automatic deletion. Test 7/30/90-day expiration while running and on restart; 100-entry/64 MiB pruning, corrupted files, missing permissions, full disk, interrupted encrypted temp writes, app exit, and saves racing with clear/disable. Verify failures never block insertion and do not log text or audio. Test playback and Settings navigation on a real Windows session; automation cannot prove accessibility provider correctness, physical deletion, or model accuracy.

## Hold release, recovery and learning feedback

On Windows test a modifier-free hold shortcut and one with modifiers. Release the trigger before and after its modifiers; wait more than three seconds with a modifier still held, then release it. Dictation should wait without opening review, then insert in the original field. Cover buffered, direct streaming, repeats, early release during microphone startup, cancellation and focus changes. Confirm an insertion failure creates no automatic review popup and Recover last dictation works from both the pill and tray, retains only the latest in memory and never retries partial typing. Security review policies should still open the styled review window.

For learning, enable word learning and select Wait until the text is ready. In a supported non-password field, dictate an ordinary short sentence containing a misspelled four-or-more-letter word. Wait one second after insertion, correct just that word by at most two characters without changing any other text or trailing space, leave focus in the same field, and wait at least 25 seconds. Open My words: Latest learning check should explain the outcome and an accepted candidate appears under Learned words. Repeat with a small period edit in the same app three times for an app-style signal; check the profile list. Test unsupported/inaccessible fields, changed focus, early Settings opening, new dictation, direct streaming, snippets, Quick Notes and password fields: they should report skipped or canceled, never claim success. This requires real Windows app testing; synthetic smoke tests do not establish UI Automation behavior across apps.

## Startup and shortcut after sign-in

In a disposable Windows user account, launch a published IvySay.exe from a permanent folder and verify a quoted HKCU Run entry is created with only the fixed startup argument, enabled by default. Sign out and back in (and restart the PC), wait for Windows login startup to finish, then use the configured toggle and hold shortcuts without manually opening the app. Confirm the tray is available, no duplicate instance or unwanted review appears, and a missing key or unavailable shortcut keeps the app visible. Disable startup in General and save, sign out/in and verify it does not start. Re-enable it; verify registry failures report an error and do not silently save an incompatible setting. Test paths with spaces, moving the executable, an OS-disabled startup entry, quitting the app, uninstalling the installer version, and `dotnet run` without registering dotnet.exe. No key or dictated data should appear in the Run entry. Windows policy and actual reboot behavior require manual verification.

Formatter meaning, cross-sentence corrections and security: see [Formatter evaluation](FORMATTER_EVALUATION.md) for a manual regression set and controlled comparison procedure.

## Investigate intermittent text insertion

On Windows 11 with non-sensitive sample text, compare the formatter output with the actual text in the focused target; SendInput's accepted event count is not proof of rendered text. In a fresh document, repeat the *same* sentence many times in Notepad and another editable app, in batch and direct modes separately. Record app/version, Windows version, keyboard layout/input method, shortcut and toggle/hold mode, timing, and pass/fail counts. Do not log private dictation or keypresses. Include plain ASCII, punctuation, Unicode and long text; test with and without held modifiers and without typing during insertion. Verify the comparison view identifies text sent rather than claiming the target received it. Confirm focus-change and partial-event paths never automatically retry already-sent text. A passing mock or Windows CI run does not establish that intermittent failures cannot occur on a user's device. Investigate event delivery and target processing before selecting a fix; do not assume a clipboard or pacing change is safe or effective without testing.

## Review card

On an interactive Windows desktop, choose Review all and dictate synthetic speech into an ordinary editor. Confirm the editable draft and raw transcript appear, difference summary refreshes on edits, audio plays/stops, and discard never inserts. Choose Insert, explicitly focus the original field within 15 seconds and verify one submission. Test focus in a different application/control, window closure, timeout, cancel, another dictation, unsafe control characters, and a partially accepted SendInput; none should cause an automatic replay. Check the original caret/selection before focusing: an identical control handle cannot prove the caret stayed in the original position. Guarded risky/unknown targets and Ivy Say settings must remain copy-only. Test keyboard shortcuts and compare target contents; Windows CI cannot prove actual focus behavior, received text, or Notepad reliability. Reviewed insertions do not currently participate in automatic learning or history.

## Theme consistency across windows

On Windows inspect General, My words, Advanced, comparison, review and the pill at default and narrow widths and at 100–200% display scaling. Confirm all controls remain readable and reachable, tabs and scrollbars work, save and keyboard focus rings are visible, reduced-motion stills the kinetic grid, and the orb and pill keep their behaviour. Comparison should use three columns at wide sizes and stacked cards in narrow windows. Verify that timing, model, privacy and recovery labels describe actual behaviour rather than illustrative claims. Automated smoke tests cover construction, surfaces and text fields, not visual fidelity or interactive targeting.

## Pill redesign

On an interactive Windows machine verify idle, preparing, listening, transcribing, formatting, complete, failure and recovery states with toggle and hold shortcuts. Confirm the listening bars respond to real microphone input and quiet down when silent (they are a level indicator, not voice recognition); respect reduced-motion; verify pill dragging, idle hiding, tray and right-click actions, custom cursor and non-activation/focus behavior. Check that no status or tooltip asserts that the target rendered text. Windows CI cannot test live microphone levels, animation appearance or actual focus behavior.

## Cohesive settings appearance

At normal and maximized sizes, and at 100%, 150% and 200% DPI, verify the monochrome grid remains visible and interactive (pointer warp and click ripples) without tinting anything, flat cards keep their hairlines, selected tabs and keyboard focus are unmistakable, and all cards, controls and sticky actions stay reachable. Check high-contrast and reduced-motion behavior. Inspect actual appearance on an interactive Windows desktop; automated rendering checks alone do not establish visual quality.

## Stitch pill states and controls

Check idle, listening, processing, completed, and failure/recovery against the supplied Stitch pill. Verify the real microphone meter responds, three monochrome dots animate only during processing, and reduced motion leaves them static. In toggle and Quick Note modes, clicking Stop must leave the original target focused and stop only the active recording; hold mode uses key release. Verify drag, right-click menu, recovery View only when text is available, style cycling and idle hide. Check dynamic width at screen edges and multiple display scaling settings. The View button must never imply audio was saved or retry a partial insertion. These interactive focus/microphone and visual checks are not covered by CI.

## Stitch surface replacement

Compare the native Settings tabs, review, recovery, history, comparison and pill against the supplied Stitch screens at matching window dimensions and DPI. Check the new top navigation, sticky actions, two-column speech controls, switch states, keyboard focus and tab order. Check narrow widths, large text scaling and every scrolling section. In particular, save personal words with their own buttons; the General/Advanced footer save does not save that tab. Verify review copy/insert safety and recovery focus with real target apps. Prototype-only data and claims are deliberately not reproduced. Automated tests do not establish pixel accuracy or validate interactive accessibility.

## Voice commands (removed — verify they stay removed)

There is nothing to test here any more, and that is the test. Voice commands could open YouTube,
Notepad, Calculator or Ivy Say, and `run command` proposed an arbitrary Command Prompt command.
The feature, its files and the Ctrl+Alt+Win+V shortcut were deleted rather than hardened. Verify:
Ctrl+Alt+Win+V does nothing at all; Settings has no voice-command switch anywhere; a
`preferences.json` containing `"VoiceCommandsEnabled":true` still exposes no such feature after a
restart; and dictating the words "open notepad" or "run command echo hello" types them as ordinary
text without starting anything. `SecurityAuditTests.NoSpeechCanReachAShell` fails if any of the
deleted files, the `cmd.exe` call, or the shortcut registration comes back.

Spoken layout words are a different feature and must still work: say "bullet point", "new line" or
"period" at the start or end of a dictation and check the text is shaped, with nothing executed.

## Opaque pill and menu

Check the pill against the five supplied states over a bright and dark desktop: there must be no rectangle behind the collapsed bar, only the capsule and its 1px rim; its interior must be opaque, corners rounded, processing dots animated, and microphone meter responsive. Verify the top-edge bar first: idle it is a small capsule with no band or rectangle behind it, it opens with a single liquid shape that keeps fully rounded corners at every frame, content arrives just after the shape, and it closes again a few seconds after the dictation finishes. Click, drag sideways, double-click to recentre, and right-click must all work over both the bar and the open pill, and the bar must stay fully on screen at 100–200% scaling and with a taskbar left, top, or right. Right-click the pill and tray icon to verify Settings, Session Recovery, Formatting Style and Quit in that order; the recovery badge means only one in-memory item is available, not saved audio, and the style badge must reflect the current mode. Test each action, keyboard menu navigation, mouse hover, high DPI, narrow/edge positions and hold-to-speak. Context menus and actual rendering need interactive Windows verification.

Also verify every route that does not depend on the pill: press **Ctrl + Alt + Win + I** with the bar hidden, with Settings closed, and while another app has focus — the pill menu must open at the pointer. Drag the bar to a second monitor, unplug or disable that monitor, and confirm the bar returns to the top edge of the remaining screen. Restart Explorer from Task Manager and confirm the notification icon returns with a balloon explaining it. Hiding the bar is no longer an option: confirm the tray icon and Ctrl + Alt + Win + I both still reach Settings, and that no setting can hide the bar.

## Direct streaming insertion investigation

Direct streaming has been removed; the remaining checks are that the pill previews text without typing it and that nothing is inserted before the result completes, in Notepad and at least two other applications. Test short and long sentences, rapid phrases, punctuation, line breaks, accented text, Hindi/Punjabi, emoji, and a held shortcut. Compare the complete visible target text character-for-character with the formatter output in the comparison window. Repeat after idle and while the target is under load. Move focus during streaming and interrupt the network: insertion should stop, recovery should explain that text may be partial, and no automatic retry should occur. Also test “Wait until text is ready” as a control. Direct streaming now coalesces fragments up to word boundaries and sends Unicode events in small batches, but Windows accepting events is not evidence that the target rendered them. These automated tests cannot reproduce the reported Notepad corruption or prove its cause; physical Windows testing remains necessary.

## Session and review hardening

Shell review no longer exists; there is no command to review and nothing to run. Cover instead the remaining safety paths: a held result in a known terminal, and a dictated line break. An app whose process cannot be read must type normally, not hold. In Settings, change General and My words independently, check the footer's unsaved indicator and each save action, switch tabs, close via both X and Close, and verify cancellation preserves edits. Test failed persistence and separate scopes.

For transcription while speaking, unmatched overlaps now trigger a complete WAV retranscription instead of joining uncertain text; this can increase latency, data use and cost on long recordings, including when the overlap was only silence. Test a quiet split, repeated words, accent changes and later corrections, and compare with the original audio. This is not a guarantee of transcription fidelity.

During processing, right-click the pill and choose Cancel processing. Also simulate a held/stale shortcut for ten seconds. Confirm no further insertion happens, partial direct streaming is not retried, and available text is offered for recovery. Test toggle and hold shortcuts, focus changes, shutdown, and all security modes on an interactive Windows desktop. The session lifecycle and injected transcription/formatting/insertion boundaries have unit tests; actual Windows insertion, microphone and focus behavior remain unverified by CI.

### Smart snippets (manual Windows checks)
- In My words, add `meeting link => https://example.com/meeting` and enable both snippets and matching by meaning. On save, verify the approval dialog lists only the name, not the expansion; cancel must leave the prior saved profile unchanged. Re-enable and approve. Never place secrets in names.
- Dictate a varied reference such as “please add my meeting link”. Confirm the proposed result is held for review, that the exact stored text appears only locally, and that inserting requires refocusing the original field. Try an unrelated sentence, two competing names, a terminal, and cancellation. Model selection can be wrong or omit a match; do not treat this as measured accuracy.
- Change a snippet name and save: approval is requested again. Disable smart matching, enable direct streaming and verify ordinary dictation retains streaming behavior. When smart matching is enabled, verify formatting is buffered. Exact full-utterance snippets remain on their existing path.
- In a controlled test account, inspect the outgoing formatter request: it may contain approved names and the dictated text but not the saved expansion. Dictated secrets are still sent as part of normal transcription and formatting. Never use real credentials for this test.

## Your words saving and learning feedback

On Windows, edit the Words and Saved phrases controls, save, reopen, and verify preferences and encrypted personalization persist. Check that an unfinished draft survives refresh/navigation; newly learned words remain intact when saving an unrelated field; editing the same field concurrently reports a conflict instead of overwriting it. Discard reloads saved values. Confirm semantic phrase matching still requests approval before sharing phrase names. Check inaccessible or private fields, changed focus, reader timeout/busy, long insertions, and unsupported edits produce generic text-free status. Run the interactive correction-learning procedure above in actual target apps; CI cannot prove cross-process UI Automation support or real microphone behavior.

## Ivy's expressions and free placement

On an interactive Windows desktop, watch the compact face over several idle performances. Approach it repeatedly: its full-size surprised face should follow the pointer without replacing active listening, working, problem or recovery controls. Start and stop dictation while hovering. Drag by the capsule to the top, middle, bottom and both edges, then to another monitor; close and reopen to check placement. Double-click to re-centre. Check dragging and right-click menus while compact and expanded, mixed display scaling, disconnected monitors, and that transparent areas pass clicks through. With reduced motion/high contrast enabled, expressions should remain still and the surprise state legible. Verify animations stop when Ivy is hidden; measure power separately. CI renders the performance catalogue but cannot validate physical drag behavior or multi-monitor DPI.

For the hover surprise, watch the eyes themselves grow and move farther apart as the mouth opens, not just the outer capsule. The enlarged expression should remain while the cursor stays nearby and replay after leaving and approaching again. With reduced motion, it should show the finished expression without animation. The render smoke samples both endpoints, but a human Windows check is still needed for timing and the visual feel.


### Ivy voice and Garden creatures
With fresh preferences, companion voice and hover voice start off. In Garden, use mouse and keyboard to toggle each unlabeled creature; its tooltip and screen-reader name describe the function, and its toggle state and outline indicate on/off. Verify the vine control survives navigating away and that Settings saves do not reset voice choices. Preview all moods, adjust volume, mute, and try without an output device. Check speaker and headphone comfort and audio timing on actual Windows hardware. Start a dictation while a preview is playing: it must stop before microphone preparation, stay silent throughout capture, processing and insertion, and never replay suppressed sounds. Check that disabling voice leaves only the existing microphone-on cue and that no outcome sounds are introduced. Turn on hover audio separately and verify cooldown; dragging and double-click recentering still work.


### Contextual Ivy reactions
Enable the Garden creatures for voice and, separately, idle or approach sound. Approach Ivy, click without dragging, and drag her; confirm surprise, wink and playful reaction respectively, with corresponding sounds and no unwanted recentering. Leave Windows without input for one and three minutes to see the sleepy reactions, then resume input for a welcome-back reaction; each fires at most once per idle episode. Test unavailable/hidden Ivy, an open Garden, reduced motion, high contrast, sound muted and dictation in progress: no sound should be queued and played after recording. Recheck moving and mixed-DPI screens, actual microphone capture and listening comfort on Windows.

### Ivy Actions (limited app-opening preview)
With fresh preferences, Actions and its Garden entry point start disabled. Enable the unlabeled creature (check its tooltip, screen-reader name, toggle state and keyboard operation), then speak "open Windows Settings" and "open Calculator" separately. Each requires explicit confirmation; choosing No, disabling the creature, Stop, closing Garden, or cancelling during transcription must prevent any not-yet-sent action. Unsupported or unrecognized compound requests must never partially execute. With confirmation, test the exact dark-mode request, including high contrast, denied registry access, Windows policy, and rollback; restore the prior preferences afterward. Confirm that Windows Settings is reported complete only if the expected Settings process is foreground; Calculator currently reports unverified. Test absent Groq key/network, unavailable app, rapid start/stop, microphone errors, and normal dictation and Command Mode after an Actions session. Actual audio capture, launch behavior, focus, and cancellation races require an interactive Windows machine. General arbitrary action is not provided by this limited preview.


### Spoken action confirmation
On real Windows, enable Actions, choose an installed Windows SAPI voice, and request a supported app. Hear the complete prompt before the five-second listening window; verify "yes", "yes do it" approve only that request and no, silence, ambiguity, timeout and network failure do not. Test muted/disconnected output, disabled microphone, background voices, a loudspeaker close to the mic, click fallback during playback and listening, Stop or closing Garden during every stage, and disabling Actions before approval. Verify the microphone has stopped before execution, no speech is queued after cancellation, and normal dictation still works with microphone preparation on and off. Whisper can hallucinate and this is not speaker identification; avoid testing with consequential actions. Verify SAPI default changes rather than assuming all Windows voice settings control it.


### One-switch Actions setup and desktop questions (interactive Windows)
- With fresh preferences, turn on the Actions creature. Check the disclosure, default-unchecked independent desktop capture and Google sharing choices, cancel, and each combination of choices. Neither legacy window-only permission may silently grant desktop consent. Saving Settings must preserve the new permissions.
- Supply Groq and Google keys, opt into both screen choices, and put non-sensitive test windows across monitors. Say “Hey Ivy”, then “check if ...”. Verify capture includes the desktop without window selection or per-question prompts, the Garden is not obscuring it, and Google receives the image and question. Windows may omit protected content; images are not redacted. Check output is an estimate, not an action.
- With either screen choice off, or the Google key absent, verify no capture/transmission. Disable Actions while capture, transmission, approval, recording, and wake startup are in progress; check that no later work starts, wake stops, and already-sent requests are not claimed to be recalled. Test lock/unlock and microphone permissions. Check failure restores Garden visibility and no screenshot is persisted to history.
- Test missing/invalid keys, empty or protected screens, multiple monitors including negative coordinates and mixed DPI, excessive image dimensions/size, network failure, and untrusted screen text. Test the shortcut stop during processing. Test wake recognition, false positives and playback/microphone behavior with physical devices. This is not speaker identification.

### Multi-step Actions and boundary controls
- Say “open settings then turn on dark mode”. Confirm the first step, say pause at the between-step prompt, then resume and separately approve the second step. Test stop, no, silence, ambiguous speech, timeout, and the Actions shortcut at every prompt. No later step should execute.
- Test a request with an unsupported second or third step; no prefix must execute. Check that an unverified Calculator or specific Settings page launch prevents later steps. Check light/dark registry preference readback with high contrast and policy restrictions; do not treat readback as proof that the display changed.
- Pause is offered only between completed verified steps, not during execution or network calls. Confirm that cancellation does not promise to undo already-sent operations.

### Foreground-window Actions (interactive Windows required)
- Focus a normal app, invoke Actions by wake and by shortcut, then say “minimize this window”, “maximize this window”, and (from a maximized window) “restore this window”. Deny each confirmation first; then approve. Verify only the original app changes and that Ivy reports verified only after its window state changes.
- Switch to a different app during confirmation, close/reopen or change the title of the original, invoke from Ivy/Garden or a terminal, and use windows without minimize/maximize buttons. No unintended window should change. Test multi-step requests containing window actions: none of the steps should run.
- Test cancellation, Windows lock, disabled Actions, minimized or inaccessible targets, hanging/blocked windows, multiple monitors, and the shortcut during confirmation. A request already sent to Windows cannot be undone by Stop. Validate speech recognition and confirmation on actual microphone/speaker hardware.

### Accessible app controls (interactive Windows required)
- With a normal test app in front, turn Actions on after the app-control disclosure. Say “click [exact accessible button name]”, “select [tab name]”, “check [checkbox name]”, and “uncheck [checkbox name]”. Confirm that no action occurs before approval, only one original control is touched, and a button press is reported as unverified. Check already-selected and already-checked cases.
- Test no match, duplicate names, disabled/hidden controls, controls from another process, invalid patterns, UIA providers that hang or throw, title or focus changes, process exit, consent revocation, stop and lock during observation/confirmation/execution. No action should begin after cancellation or timeout; a call already sent may still complete. Confirm that no UI text is sent externally and that the permission remains off for existing users until explicitly granted.
- Test apps with elevated, protected, custom-rendered, embedded or inaccessible controls, and voices close to speakers. Confirmation is not speaker identification; label matching is not a guarantee about the consequence of a button. Do not use real transactions or private data during testing.

### Experimental visual proposal and UIA text (interactive Windows and live Google required)
- In a disposable test app, focus a uniquely named writable edit control and say “type Hello world into Search”. Verify the exact proposed text is spoken and approved before replacement, no Enter is sent, the original content is replaced, and only a matching readback is marked verified. Test duplicate names, read-only and password fields, terminals, focus changes, provider timeouts, spoken ambiguity, cancellation and enabling/disabling Actions.
- Enable the separate visual creature setup consent alongside desktop capture and Google sharing; add a Google key. From a disposable app, say “help me ...”. Verify the whole desktop is sent, each Google click is shown with a marked preview, and confirmation is required. Test unknown, blocked, multiple and malformed function calls; none may execute. Ensure screenshots are not saved locally and API credentials do not appear in logs.
- Check multi-monitor negative coordinates, screen DPI changes, obscuring windows, a point outside the original app, elevated windows, foreground/title/process changes, moving/blinking desktop content, lock, timeout and permission revocation. No click should occur on a changed desktop; a click already sent cannot be recalled. Confirm that the result is reported unverified. This strict screenshot match can reject harmless animation; it is not evidence that a target is safe.

### Accidental wake and voice stop (interactive audio required)
- With another person talking continuously nearby, wake Actions accidentally. Confirm Actions recording stops after 20 seconds without sending its recording to Groq, and wake listening pauses for one minute. Silence with no speech stops after 10 seconds. After the cooldown, verify wake resumes only if still enabled and Windows is unlocked. Dictation retains its normal two-minute behavior and chunking.
- During recording say “Ivy stop” and “cancel Ivy”; verify cancellation discards audio and executes no action. Say “Ivy done” or “Ivy finish” at the end of an allowed request; only a transcript with a matching suffix may proceed, with normal confirmation. Say “Ivy go quiet” while wake listening is idle and during recording; verify cancellation when recording and that wake stays disabled across restart until Actions setup is re-enabled. Check microphone-keep-ready separately.
- Test “Ivy stop” during transcription and Google network waits using the Windows default microphone. During confirmation and between-step prompts, say “no” or “stop” after the prompt. Test denied microphone permissions, no English recognizer, audio-device contention, removal, background voices, loudspeaker echo, cancellation races and stale recognition callbacks. These controls are not speaker identification; recognition or microphone startup may fail, and Stop/shortcut remains the fallback. Verify no new operation starts after stop and that already-sent requests are never claimed to be undone.
- Test up to five visual proposals with consent and a fake or test provider. Each click needs separate confirmation; continue only with explicit approval even if screenshot is unchanged; stop on denied/unclear approval, unsupported/blocked suggestion, lost permission, target/focus changes, and step limit. Continue/pause/stop should work between steps. A changed screenshot must not be called verified task completion.

### Expanded visual input (interactive Windows and live Google required)
- Re-enable Actions and explicitly allow visual input. In a disposable app ask for left, double, right and middle click, scroll in all directions and drag between two points. Check marked preview, exact spoken confirmation, same-window point/focus checks, cancellation, partial input and pointer/button release. Test mixed DPI, multiple monitors, moving windows and overlays.
- Ask the model to type text contained in the spoken task into a focused edit. Confirm the exact text is spoken for approval, passwords and unknown focus are refused, no implicit Enter is sent, and only an explicitly spoken “press enter” allows Enter. Test invented text, hidden clicks, arbitrary proposed shortcuts, unrecognized key names and malformed chords, disabled consent and microphone cancellation. Verify the UI may have partially changed if input was interrupted.
- Test stale screenshots, provider timeouts, blocking UI Automation, model safety refusals, prompt injection, changed titles/processes, focus moving during typing or dragging, keyboard elevation and system UI. Verify no security or outcome guarantees are inferred from an altered screenshot. Use no real transactions or sensitive information.

### Combined screen and accessibility checks
- With desktop capture consent enabled, test each exact accessible button, checkbox, tab and text replacement: the local screenshot must show a marked rectangle around the same control, and cancelling must not act. Disable capture consent and confirm the action is refused without taking a screenshot. Check that local previews are not sent to Google.
- For every visual pointer, drag, scroll, type, key and shortcut action, test a supported accessible target. Before and after approval change the UIA runtime identity, bounds, focus, drag endpoint, foreground window, permission and a substantial part of the target region independently; Ivy must stop before sending new input. Test password, disabled, offscreen, cross-process and unavailable UIA controls, and a UIA provider that hangs.
- Test mixed-DPI, multi-monitor, animated desktops, browser canvas, generic controls and screen-reader providers that expose incomplete or inaccurate bounds/identities. A matching UIA identity is not a semantic verification; inspect the app and keep completion unverified. Never assume inaccessible apps have visual-only fallback.

### AI action routing and roadmap
- With disposable apps and current consent, speak varied requests without fixed phrases: a single window operation, an exact accessible button or field, a screen question, and a multi-step task. Confirm Groq receives only the request text for planning; Google gets a screenshot only with the separate visual/screen sharing opt-ins.
- Verify direct control and window results, spoken approval, cancellation, and safe visual fallback for an unavailable direct control. An AI roadmap is tentative and non-executable; confirm that each later step is independently proposed from a fresh screenshot, revalidated and approved. Multi-window work and arbitrary app launches are not yet supported.
- Feed malformed, oversized, unknown, shell/path, injected, compound-as-single, invented text and invented-label model outputs to the planner. They must not execute. Test network timeout, revocation while planning, stop during planning, accidental wake, no Google permission/key and changing targets. Live Groq/Google contracts and physical interactions require manual tests.

### Voice reply timing (physical microphone and speakers required)
- Request an action. Verify the prompt says to answer after the chime, the microphone is open before the chime, Garden visibly says listening after it, and saying yes or no immediately after the chime is captured without losing the first word. Check a slower reply and a pause before speaking; after speech and about one second of quiet Garden must change to checking. No mic-off/outcome tone should play.
- Repeat for continue, pause, resume and stop between steps. Test no speech, very short speech, long or continuous noise, muted input, muted output, failed audio device, chime failure, speech transcription failure, manual approval and Stop during setup/capture/transcription. Incomplete, cancelled or ambiguous replies must not approve. Check that cue/prompt playback is not sent as reply, and that background voices can still be misrecognized; use disposable targets.

### Shortcut and target-animation checks
- In disposable apps try Ctrl+Shift+S, Alt+F4, Windows-key chords, F1 through F24, navigation keys, keyboard-layout punctuation, numpad, and raw virtual-key aliases. Verify exact spoken approval, key-down order, reverse release including partial failures, explicit Enter, cancellation, and reserved/elevated OS cases. A proposal may still be rejected if the model names an unrecognized key; native Windows can ignore secure or reserved combinations.
- With changing clocks, unrelated animation, blinking carets and minor changes near the target, verify the preview and action remain usable. Move or replace the target or cover it with a substantial overlay and verify rejection. Test animation inside the target patch, same-identity canvas redraws, negative-monitor coordinates, mixed DPI and resizing: patch comparison is a heuristic and cannot ensure semantic safety. Unchanged screens between copy or key actions must not be treated as a verified outcome or cause an automatic stop.

### Groq 429 fallbacks for Actions
- Stub a 429 from Whisper turbo for both an Actions request and a spoken approval. Verify one retry with Whisper large v3 using the same audio, language and hints; if both fail, stop without executing. A caller cancellation must not start the backup. Check latency and privacy implications of resending audio.
- Stub 429 from Actions planner 20B then 120B and confirm it tries Qwen once with the same request. Test success at each stage, all 429, 401, malformed output, cancellation, and shared account rate limits. Confirm planning failures never execute an action. Command Mode is a separate path and is not changed. Live account quota and model availability require an authorized interactive test; never log credentials or audio.

### Taskbar app icons (interactive Windows required)
- Pin VS Code and another app, hide taskbar text labels, return to the desktop, then use wake or the Actions shortcut and ask “open VS Code”. Also try from the Garden Actions button and with another app foreground. Confirm the marked local preview and spoken app name, approve, and verify the taskbar item was clicked and VS Code is not hidden behind an activated Garden. Check an already-running app may switch or minimize; outcome is not claimed verified.
- Test accessible names, abbreviations, misleading/duplicate matches, multiple displays, taskbar on all screen edges, auto-hide, moving icons and overlapping windows. Name matching should refuse ambiguous matches; with explicit Google visual consent, an unlabeled/ambiguous icon may instead be proposed visually and requires its own confirmation and a stable accessible taskbar button. Verify the proposed coordinates, refusal of non-taskbar and covered buttons, cancellation/permission revocation at each stage, and no click if the target moves. A picture or UIA identity is not proof of correct app identity. Test Google API and real hardware independently; CI cannot establish live performance.

### Decisions routing and advisory visual checks
- With Google sharing and the separate request-routing consent enabled and a key, test yes/no screen questions, commands, multi-step requests, uncertainty, malformed replies, quota errors, timeouts and Stop during routing. Only a high-confidence screen question bypasses Groq planning; others fall back. Without either consent no routing text goes to Google. Transcription still uses Groq.
- With visual assistance consent, exercise icon checks and each visual proposal: confident negative stops the current step; uncertainty, error or timeout is disclosed before approval. Revoke consent or Stop while waiting. A decision never grants approval or bypasses Windows checks. Check post-taskbar visibility estimates are described as uncertain and never as verified. Inspect actual Google requests, latency and quota with a real account; automated tests cannot verify model behavior.

### Decisions taskbar candidate selection
- Re-enable Actions and opt into Google routing, capture, Google desktop sharing, visual input and taskbar-name sharing. A valid Google key is required. With a named icon-only taskbar button, ask to open the app; inspect the marked preview, approve by voice and check the result. Compare with all combinations of revoked consents. A normal request, visible taskbar names/positions and the entire screenshot are sent to Google; no speculative candidate data should be sent before consent.
- Exercise duplicate/ambiguous names, unsupported or missing icon, more than 40 eligible buttons, app already open, multiple monitors, occlusion, taskbar movement and screenshot changes. A low-confidence, malformed or unavailable Decisions reply falls back to the existing planner; decline/Stop after preview must not trigger a different action. Verify identity and permission changes prevent the click and an uncertain post-click result is not reported as verified. Test physical Windows, real voice and live Google API; CI cannot validate these.

### Experimental Decisions-only planning
- Turn Actions off and on and select Decisions-only planning together with desktop capture, Google sharing and request routing. Check setup refuses missing required permissions. For taskbar candidates also grant visual input and taskbar-name sharing. Existing installations remain in their previous mode until explicitly changed.
- Use a yes/no screen question and a named taskbar app. With Decisions-only enabled, unsupported, ambiguous, provider-error, timeout and no-candidate requests should stop without a Groq planning call or Google generative visual proposal. Verify this with a controlled HTTP recorder and the live service; automated policy tests are not an end-to-end network audit. Cancel or revoke while waiting and check no new input occurs.
- Confirm request and approval audio still go to Groq for transcription, including retry on rate limits. Strict mode is limited, not local-only and not full cross-app automation. Turning off strict mode restores the existing generative planner. Test UI, microphone, live services and taskbar actions on physical Windows.

### Decisions-selected accessible controls
- Re-enable Actions, opt into Google routing, desktop capture/sharing and the separately disclosed control-name sharing permission. Focus an eligible app and request one named button press, tab selection, checkbox check or uncheck. In Decisions-only mode, confirm the marked preview and answer by voice. Also exercise a request that the user declines and a task with compound actions, typing or Enter; it must not select and execute a partial action.
- Confirm that names, operations, positions and an entire desktop screenshot are sent to Google only with all necessary consent. Check duplicate names, more than 40 options, empty/inaccessible controls, untrusted labels, selected control replacement, movement, focus change, screenshot changes, timeouts, Stop and permission revocation. The result of invoking a button is unverified. A screenshot or UIA name does not prove correct target identity. CI does not test live Google, voice or physical Windows inputs.

### Decisions-selected window actions
- Enable desktop capture, Google sharing and request routing with a valid Google key, then focus an eligible app and ask to minimize, maximize or restore it. In Decisions-only mode check the marked window preview, spoken confirmation, Windows state and outcome message. Only operations Windows reports as available are candidates; minimized, elevated, secure or ineligible windows may be unavailable.
- Check compound/ambiguous requests, incorrect/missing Decisions responses, unavailable service, screen/window movement, different foreground app, revoked permissions and Stop before and after approval. No input should be sent for an unapproved or changed target; never repeat an uncertain action automatically. The screenshot is shared with Google and may show other monitors. Test real UIA, speech and Google independently of CI.

### Decisions-selected text replacement
- Re-enable Actions with Decisions-only mode, Google routing, capture/sharing and control-name sharing. Focus an eligible non-terminal app with a named writable field. Ask Ivy to put a short phrase in that field. Verify the preview and spoken proposal clearly say the whole field will be replaced and identify the exact text. Approve by voice; verify the resulting value and that Enter was not sent. Do not test with secrets: text may be spoken aloud and sent to Google and Groq.
- Test refusal, silence, missing Google permissions, password/read-only fields, duplicate labels, multiple fields, unfamiliar punctuation, long text, repeated words, multiple spaces, punctuation, requests longer than 200 characters, compound instructions, explicit Enter, terminals, changed focus/window/field/desktop, revoked permissions and Stop. Uncertain or unsupported requests should stop in Decisions-only mode, but model selection can be wrong: review the exact proposal and verify the incorrect or incomplete proposal is rejected by voice. Check exactly what text would be replaced and that no implicit submission occurs. Live Google and physical Windows tests are required; CI uses simulated replies.

### Decisions-selected spoken key or chord
- With Google routing, capture/sharing, visual input and a Google key enabled, focus an eligible app and ask for an explicit key or chord (for example, “press control plus shift plus F12”). Inspect the focused-control preview and listen to the exact keys. Approve by voice, then check the app; Ivy must describe the outcome as unverified. Enter must only be sent when explicitly spoken and requested. This path is single-step and does not infer shortcuts such as a save command from an app goal.
- Exercise Escape, F keys, modifier chords, VK-form keys, unsupported/ambiguous wording, requests with multiple actions, password fields, terminals, inaccessible focused controls, background speech, refusal, Stop, revoked permissions, changed focus/window, animation, multi-monitor, Google timeout and cancellation. A changed identity or substantial target change must stop the action; test modest animation separately. Verify real keyboard behavior, key-up cleanup and voice interaction on physical Windows; mocked CI does not establish live API or input behavior.

### Duplicate controls and affirmative words (experimental Actions)
- In a disposable app, create two visible same-named buttons at distinct positions. Request the intended one with a spatial description, inspect the marked preview, and approve by voice. Verify Ivy either chooses the intended runtime identity or refuses; an ambiguous request must never press the other button.
- After the preview, replace/move the target or switch foreground apps before approval; verify no new input is sent. Test repeated runtime IDs and inaccessible/password controls only in a disposable test app.
- Try a button named Yes or Confirm and a text request containing those words. Confirm the exact target/text is visible, the words are spelled in the spoken prompt, and no action happens until an explicit response after the chime. Try silence, no, nearby speech and speaker echo; stop testing if anything is approved unexpectedly.

### Visual cross-app continuation (experimental)
- In disposable, non-sensitive test apps, enable the separately disclosed cross-app option along with generative planning, capture, sharing and visual input. Ask for a task whose first app opens a second foreground app. Approve each proposed step by voice, and verify the new app name and marked preview before approval.
- Repeat with cross-app permission disabled or revoked, with the user switching to another app during a prompt, and with a protected/elevated window. Verify no input reaches a different app without a new preview and approval. Turn off Actions and verify the opt-in is cleared.
- Test slow app startup, stop during observation, pause/resume, topology changes and network failures. A foreground transition is not proof that the earlier step succeeded; inspect each outcome yourself. Screenshots can contain private data.

### Actions planner and Garden target regression

On Windows, configure a Groq key and explicitly choose either generative planning or
Google routing (desktop capture, Google sharing, routing consent and a Google key).
Existing installations without a planning path should show an actionable setup message
instead of starting a recording. Setup must not silently select sharing permissions.
With an eligible external app focused, open Garden and use Speak an action to request
"minimize the window"; check the preview and approve by voice. The original app, not
Garden, should minimize. Switch to another app before requesting and check that the
new foreground app is targeted; an ineligible foreground must not reuse the older app.
Lock/unlock must clear the remembered target. Also test the Actions shortcut and wake.
For "open VS Code", pin or expose its taskbar button and grant the necessary capture,
visual and (for Decisions) taskbar-name permissions. Check the preview and approve;
the taskbar selection can switch to or minimize an already running app. Exercise a
missing key, routing timeout, denied permission and a changed target: none should
silently produce an input or retry an action that might already have been sent.
These require real Windows, microphone, provider keys and interactive testing.

### Compound routing and hybrid window preview

With appropriate separate planning and visual consents, try “open VS Code then open
settings”: Ivy must not silently choose just the taskbar app or a single-step answer.
A detected sequence with no usable language plan may enter visual assistance; each
input still needs approval. Without generative/visual consent, it must stop rather
than downgrade the request. Compound detection is heuristic, so also check other
phrasings manually. In generative mode, request a window minimize: it must show a
marked local screenshot, observe UIA identity, and refuse if capture permission,
window identity, foreground, desktop or approval changes before input. Test with
real Windows and provider credentials; unit tests do not simulate live input.

### Installed apps, desktop surfaces and native visual fallback

On real Windows, with Actions and appropriate planner/capture permissions, ask to open
an installed but unpinned app. Verify the local Windows app name and approval, that a
unique app opens, and that ambiguous or unavailable names do not open an arbitrary
item. Test packaged and ordinary desktop apps, cancellation and a slow launch. With
consented visual and cross-app actions, test desktop icons, Start and taskbars on each
monitor; review every proposed target. Exercise move, triple-click, drag, overlays,
negative monitor coordinates and mixed DPI. For a custom-drawn control with no usable
UIA identity, verify the weaker native hit-test warning and check that a moved or
covered target is not clicked. Test typing separately: it still needs a suitable
focused accessibility element. Check Stop between steps and during a slow provider.
Unit/CI tests do not prove these physical Windows interactions work.

### Actions local streaming speech and latency

In Actions setup, select local Windows speech. Install an English Windows SAPI
recognizer with dictation grammar; Ivy reports failure rather than silently uploading
audio if it is unavailable. On a real microphone, try short and long requests,
multiple phrases, spoken approvals/declines, pause/resume, background speech, stop,
and silence. Verify the chime is excluded and speech after it is not clipped. Compare
recognition with reference transcripts and the previous Groq option, including accents
and noise. Groq speech remains selectable; ordinary dictation is unchanged. A Groq key
is still needed when using generative planning.

With desktop capture allowed, Actions starts a local screenshot/window/UIA preparation
while recording and attempts another observation after recording. These are speculative:
no prepared image is uploaded or used to authorize input; each action still rechecks
its current target. A slow UIA provider can occupy the preparation lane. In a cross-app
visual task, verify foreground-change events, delayed launches, cancellation, shell
transitions, and the bounded fallback when no event arrives.

The Garden Actions page has a Timing button showing in-memory p50/p95/p99 and sample
counts. These samples contain timing values only and reset on exit. Task end-to-end
includes human speaking and approval time; dispatch is the start of a dispatch attempt,
not proof Windows accepted input. Measure representative low/mid/high PCs and networks,
record Windows version, DPI, microphone, model/provider, mode, workload and sample size,
and separately time human and provider delays. Compare against PRD section 9 targets;
small samples and CI runners are not representative. No real-device benchmark has yet
been performed or target validated.

### Actions text and explicit Enter

On a real Windows desktop, with an ordinary writable multiline UIA field and the
required Decisions, typing, visual-input and capture permissions, test text with
embedded tabs and line breaks (where the recognizer supplies them). Check the
actual field contents, including whitespace. UIA ValuePattern replaces the whole
plain-text value; it does not preserve rich-text styling, insert at the caret, or
promise that the destination retains line breaks or tabs. Avoid testing with a
terminal, password field, or consequential form.

For `type hello into the <field> then press Enter`, verify that Ivy offers two
separate approvals and only offers the second after the value is verified and the
same field is focused. Refuse either approval, change focus or the field value,
revoke permissions, or cancel between steps: Enter must not be sent. Check both
success and refusal with an instrumented test app. A sent key's effect is not
verified; no retry is automatic. Also test quoted or negated requests and requests
without an explicit Enter: they must not send Enter. These require real-device
verification; CI alone does not prove UIA provider behavior.
