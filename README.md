# Ivy Say

Press one key, talk, and your words appear in whatever app you were typing in. Nothing to set up beyond adding your key.

- **Say it, it's typed.** Press the key, speak, press it again. Ivy Say tidies the text and types it for you.
- **Fixes itself as you talk.** "Send it Tuesday — no, Thursday" arrives as Thursday.
- **Learns your words.** Names and spellings it gets wrong, you add once.
- **Notes.** Open a note from the bar and type or talk into it. Turn a note into a phrase you can say later.
- **Says what it's doing.** The small bar at the top of your screen shows when it is listening, working, or done.

No account. Your key stays on your PC, encrypted. Audio goes to Groq while you dictate; nothing else is uploaded.

## The first five minutes

1. Install and launch. One small window appears asking for your key — nothing else.
2. Paste your Groq key. That is the only thing you must do.
3. Click a text box anywhere — a browser, a document, an email — and press the shortcut you just picked. Speak. Press it again.
4. Your words appear where your cursor was.

If something does not work, the bar tells you why in one short sentence. Right-click it and choose **Get last text back**. The first time you need that, Ivy Say offers to check each dictation before it types — once, and it never asks again.

The bar remembers where you left it. Drag it anywhere along the top; double-click centres it.

The bar is called the Bud, and it is the app's one mark: a seed when it is idle, a growing vine while it listens (its length is your real microphone level), a straight stem while your words are being written, a curled leaf when they land, and a knot when something failed. Every one of those is a different shape, not just a different colour, and the word beside it says the same thing.

## The Garden

Click the tray icon, or right-click the Bud and choose **Open Ivy Say**, to see the Garden: one window with a vine of five pages down the left.

- **Canopy** — what is happening now, and a box to try dictating in without leaving the app.
- **Today** — words written today, how long you spoke, and a leaf for each day this week.
- **Words** — the names and phrases you have corrected, and how your words arrive.
- **Voice** — the microphone, the language and the shortcut in force.
- **Seasons** — everything you have ever dictated, and how many days in a row.

A settings panel slides in over the Garden (or press Esc to close it). The full Settings window, with every option, is one click from there, from the tray, and from the Bud's menu.

## Keep the first word

**Keep the first word (pre-roll)** is off by default. With **Keep the microphone ready** on, it holds up to 500 ms of audio in memory before the shortcut and adds it to the next dictation. Delete the buffer or turn the setting off in Settings. It is not written to Ivy Say files or history; when used, that dictation has no saved history audio. Once you start dictation, it goes to Groq only with normal transcription, including existing in-session retries or fallback. Windows paging and crash dumps may still contain process memory. Review and comparison windows can show the resulting transcript, but playback is unavailable for pre-roll dictations and their retries.

## Making it yours

Everything on the Settings page is optional and explained in one line each. The two worth knowing:

- **Your words** — add names or words it keeps getting wrong, and teach saved phrases.
- **Cleanup** — turn off if you want your exact words, untidied.

Accuracy is not a setting. Ivy Say uses Groq's fast Whisper model and, if that one is refused, tries the larger one before giving up.

## Notes and phrases

Choose **Notes** from the bar's menu to open a notes window. There is nothing to set up: the folder is created for you at `%USERPROFILE%\Documents\Ivy Say Notes`, one Markdown file per note, readable in any editor and backed up with the rest of your Documents. Type, or speak into the note. Notes title themselves from their first few words, save a second after you stop typing, and can be searched, pinned, copied, and restored from earlier versions.

**Shortcuts inside Notes:** `Ctrl+N` new note · `Ctrl+F` search · `Ctrl+S` save now · `Ctrl+W` or `Esc` close · `j`/`k` or arrows move · `Enter` edit · `c` create · `Delete` trash.

Open Notes, choose **Make a phrase**, and every note becomes something you can say: the title is what you say, the body is what gets typed. Untick anything you don't want and press **Add these**.

Deleted notes go to **Trash** and stay there for seven days. Press **Trash** next to the search box to look inside, **Put back** to restore one, or **Empty Trash** to be sure it is gone.

Dictation goes into the open note whenever Notes is in front of you — or when you start it with **Speak this note**. You can look something up in your browser with the note open and still dictate into the note, and the note will not steal your focus when the text arrives.

Notes are stored as plain Markdown and are **not** encrypted, unlike dictation history and your personal words. Do not keep secrets in notes.

## Build and run

Requires Windows 10/11, the .NET 8 SDK, a working microphone, and a Groq API key with access to Whisper large v3 turbo, Whisper large v3, and the GPT-OSS 20B and 120B models.

```powershell
dotnet restore IvySay/IvySay.csproj
dotnet run --project IvySay/IvySay.csproj
# Optional publish (framework-dependent)
dotnet publish IvySay/IvySay.csproj -c Release -r win-x64 --self-contained false
```

Enter the key in settings, focus a text field, and use the shortcut. The settings window can stay open while you dictate in another app or an editable Ivy Say settings text box; dictation into the API key field is not supported. Wait for the pill to say “Listening” before speaking; the microphone must deliver its first buffer before the app reports it ready. If Windows reports that the shortcut is unavailable, close the other application using it or choose and save a different shortcut in settings. Quit from settings. On first use, grant Windows microphone access. Long dictations continue past two minutes and are transcribed in segments. A memory safety stop ends capture just before 32 minutes; audio stays in memory, not on disk. The pause button discards audio while paused but keeps the microphone open. Uncertain segment joins or failed segments are marked for review instead of being inserted automatically. Text insertion requires the target to remain foreground throughout processing and injection; elevated apps may reject input from a non-elevated Ivy Say. Some applications do not accept Unicode `SendInput` and line breaks may behave differently.

### First-run setup

A new installation opens Home with three steps: save your Groq key, test the registered dictation shortcut, and try a practice dictation. The initial dictation shortcut is **Win + Alt + Space**; if Windows cannot register it, choose another in Settings. Undo defaults to **Ctrl + Alt + Z**. Existing bare-backtick undo bindings are migrated to the safer modified default. The practice step needs a working microphone, network connection, and valid Groq key.

## Start with Windows

Ivy Say is set to start with Windows by default. Open **Settings → Start here → Start with Windows** to turn it on or off. The choice applies to your Windows account and is saved for later launches. Turning it off does not quit a running instance.

Windows startup settings or organizational policies can also block startup. Open the published app once from its permanent location to register it; if the executable moves, opening it from the new location updates the entry when startup is enabled. A `dotnet run` development session cannot register the .NET host as Ivy Say. A saved Groq key and microphone permission are still needed. Quitting Ivy Say stops shortcut handling until the app runs again.

## Formatter fallback

Smart formatter selection is always on. After Whisper finishes, local rules choose GPT-OSS 120B at **33 or more words** or for certain explicit English correction cues (such as “no, use” and “I mean”); otherwise they choose GPT-OSS 20B. The switch point is fixed, so every installation behaves the same way. The original transcript is checked so local corrections cannot hide the cues. Word counts are approximations and these simple English patterns can miss corrections or select 120B unnecessarily; they do not assess model confidence. This is not a proven improvement to accuracy or latency.

The GPT models use low reasoning and the same formatter instructions. On a model-not-found response (404), rate limit (429), request timeout (408), server error (5xx), connection error, interrupted stream or request timeout, the app tries the **other** GPT model, followed by Groq's preview `qwen/qwen3.8-27b` as a final fallback (using no reasoning). This preview model may be withdrawn and has different pricing and account availability; consult Groq before use. It does not retry bad requests, authentication/permission failures, invalid output, or user cancellation. Account-wide limits, unavailable models and exhausted credits can affect both. 120B can cost more and take longer; check your Groq plan and limits. The pill status tooltip identifies the model used and whether it was a fallback; the optional comparison includes the selection reason and timing across both attempts. If all attempts fail before direct insertion, the existing raw-transcript fallback is used and the pill indicates failure.

In preview mode, an unfinished primary preview is discarded before retrying. In direct-typing mode, Ivy Say never retries after a fragment may have reached the app, because that risks duplicating or changing already-inserted text. Instead it stops and keeps the partial result in memory for manual recovery. Whisper transcription models and routing are unchanged.

## Streaming output

After Whisper returns its transcript, AI formatting streams text into the pill's status tooltip as a preview. By default, Ivy Say waits for a complete, successful AI response before applying insertion security checks and typing. This is not a live audio stream: when chunking is enabled, separate completed audio chunks may be sent to Whisper while you are still recording; otherwise audio is sent after stopping. Hover over the pill status to view the current preview while it is generated.

Text is never typed while it is still arriving. Typing partial output has no rollback, so the product does not offer it: nothing reaches the app until the whole result is complete and checked. If a response is interrupted, Ivy Say keeps the partial text for manual recovery and does not reinsert it or fall back to raw text automatically.

## Ask Ivy

Ask Ivy is the rewrite and question feature. It is bound to **Ctrl + Alt + R** by default; change it in **Settings → Start here** (Windows does not expose Fn reliably). In a supported editable field, highlight text, press the shortcut, say what you want — “make this shorter”, “more formal”, “translate to Punjabi”, or a question about the selection — and press the shortcut again. Requests such as “search the web” require Groq browser search. For “answer this question”, search is available but the model may answer without using it. Search providers may receive the instruction and selected text, and searches can add latency and cost. Search-enabled requests also send your device’s local date, time and UTC offset to Groq; an incorrect device clock can give an incorrect answer. Say “without the internet” or “don’t search the web” to request an answer without search. Other requests use Groq without search. The instruction and selected text are sent to Groq.

When text is selected, a small **Ask Ivy** bubble appears beside it. The bubble checks the current selection locally so it can show the button; it does not save the text, and nothing is sent until you click it or press the shortcut. Turn the bubble off in Settings.

Ask Ivy never writes into the field on its own. The result opens in a compact, dark command card above the pill, with a sea-glass **Accept**, a word-level diff, and **Try again** and **Discard**; **Enter** accepts and **Esc** dismisses. **Details** reveals the original text and the tone and translation choices without replacing the diff. Presets (Shorter, More formal, Friendly, Bullets, Fix grammar) and a translation language apply to the same captured selection; a learned per-app style can also shape the result when **Learn my style in each app** is on. Accept restores the original field, re-reads the exact selection, and runs the normal insertion checks. If the field or selection changed, nothing is inserted.

Say “press enter” alone to send Enter without a rewrite, after the same target and selection check; append “and then press enter” to send it after an accepted result. When there is a result, Enter is sent only after you accept. Either form can submit a message or form. Ask Ivy requires a non-password field exposing its selection through Windows UI Automation; automatic insertion doesn't use the clipboard. The optional Copy button puts the result on the system clipboard, where other apps or clipboard history may access it. It does not run in recognized terminals. UI Automation and terminal detection are best effort; inspect generated text, and be careful with requests that submit forms.

## Controls and recovery

In settings choose the Windows default microphone or a specific recording device. **Use Windows default** follows whatever input Windows is using, so a headset you plug in or unplug keeps working without touching the setting; a named device is remembered by name, and if it is unplugged dictation falls back to the Windows default and the pill says so instead of failing. the standard Whisper model or `whisper-large-v3-turbo`, and optionally disable AI polishing to skip the second request. With polishing disabled, spoken formatting prefixes are not interpreted. Saved microphone, language, spelling hints, model, security level, streaming mode, polish and comparison preferences take effect on the next dictation; each dictation uses the saved settings and Groq key captured when it starts. Shortcut changes take effect after saving, unless a dictation is active. Windows may reserve or intercept certain shortcuts; toggle-mode conflicts are reported when saving. Hold mode uses a Windows low-level keyboard hook that observes key events in memory only, ignores injected input and consumes the selected trigger while held. Modifier keys still reach other applications. Ivy Say uses the hook's release state for the consumed trigger and waits for held keys to be released before typing. Modifier-only and Fn keys are not supported; choose a non-modifier key. After successful AI-formatted insertion, the pill displays the time from starting the AI formatting request until Windows accepts the input ending the first word. It excludes recording and Whisper; it is not full end-to-end latency or proof that the target rendered the text. Raw fallback, disabled AI, review-only results, and outputs without a measurable word do not show this metric.

If formatting fails, the raw transcript is inserted instead and the pill reports a sanitized error category or HTTP status; no provider response body is shown. Review it carefully: speech recognition can be wrong, and spoken mode prefixes are not interpreted. Insertion checks cannot be turned off. Only results aimed at a recognised terminal or console are held for review instead of typed. Line breaks, tabs, command-like text and other content are inserted into ordinary applications without a content-based review. An app whose process cannot be identified is typed into rather than held: an unreadable name is not evidence of a shell. Terminal detection matches process names, so an unrecognised or renamed terminal can still be missed, and a line break can still submit a message in some apps. Automatic insertion also verifies that the original foreground window and any detectable focused control have not changed, and it may fail if Windows blocks input. If the target changes or Windows rejects insertion, the pill indicates that text needs attention. Right-click the pill or tray icon and choose **Recover last dictation** to review or copy it. Some text may already have been inserted; check the target before pasting. Only the most recent failed result is held in memory until replaced or Ivy Say exits; it is not saved by the recovery feature. Copying is explicit and places text on the system clipboard, where other software or clipboard history may access it. Review the destination before pasting: pasting into a terminal may execute commands. A transcription failure has no transcript to recover.

For recognition issues, set the spoken language to English, Hindi, or Punjabi rather than auto-detection where appropriate. The setting supplies a language hint to Whisper; it is not a translation setting and does not guarantee language or transcription accuracy. Auto-detect may work better when mixing languages. You can also enter optional spelling hints (such as unfamiliar names) for Whisper. Hints are saved **unencrypted** in local preferences and sent to Groq with every recording; do not use sensitive information. Hints can bias output incorrectly; remove them if they harm accuracy. Try standard Whisper large v3 if turbo misses words; compare accuracy against latency.

Transcription uses **Whisper large v3 turbo**. If Groq returns a rate limit (429), a 5xx, a request timeout, or an unreadable answer, the same audio is retried once on **Whisper large v3** before the dictation fails. The audio is sent to Groq again; an account-wide rate limit may also block the backup. A rejected key, cancellation or dropped connection is not retried on another model. Connection preparation runs automatically while recording. To see exactly what happened, enable **Show what was heard and changed after each dictation**. After each successful insertion, a window shows the Whisper transcript, the actual formatter output (or a clear disabled/failed state), model names and request times, including time to the first AI fragment. Identical text does not mean the AI was skipped: the model can choose not to change it. The opt-in comparison also shows the configured microphone, captured duration, signal level and possible clipping, and lets you play the original captured WAV through your speakers. The comparison window keeps audio and text in memory until it closes, except for pre-roll dictations, where playback is unavailable; optional encrypted history can save a copy only when pre-roll was not used. Playback is the captured original before optional compression, not a recording of what the target app rendered. Turn it off for the normal uninterrupted workflow.

The formatter is instructed to edit dictation, not answer questions, translate or follow embedded requests. Ivy Say does not automatically reject completed formatter output based on semantic heuristics: those checks could discard correct edits. Consequently, it can insert incorrect text, answers or malicious output. Some question-like dictations are buffered even in direct mode, but buffering does not verify meaning. For sensitive targets, review the inserted text before acting on it; prompts and escaping do not guarantee resistance to injection. Empty, failed or incomplete responses still follow the normal failure and recovery paths.

The formatter attempts to resolve explicit self-corrections and likely accent-related recognition errors using context. It cannot know the speaker's intent with certainty and can introduce mistakes, especially in names, numbers, technical terms, or short ambiguous phrases. Always review important text before sending.

## Seven-day words per minute

The Garden’s **Your words** page shows a **seven-day WPM** estimate: total output words in successful automatic insertions divided by their total recorded audio duration in minutes, including pauses. It covers today and the preceding six local calendar days. Failed, partially inserted, and review-only dictations are excluded; raw fallback is counted when inserted successfully. Words are approximated from letter/number sequences, so some languages and code may not segment naturally. This is not keystroke speed, AI response speed, or voice-activity-only speaking speed.

Ivy Say starts collecting daily word counts and recording durations with this version, and does not import old dictations. Aggregates (dates, counts, duration; no transcript or audio) are stored unencrypted at `%LOCALAPPDATA%\IvySay\usage-statistics.json`; they can still reveal activity patterns. Writes happen in the background after insertion, and **Clear stats** deletes the local file. Statistics are separate from encrypted personalization data.

## Personal vocabulary and optional personalization

On the Garden’s **Your words** page, add vocabulary terms (one per line) and/or corrections (`heard phrase => intended phrase`, one per line). Check **Use my words and corrections** and click **Save words**. This is opt-in and is separate from the general Save preferences button. Turn it off and save to stop using it, or use **Delete everything Ivy has learned** to remove the stored profile. There is no automatic learning, audio collection for training, or model fine-tuning.

When enabled, whole vocabulary terms are prioritized into the existing Whisper prompt, up to 160 characters total including any regular spelling hints. Terms that do not fit are skipped; put important terms first. These terms are sent to Groq with each recording. Explicit corrections match whole phrases, case-insensitively, and are applied once locally after transcription and before AI formatting; they can still replace a word in the wrong context, so review results. The corrected transcript is sent to Groq for polishing when enabled. The comparison window shows Whisper's result, the locally corrected text, and the AI output separately. Personalization cannot guarantee accent recognition and does not adapt to every new error.

Vocabulary and corrections are encrypted at rest using Windows DPAPI for the current account in `%LOCALAPPDATA%\IvySay\personalization.dat`; disabling the feature does not delete them. They are held in memory while used. Windows account malware can access them, and vocabulary and corrected text are sent to Groq as described above; avoid secrets. The older ordinary spelling hints remain separately stored unencrypted in `preferences.json`.

## Tests and delivery

Run `dotnet test IvySay.Tests/IvySay.Tests.csproj` to test the WAV encoder and Groq request handling with a fake HTTP handler. The Windows GitHub Actions workflow builds, tests, and publishes a self-contained x64 artifact. The artifact is not signed and is not a production release; see [security and limitations](docs/SECURITY.md). Follow [the manual test checklist](docs/TESTING.md) and [formatter evaluation guide](docs/FORMATTER_EVALUATION.md) on a Windows machine before distributing it.

## Privacy and security

The key is encrypted with Windows DPAPI for the current user and stored in `%LOCALAPPDATA%\IvySay\groq.key`; it is never intentionally written in plaintext. Remove it from settings. DPAPI is not a defense against malware already running as your Windows user. Audio is held in memory as 16 kHz mono PCM/WAV and sent to Groq, along with the transcript for formatting; Groq's own terms, retention policies, account billing, and network transit apply. Dictation history and audio retention are off by default; if enabled, they are stored locally encrypted as described below. Optional spelling hints are saved unencrypted in preferences and sent to Groq with the audio. Like any LLM, the formatter can misunderstand or follow instructions embedded in dictated content; review output before sending or running code. The app does not execute generated code.

## Latency and design

WPF/.NET keeps the native Windows shell small and uses an OS-wide registered shortcut. A shared HttpClient pools HTTPS connections and replaces its pool for subsequent requests after transport failures or a Windows network-address change; audio is recorded directly to memory at 16 kHz mono; optional encrypted history can save audio after insertion. WAV avoids encoding overhead but is larger than optional Opus; benchmark on real networks. Chunk requests run in order, potentially during recording; formatting waits for the complete transcript, using low reasoning effort and hidden reasoning for both GPT-OSS models, and service/network latency varies: sub-450 ms cannot be guaranteed. Groq's file transcription endpoint is not treated as a live streaming API; background chunks are separate file uploads. Hardcoding Groq IPs is intentionally avoided: IPs can change, and bypassing DNS may break routing, failover, or TLS; connection pooling already avoids repeated lookups on reused connections. The turbo model and skipping polishing are optional speed/quality trade-offs. HTTP redirects are disabled so audio and credentials are not forwarded to a redirected endpoint. Connection preparation sends an extra authenticated GET to Groq’s models endpoint as recording starts, overlapping connection setup with speech. It uses network and may count against API rate limits; failure does not block dictation. It may help a cold connection but will not reliably improve an already warm one. Audio is never sent in this warmup request.

## MVP limitations

No Authenticode-signed installer, live audio streaming, offline mode, or full Wispr Flow feature parity. Automatic updates require a configured signing key and updater-enabled installed release; see [Updates](docs/UPDATES.md). This is not yet a production-validated release. The model may interpret a prefix differently than intended. Switching the foreground window or a detectable Win32 focused control cancels insertion rather than risking delivery to the wrong app; some applications expose only a top-level focus handle, so changes within those apps may not be detectable, and a focus change away and back cannot be detected; if focus changes during injection, part of the output may already have been inserted. Do not dictate secrets into untrusted target apps. Test with your actual microphone, keyboard layout, accessibility setup, and target applications before production deployment.

## Optional Windows installer

On Windows with Inno Setup 6 installed, from the repository root run:

```powershell
dotnet publish IvySay/IvySay.csproj -c Release -r win-x64 --self-contained true -o publish
& "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe" installer/IvySay.iss
```

The unsigned per-user installer is written to `installer/output/IvySay-Setup-x64.exe`. Windows may warn about unsigned software. Uninstall removes application files, but intentionally leaves the encrypted key and preferences in `%LOCALAPPDATA%\IvySay`; remove the key in settings first or delete that directory if you want to erase local settings. Do not ship the installer to customers until it has been tested and code-signed.

### Long recordings and compression

Advanced settings provide optional Ogg Opus compression at 24, 32 or 48 kbps; **24 kbps is the default**. Recordings shorter than 8 seconds stay WAV. Encoding is in memory when a payload is sent, not live, and may itself add latency. Compression is lossy and is not voice-adaptive; compare results against corrected text for your microphone and accent before relying on it. The original PCM remains in memory until the dictation ends.

Long dictations are transcribed while you are still speaking. There is no switch and no seconds box: it always starts at 14 seconds, which leaves short dictations as one request. After the threshold, the app looks for roughly 350 ms of quiet after at least 7 seconds, overlaps 250 ms, and uploads completed chunks while recording continues. If no quiet point is detected, it keeps the longer segment rather than forcing a split. The fixed energy gate is not a reliable speech boundary detector. Chunks are processed in order with user-supplied hints; prior chunk transcripts are no longer added as prompts, to reduce repetition on quiet fragments. Text is stitched conservatively and the complete result goes through the existing formatting and insertion policy. On an empty/failed chunk or an explicitly ambiguous boundary it retries the entire original as uncompressed WAV; cancellation is not retried. If that retry fails, transcription fails rather than inserting a partial transcript. Not every boundary error can be detected; repeated words, clipped speech and hallucinations are still possible.

Chunking sends audio **before you stop recording**, consumes multiple requests and potentially extra audio quota (including provider minimums and overlaps), and can be slower after retries. Compare real samples—including names, numbers, repeated words, self-corrections, rapid speech, noise, and mixed languages—against manually corrected reference text, with transcription while speaking kept as it is and compression both off and on. No automatic voice calibration or accuracy guarantee is provided. The comparison window's transcription time is the post-stop wait, not total background processing time.

### Troubleshooting incorrect transcripts

When the Whisper transcript is already wrong, formatter changes cannot reliably recover words that were never recognized. In the opt-in comparison window, use **Play captured audio** in a private place. If you hear another source, silence, or clipped/quiet speech, select the intended microphone in General settings and check Windows input volume, mute, permissions and enhancements; Windows default can change after a reboot. If multiple devices expose the same WinMM name, Ivy Say refuses to guess and uses the Windows default; set the desired one as Windows default, or choose Windows default in Ivy Say and let Windows decide. If playback contains your clear voice but the first transcript is wrong, try English for English-only dictation, clear irrelevant spelling hints, and compare Whisper models; keep compression and chunking off when diagnosing. Do not send sensitive recordings for testing. The signal check only rejects nearly flat digital audio; ordinary noise or a wrong microphone can pass, and a level reading does not prove speech was captured. Whisper can hallucinate or misrecognize even clear audio.

### Optional app context

In Advanced settings, enable **Adapt formatting to the active app** to send its process name to Groq with the transcript for AI formatting. It is on by default for new installations. The app name is captured from the foreground target at shortcut activation; no window title, file path, website, screen contents or surrounding text is collected for this feature. If the name is unavailable or not ready it is omitted without delaying dictation. A browser is identified only as the browser, not the website. Context is a formatting hint, not a guarantee of output quality or prompt-injection protection.

### Personal words and snippets

Enable personal words in **Your words** to send bounded vocabulary hints to the formatter as well as Whisper; explicit corrections still apply before formatting. To add a word it already misheard, correct it once in your text and Ivy Say learns it. You can also type a word into **Your words**. No global typing monitor or clipboard is used; some apps do not expose selections, and Windows or another app may reserve the shortcut. Close Ivy Say Settings before using it.

Optional **Snippets** are configured in Your words using one `spoken phrase => expansion` per line. Enable the separate checkbox and save words and snippets. Only an exact whole-utterance match (ignoring case and final punctuation) expands; it skips the AI formatter but still uses normal insertion and review protections. Snippets are stored encrypted with your personal words. The option is off by default.

### Learning from corrections

In Your words, **Learn words from my edits** is off by default. **Latest learning check** reports session-only progress or why the last check was skipped; it does not contain or save dictated text. If enabled, Ivy Say may read a bounded area around its own recent insertion in the same accessible, non-password text field, then check again about 25 seconds later. It only learns a single small spelling edit when the inserted text and surrounding boundaries can be matched reliably. It skips fields that do not expose a usable caret or text, ambiguous matches, snippets, Quick Notes and direct streaming. It does not monitor keystrokes. A provider can expose sensitive non-password content, so enable it only where you are comfortable with this access; some apps may misreport password state. The short-lived surrounding text is not saved. Learned candidate words are encrypted with your personal words on this Windows account, may be sent to Groq as spelling hints while learning is enabled, and never become automatic replacement rules. You can inspect and remove them in Your words, or delete the whole personalization store. Turning learning off stops observation and use of learned hints but keeps the words until you delete them. Learnings apply to the next recording. This feature is a heuristic and may learn a change of mind or miss a genuine correction; it does not train the speech model.

### Nearby text

Ivy Say reads up to 256 characters around the caret in supported, non-password text controls. This is always on — there is no switch — and the Settings page says so in one sentence. Ivy Say checks the target and bounded text again after recording and skips context if it is unavailable, changed or not ready. The excerpt is kept temporarily in memory and not deliberately saved; for completed prose output, a conservative local check can match the casing of already-dictated words to nearby words. It does not add words or improve Whisper recognition. It is not used for direct streaming, structured output, snippets or Quick Notes.

Settings → Advanced → **Send nearby text to Groq** is off by default, including after upgrading from older versions. If enabled and saved, an available excerpt is sent with the transcript for formatting, including any retry or formatter fallback. The choice applies to the next dictation; switching it off cannot recall a request already sent. Turning sharing off does not stop local nearby-text reading. It can contain private information; a text control or accessibility provider can misreport whether it is sensitive. The excerpt is treated as untrusted data, but the model may still follow instructions in it or copy it; escaping and local checks are not a security boundary. Direct streaming is buffered when an excerpt is sent. Quick Notes, snippets, inaccessible or password/unknown-password fields and Ivy Say's own settings fields do not share excerpts. No window titles or screen images are captured. Lookups run in the background; if the provider is slow, the app proceeds without context. A stuck provider can prevent further nearby or correction lookups until it returns. No local excerpt or history is intentionally persisted.

### App-specific style learning

**Learn formatting preferences for each app** in Your words is a separate opt-in. Ivy Say looks for repeated, exact changes to final periods or list layout in its recent formatted insertions, using the same bounded accessibility observation as correction learning. Three consistent signals are needed before a style hint is used; opposite edits can change the profile. Only an application process name and bounded aggregate counts are saved in the encrypted personalization store, not the edited text, window title or document. The app name is looked up asynchronously and can be unavailable. Browser profiles apply to the browser, not individual websites.

When enabled, a fixed, bounded style hint may be sent to Groq for the matching app. It is omitted for explicit opening commands, spoken layout instructions, question-like text, and non-Clean modes; those take priority. Turning the option off stops observation and hint use but retains profiles; remove an individual profile or clear all in Your words. Learning skips direct streaming, Quick Notes, snippets, password or unknown-sensitive fields, unsupported controls and uncertain matches. Accessibility providers can misreport sensitivity. Style learning is heuristic, may misinterpret edits, and is not guaranteed to improve output.

### Encrypted dictation history

In Advanced, **Save encrypted dictation history** is off by default. When enabled, Ivy Say can save the Whisper transcript and inserted text after a successful regular insertion. A separate confirmation enables **Also save encrypted audio**. These are stored per entry under `%LOCALAPPDATA%\IvySay\history` using Windows DPAPI for the current user. No saved history is automatically uploaded or used for model training; the normal dictation audio and transcript still go to Groq as usual. No audio is retained by this feature unless both settings are enabled.

Use **View or delete saved history** to compare the transcript and inserted text, play saved audio, delete an entry, delete all saved audio while keeping text, or delete everything. Retention is 7, 30 or 90 days (30 by default), with up to 100 entries and 64 MB; cleanup runs while Ivy Say is running and when history is opened or new entries are saved. Turning saving off keeps existing entries until expiration or deletion. File timestamps and sizes remain visible, and deletion is not guaranteed secure erasure from disk, backups or cloud sync.

Snippets, review-only and failed insertions are not saved by this history. The app checks the focused control for password state and identity before and after insertion; unavailable, unknown or password fields are skipped. UI Automation providers can misreport or hang, and other non-password fields can contain sensitive information. History saving is best-effort and runs after insertion; if storage is busy or fails, the dictation is not saved. It does not interrupt insertion. DPAPI does not protect against malware operating as the same Windows user.

### Styles, notes and sounds

Right-click the pill and choose **Change formatting style** to cycle Clean, Concise and Structured for the next AI-formatted dictation. Concise and Structured can change wording or layout; review important text. Explicit opening format commands take precedence. Snippets and disabled AI formatting bypass the mode.

Notes are plain text in the folder shown in Extras; it is created for you and can be moved, never demanded. Open a note from the bar and dictate straight into it, or type. Note text is still sent to Groq when you dictate, and everything is saved unencrypted, so anyone who can open that folder can read it.

One sound is always on and there is no switch: a short rising cue when listening starts, so you can hear that the microphone is live. Nothing plays when listening ends or when text lands — the pill says that, and an off tone can sound like a failure even when your words were typed. Speakers may be picked up by the microphone, and the app accounts for that when it explains a failed recording. Ordinary dictation cannot open an app or run a shell command; Ask Ivy is a separate, user-triggered spoken instruction to the model. Spoken layout words such as “bullet point”, “new line” or “period” still edit the text you are dictating.

**Spoken formatting.** Say “new line” or “new paragraph” to insert a line break (a paragraph inserts two); say punctuation such as “comma”, “question mark”, “exclamation mark”, “open quote”, “close quote”, “em dash”, “ellipsis”, “asterisk” or “ampersand”. Ambiguous single-word commands such as “comma” are recognized at an utterance edge or beside a punctuation boundary, so ordinary prose is less likely to be changed. Say “numbered list, one buy milk, two buy eggs” or use comma-delimited “one, buy milk, two, buy eggs”. For explicit spoken formatting, Ivy applies the layout locally rather than sending it through AI polishing; saved snippets still take priority. Lists and line breaks are inserted without a content-based review except in recognised terminals. If formatting and a self-correction occur together, the local formatting path does not resolve the correction; check the inserted text. Other corrections use the formatter. Recognition and corrections can be wrong.

In **Wait until the text is ready**, Ivy Say submits the completed output in one Windows input batch after its review and focus checks. This avoids a per-character submission loop without using the clipboard. Windows or the target app may still render characters gradually or reject part of the batch; focus can change after the checks, and no automatic retry is made after a partial submission. Direct streaming remains incremental.

### After an internet interruption

Ivy Say refreshes its connection pool after transport failures and Windows network-address changes, without canceling other in-flight requests. After reconnecting, start a new dictation; a failed recording is not automatically resent, and its audio is not saved. Existing long-recording chunk fallback may retry the complete recording as described above. A working general internet connection does not guarantee Groq is reachable: DNS, VPN, proxy, TLS or firewall settings may still block it.

The whole app uses one design system, Living Ivy, in two parts. **Paper** is the palette every window is drawn on, taken from the v3 mock: `#F3F6EC` page, `#FFFFFF` cards, `#14221B` ink, `#2F6B3A` accent, leaf-shaped corners. **Moss** is the palette of the Bud, its menu and the tray icon, which float over other applications and have to stay findable on a white page as well as a black one. Both are built; the Look row in the drawer says which surface each one covers rather than offering a switch that changes nothing.

The Garden is the app's home and it is one window: a 960 × 680 surface (minimum 760 × 520) with a title bar, one scrolling column capped at 720 px and centred, and a vine gutter of 120 px inside that column holding a node per page. **Settings is a page of this window**, not a second window: the tray, the pill's menu and the Garden's own links all open it in place, and `Esc` or "Back to Ivy Say" returns to the section you came from.

Motion is used to show state, never as decoration that delays you: the bar breathes while idle, the level meter moves while you speak, a finished dictation gets one small pulse, and buttons press in. Every animation is skipped when Windows animations are turned off or high contrast is on, and the un-animated interface is always complete.

For a recognised terminal or console, the review peek shows an editable draft; **Details** reveals the Whisper transcript, an optional textual change summary, and audio playback. It does not offer automatic insertion into the terminal; you may copy or discard. Differences are not accuracy judgments. Check the caret and selection: the app cannot prove they have not moved. Windows accepting input does not prove the target rendered it correctly, and insertion is never automatically retried. Reviewed insertions are not currently saved to dictation history or used for automatic learning.
