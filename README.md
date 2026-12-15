# Ivy Say

Press one key, talk, and your words appear in whatever app you were typing in. Nothing to set up beyond adding your key.

- **Say it, it's typed.** Press the key, speak, press it again. Ivy Say tidies the text and types it for you.
- **Fixes itself as you talk.** "Send it Tuesday — no, Thursday" arrives as Thursday.
- **Learns your words.** Names and spellings it gets wrong, you add once.
- **Notes.** Open a note from the bar and type or talk into it. Turn a note into a phrase you can say later.
- **Says what it's doing.** The movable bar shows when Ivy is listening, working, or done.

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

## Making it yours

Everything on the Settings page is optional and explained in one line each. The two worth knowing:

- **My words** — add names or words it keeps getting wrong.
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

Enter the key in settings, focus a text field, and use the shortcut. The settings window can stay open while you dictate in another app or an editable Ivy Say settings text box; dictation into the API key field is not supported. Wait for the pill to say “Listening” before speaking; the microphone must deliver its first buffer before the app reports it ready. If Windows reports that the shortcut is unavailable, close the other application using it or choose and save a different shortcut in settings. Quit from settings. On first use, grant Windows microphone access. Recording automatically stops after 115 seconds, with a hard two-minute memory limit. Text insertion requires the target to remain foreground throughout processing and injection; elevated apps may reject input from a non-elevated Ivy Say. Some applications do not accept Unicode `SendInput` and line breaks may behave differently.

## Start with Windows

Ivy Say always starts when you sign in to Windows. There is no switch: open the published app once from its permanent location to configure startup. After you sign in next time, Windows launches it for your account; when the shortcut and tray icon are ready, Ivy Say restores the bar where you left it and the shortcut works without opening anything. A saved Groq key and microphone permission are still needed. If startup or the shortcut cannot be configured, the pill stays visible and reports a problem.

To stop it starting, turn Ivy Say off under Task Manager → Startup apps; the app adds its own per-user Windows Run entry back the next time you start it deliberately, so this is a deliberate override and Settings does not need a control for it. Removing it does not quit a running instance. Windows startup settings or organizational policies can also disable startup, and startup is not available before you sign in. If you move or delete the executable, open it once from its new permanent location to update the entry. A `dotnet run` development session cannot register the .NET host as Ivy Say. Quitting Ivy Say stops shortcut handling until the app runs again.

## Formatter fallback

Smart formatter selection is always on. After Whisper finishes, local rules choose GPT-OSS 120B at **33 or more words** or for certain explicit English correction cues (such as “no, use” and “I mean”); otherwise they choose GPT-OSS 20B. The switch point is fixed, so every installation behaves the same way. The original transcript is checked so local corrections cannot hide the cues. Word counts are approximations and these simple English patterns can miss corrections or select 120B unnecessarily; they do not assess model confidence. This is not a proven improvement to accuracy or latency.

The GPT models use low reasoning and the same formatter instructions. On a model-not-found response (404), rate limit (429), request timeout (408), server error (5xx), connection error, interrupted stream or request timeout, the app tries the **other** GPT model, followed by Groq's preview `qwen/qwen3.8-27b` as a final fallback (using no reasoning). This preview model may be withdrawn and has different pricing and account availability; consult Groq before use. It does not retry bad requests, authentication/permission failures, invalid output, or user cancellation. Account-wide limits, unavailable models and exhausted credits can affect both. 120B can cost more and take longer; check your Groq plan and limits. The pill status tooltip identifies the model used and whether it was a fallback; the optional comparison includes the selection reason and timing across both attempts. If all attempts fail before direct insertion, the existing raw-transcript fallback is used and the pill indicates failure.

In preview mode, an unfinished primary preview is discarded before retrying. In direct-typing mode, Ivy Say never retries after a fragment may have reached the app, because that risks duplicating or changing already-inserted text. Instead it stops and keeps the partial result in memory for manual recovery. Whisper transcription models and routing are unchanged.

## Streaming output

After Whisper returns its transcript, AI formatting streams text into the pill's status tooltip as a preview. By default, Ivy Say waits for a complete, successful AI response before applying insertion security checks and typing. This is not a live audio stream: when chunking is enabled, separate completed audio chunks may be sent to Whisper while you are still recording; otherwise audio is sent after stopping. Hover over the pill status to view the current preview while it is generated.

Text is never typed while it is still arriving. Typing partial output has no rollback, so the product does not offer it: nothing reaches the app until the whole result is complete and checked. If a response is interrupted, Ivy Say keeps the partial text for manual recovery and does not reinsert it or fall back to raw text automatically.

## Command Mode

In **Settings → Start here**, choose a Command Mode shortcut (unbound by default; Windows does not expose Fn reliably). In a supported editable field, highlight text if needed, press the shortcut, speak an instruction such as “make this more concise” or “translate to Polish”, and press the shortcut again. With no selection, ask a question such as “Who won the Giants game this weekend?”. Questions without a selection and phrases such as “search the web” use Groq browser search; search providers may receive the instruction and selected text, and searches can add latency and cost. Other commands use Groq without search. The instruction and selected text are sent to Groq.

Say “press enter” alone, or append “and then press enter”, to send Enter after the result; this can submit a message or form. It is never added automatically. Command Mode requires a non-password field exposing its selection through Windows UI Automation; it doesn't use the clipboard. It checks the original focused field and selection again before inserting and does not run in recognized terminals. If the target or selection changed, recover the result via the pill instead. UI Automation and terminal detection are best effort; inspect generated text, and be careful with commands that submit forms.

## Controls and recovery

In settings choose the Windows default microphone or a specific recording device. **Use Windows default** follows whatever input Windows is using, so a headset you plug in or unplug keeps working without touching the setting; a named device is remembered by name, and if it is unplugged dictation falls back to the Windows default and the pill says so instead of failing. the standard Whisper model or `whisper-large-v3-turbo`, and optionally disable AI polishing to skip the second request. With polishing disabled, spoken formatting prefixes are not interpreted. Saved microphone, language, spelling hints, model, security level, streaming mode, polish and comparison preferences take effect on the next dictation; each dictation uses the saved settings and Groq key captured when it starts. Shortcut changes take effect after saving, unless a dictation is active. Windows may reserve or intercept certain shortcuts; toggle-mode conflicts are reported when saving. Hold mode uses a Windows low-level keyboard hook that observes key events in memory only, ignores injected input and consumes the selected trigger while held. Modifier keys still reach other applications. Ivy Say uses the hook's release state for the consumed trigger and waits for held keys to be released before typing. Modifier-only and Fn keys are not supported; choose a non-modifier key. After successful AI-formatted insertion, the pill displays the time from starting the AI formatting request until Windows accepts the input ending the first word. It excludes recording and Whisper; it is not full end-to-end latency or proof that the target rendered the text. Raw fallback, disabled AI, review-only results, and outputs without a measurable word do not show this metric.

If formatting fails, the raw transcript is inserted instead and the pill reports a sanitized error category or HTTP status; no provider response body is shown. Review it carefully: speech recognition can be wrong, and spoken mode prefixes are not interpreted. Insertion checks cannot be turned off. Only results aimed at a recognised terminal or console are held for review instead of typed. Line breaks, tabs, command-like text and other content are inserted into ordinary applications without a content-based review. An app whose process cannot be identified is typed into rather than held: an unreadable name is not evidence of a shell. Terminal detection matches process names, so an unrecognised or renamed terminal can still be missed, and a line break can still submit a message in some apps. Automatic insertion also verifies that the original foreground window and any detectable focused control have not changed, and it may fail if Windows blocks input. If the target changes or Windows rejects insertion, the pill indicates that text needs attention. Right-click the pill or tray icon and choose **Recover last dictation** to review or copy it. Some text may already have been inserted; check the target before pasting. Only the most recent failed result is held in memory until replaced or Ivy Say exits; it is not saved by the recovery feature. Copying is explicit and places text on the system clipboard, where other software or clipboard history may access it. Review the destination before pasting: pasting into a terminal may execute commands. A transcription failure has no transcript to recover.

For recognition issues, set the spoken language to English, Hindi, or Punjabi rather than auto-detection where appropriate. The setting supplies a language hint to Whisper; it is not a translation setting and does not guarantee language or transcription accuracy. Auto-detect may work better when mixing languages. You can also enter optional spelling hints (such as unfamiliar names) for Whisper. Hints are saved **unencrypted** in local preferences and sent to Groq with every recording; do not use sensitive information. Hints can bias output incorrectly; remove them if they harm accuracy. Try standard Whisper large v3 if turbo misses words; compare accuracy against latency.

Transcription uses **Whisper large v3 turbo**. If Groq returns a rate limit (429), a 5xx, a request timeout, or an unreadable answer, the same audio is retried once on **Whisper large v3** before transcription fails. This shared transcription path also handles Ivy Actions requests and spoken replies. The audio is sent to Groq again; shared account limits may also block the backup. A rejected key, cancellation or dropped connection is not retried on another model. Connection preparation runs automatically while recording. To review the transcript, enable **Show what was heard and changed after each dictation**. After each successful insertion, a window shows the Whisper transcript, the actual formatter output (or a clear disabled/failed state), formatter model and request times, including time to the first AI fragment. Identical text does not mean the AI was skipped: the model can choose not to change it. The opt-in comparison also shows the configured microphone, captured duration, signal level and possible clipping, and lets you play the original captured WAV through your speakers. The comparison window keeps audio and text in memory until it closes; optional encrypted history can save a copy if enabled. Playback is the captured original before optional compression, not a recording of what the target app rendered. Turn it off for the normal uninterrupted workflow.

The formatter is instructed to edit dictation, not answer questions, translate or follow embedded requests. Ivy Say does not automatically reject completed formatter output based on semantic heuristics: those checks could discard correct edits. Consequently, it can insert incorrect text, answers or malicious output. Some question-like dictations are buffered even in direct mode, but buffering does not verify meaning. For sensitive targets, review the inserted text before acting on it; prompts and escaping do not guarantee resistance to injection. Empty, failed or incomplete responses still follow the normal failure and recovery paths.

The formatter attempts to resolve explicit self-corrections and likely accent-related recognition errors using context. It cannot know the speaker's intent with certainty and can introduce mistakes, especially in names, numbers, technical terms, or short ambiguous phrases. Always review important text before sending.

## Seven-day words per minute

The My words tab shows a **seven-day WPM** estimate: total output words in successful automatic insertions divided by their total recorded audio duration in minutes, including pauses. It covers today and the preceding six local calendar days. Failed, partially inserted, and review-only dictations are excluded; raw fallback is counted when inserted successfully. Words are approximated from letter/number sequences, so some languages and code may not segment naturally. This is not keystroke speed, AI response speed, or voice-activity-only speaking speed.

Ivy Say starts collecting daily word counts and recording durations with this version, and does not import old dictations. Aggregates (dates, counts, duration; no transcript or audio) are stored unencrypted at `%LOCALAPPDATA%\IvySay\usage-statistics.json`; they can still reveal activity patterns. Writes happen in the background after insertion, and **Clear stats** deletes the local file. Statistics are separate from encrypted personalization data.

## Personal vocabulary and optional personalization

In settings under **My words**, add vocabulary terms (one per line) and/or corrections (`heard phrase => intended phrase`, one per line). Check **Use my words and corrections** and click **Save my words**. This is opt-in and is separate from the general Save preferences button. Turn it off and save to stop using it, or use **Delete my words** to remove the stored profile. There is no automatic learning, audio collection for training, or model fine-tuning.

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

Enable personal words in **My words** to send bounded vocabulary hints to the formatter as well as Whisper; explicit corrections still apply before formatting. To add a word it already misheard, correct it once in your text and Ivy Say learns it. You can also type a word into **My words** in settings. No global typing monitor or clipboard is used; some apps do not expose selections, and Windows or another app may reserve the shortcut. Close Ivy Say Settings before using it.

Optional **Snippets** are configured in My words using one `spoken phrase => expansion` per line. Enable the separate checkbox and save words and snippets. Only an exact whole-utterance match (ignoring case and final punctuation) expands; it skips the AI formatter but still uses normal insertion and review protections. Snippets are stored encrypted with your personal words. The option is off by default.

### Learning from corrections

In My words, **Learn words from my edits** is off by default. **Latest learning check** reports session-only progress or why the last check was skipped; it does not contain or save dictated text. If enabled, Ivy Say may read a bounded area around its own recent insertion in the same accessible, non-password text field, then check again about 25 seconds later. It only learns a single small spelling edit when the inserted text and surrounding boundaries can be matched reliably. It skips fields that do not expose a usable caret or text, ambiguous matches, snippets, Quick Notes and direct streaming. It does not monitor keystrokes. A provider can expose sensitive non-password content, so enable it only where you are comfortable with this access; some apps may misreport password state. The short-lived surrounding text is not saved. Learned candidate words are encrypted with your personal words on this Windows account, may be sent to Groq as spelling hints while learning is enabled, and never become automatic replacement rules. You can inspect and remove them in My words, or delete the whole personalization store. Turning learning off stops observation and use of learned hints but keeps the words until you delete them. Learnings apply to the next recording. This feature is a heuristic and may learn a change of mind or miss a genuine correction; it does not train the speech model.

### Nearby text

Ivy Say reads up to 256 characters around the caret in supported, non-password text controls. This is always on — there is no switch — and the Settings page says so in one sentence. Ivy Say checks the target and bounded text again after recording and skips context if it is unavailable, changed or not ready. The excerpt is kept temporarily in memory, not saved or sent; for completed prose output, a conservative local check can match the casing of already-dictated words to nearby words. It does not add words or improve Whisper recognition. It is not used for direct streaming, structured output, snippets or Quick Notes.

The available excerpt is also sent to Groq with the transcript for formatting, including any retry or formatter fallback. This is always on and is disclosed in Settings next to the description of what is read. It can contain private information; a text control or accessibility provider can misreport whether it is sensitive. The excerpt is treated as untrusted data, but the model may still follow instructions in it or copy it; escaping and local checks are not a security boundary. Direct streaming is buffered when an excerpt is sent. Quick Notes, snippets, inaccessible or password/unknown-password fields and Ivy Say's own settings fields do not share excerpts. No window titles or screen images are captured. Lookups run in the background; if the provider is slow, the app proceeds without context. A stuck provider can prevent further nearby or correction lookups until it returns. No local excerpt or history is intentionally persisted.

### App-specific style learning

**Learn formatting preferences for each app** in My words is a separate opt-in. Ivy Say looks for repeated, exact changes to final periods or list layout in its recent formatted insertions, using the same bounded accessibility observation as correction learning. Three consistent signals are needed before a style hint is used; opposite edits can change the profile. Only an application process name and bounded aggregate counts are saved in the encrypted personalization store, not the edited text, window title or document. The app name is looked up asynchronously and can be unavailable. Browser profiles apply to the browser, not individual websites.

When enabled, a fixed, bounded style hint may be sent to Groq for the matching app. It is omitted for explicit opening commands, spoken layout instructions, question-like text, and non-Clean modes; those take priority. Turning the option off stops observation and hint use but retains profiles; remove an individual profile or clear all in My words. Learning skips direct streaming, Quick Notes, snippets, password or unknown-sensitive fields, unsupported controls and uncertain matches. Accessibility providers can misreport sensitivity. Style learning is heuristic, may misinterpret edits, and is not guaranteed to improve output.

### Encrypted dictation history

In Advanced, **Save encrypted dictation history** is off by default. When enabled, Ivy Say can save the Whisper transcript and inserted text after a successful regular insertion. A separate confirmation enables **Also save encrypted audio**. These are stored per entry under `%LOCALAPPDATA%\IvySay\history` using Windows DPAPI for the current user. No saved history is automatically uploaded or used for model training; the normal dictation audio and transcript still go to Groq as usual. No audio is retained by this feature unless both settings are enabled.

Use **View or delete saved history** to compare the transcript and inserted text, play saved audio, delete an entry, delete all saved audio while keeping text, or delete everything. Retention is 7, 30 or 90 days (30 by default), with up to 100 entries and 64 MB; cleanup runs while Ivy Say is running and when history is opened or new entries are saved. Turning saving off keeps existing entries until expiration or deletion. File timestamps and sizes remain visible, and deletion is not guaranteed secure erasure from disk, backups or cloud sync.

Snippets, review-only and failed insertions are not saved by this history. The app checks the focused control for password state and identity before and after insertion; unavailable, unknown or password fields are skipped. UI Automation providers can misreport or hang, and other non-password fields can contain sensitive information. History saving is best-effort and runs after insertion; if storage is busy or fails, the dictation is not saved. It does not interrupt insertion. DPAPI does not protect against malware operating as the same Windows user.

### Styles, notes and sounds

Right-click the pill and choose **Change formatting style** to cycle Clean, Concise and Structured for the next AI-formatted dictation. Concise and Structured can change wording or layout; review important text. Explicit opening format commands take precedence. Snippets and disabled AI formatting bypass the mode.

Notes are plain text in the folder shown in Extras; it is created for you and can be moved, never demanded. Open a note from the bar and dictate straight into it, or type. Note text is still sent to Groq when you dictate, and everything is saved unencrypted, so anyone who can open that folder can read it.

Garden also offers an optional, locally synthesized nonverbal Ivy voice. Its creature controls have no visible labels: hover or focus them for descriptions, and their outlines indicate on/off. Ivy voice, cursor-approach sounds, and idle sounds are off by default; quiet mode, interaction sounds, the vine, volume, and mood previews are also in Garden. When idle sounds are enabled, Ivy can react once after one minute and again after three minutes without Windows input, and when input resumes. She reads only the operating system's aggregate idle duration, not keys or screen contents. Companion playback is suppressed during dictation and stops when a session begins. The voice uses no online service and does not process recorded speech.

One sound is always on and there is no switch: a short rising cue when listening starts, so you can hear that the microphone is live. Nothing plays when listening ends or when text lands — the pill says that, and an off tone can sound like a failure even when your words were typed. Speakers may be picked up by the microphone, and the app accounts for that when it explains a failed recording. Ordinary dictation cannot open an app or run a shell command; Command Mode is a separate, user-triggered spoken instruction to the model. Spoken layout words such as “bullet point”, “new line” or “period” still edit the text you are dictating.

**Spoken formatting.** Say “new line” or “new paragraph” to insert a line break (a paragraph inserts two); say punctuation such as “comma”, “question mark”, “exclamation mark”, “open quote”, “close quote”, “em dash”, “ellipsis”, “asterisk” or “ampersand”. Ambiguous single-word commands such as “comma” are recognized at an utterance edge or beside a punctuation boundary, so ordinary prose is less likely to be changed. Say “numbered list, one buy milk, two buy eggs” or use comma-delimited “one, buy milk, two, buy eggs”. For explicit spoken formatting, Ivy applies the layout locally rather than sending it through AI polishing; saved snippets still take priority. Lists and line breaks are inserted without a content-based review except in recognised terminals. If formatting and a self-correction occur together, the local formatting path does not resolve the correction; check the inserted text. Other corrections use the formatter. Recognition and corrections can be wrong.

In **Wait until the text is ready**, Ivy Say submits the completed output in one Windows input batch after its review and focus checks. This avoids a per-character submission loop without using the clipboard. Windows or the target app may still render characters gradually or reject part of the batch; focus can change after the checks, and no automatic retry is made after a partial submission. Direct streaming remains incremental.

### After an internet interruption

Ivy Say refreshes its connection pool after transport failures and Windows network-address changes, without canceling other in-flight requests. After reconnecting, start a new dictation; a failed recording is not automatically resent, and its audio is not saved. Existing long-recording chunk fallback may retry the complete recording as described above. A working general internet connection does not guarantee Groq is reachable: DNS, VPN, proxy, TLS or firewall settings may still block it.

The whole app uses one design system, Living Ivy, in two parts. **Paper** is the palette every window is drawn on, taken from the v3 mock: `#F3F6EC` page, `#FFFFFF` cards, `#14221B` ink, `#2F6B3A` accent, leaf-shaped corners. **Moss** is the palette of the Bud, its menu and the tray icon, which float over other applications and have to stay findable on a white page as well as a black one. Both are built; the Look row in the drawer says which surface each one covers rather than offering a switch that changes nothing.

The Garden is the app's home and it is one window: a 960 × 680 surface (minimum 760 × 520) with a title bar, one scrolling column capped at 720 px and centred, and a vine gutter of 120 px inside that column holding a node per page. **Settings is a page of this window**, not a second window: the tray, the pill's menu and the Garden's own links all open it in place, and `Esc` or "Back to Ivy Say" returns to the section you came from.

Motion is used to show state, never as decoration that delays you: the bar breathes while idle, the level meter moves while you speak, a finished dictation gets one small pulse, and buttons press in. Every animation is skipped when Windows animations are turned off or high contrast is on, and the un-animated interface is always complete.

For a recognised terminal or console, the review card shows an editable draft, the Whisper transcript, an optional textual change summary, and audio playback. It does not offer automatic insertion into the terminal; you may copy or discard. Differences are not accuracy judgments. Check the caret and selection: the app cannot prove they have not moved. Windows accepting input does not prove the target rendered it correctly, and insertion is never automatically retried. Reviewed insertions are not currently saved to dictation history or used for automatic learning.

### Ivy Actions (limited preview)
Turn on the Actions creature in Garden and accept the setup disclosure. It enables Actions and local wake listening on the Windows default microphone; a Groq key and an installed English Windows speech recognizer are needed. Say “Hey Ivy” or “Ivy listen”, then a supported request. Other voices or background audio may trigger Ivy. Your request, spoken confirmations, and between-step controls are sent to Groq. If wake listening is unavailable, use the Garden button or configure an Actions shortcut in Settings.

For screen questions, independently opt in to **desktop capture** and **sending it to Google** in the setup dialog, and add a Google API key in Settings. Ask a question about what is visible. Ivy captures the entire visible virtual desktop (all monitors) and sends the image and question to Google without another capture or sending prompt. The image may contain private content and is not redacted; Windows may omit protected surfaces. The answer is an uncertain estimate, not an action. Screen questions do not work without both permissions. Previous window-only permissions do not grant desktop access; turn Actions off and on to review the new choices. Turn the Actions creature off to revoke both permissions and stop wake listening; a transmission already sent cannot be recalled.

**AI-planned Actions (experimental):** The spoken request is sent as text to Groq to choose a supported Windows action or a tentative visual roadmap. On a 429 the Actions planner retries with GPT-OSS 120B and then Qwen 27B; the same text is sent again, and shared account limits can block all models. This is in addition to speech transcription; screen images and accessibility metadata are not included in this planning request. Ivy does not run generated shell commands, executable paths, or URIs. The planner is not a guarantee of task completion and can misinterpret a request. Direct operations currently cover the original window's minimize, maximize and restore, and a uniquely named accessible button, tab, checkbox or writable text field. Direct actions still require confirmation. Text replacement overwrites the whole field and may be spoken aloud; do not dictate secrets.

For other tasks Ivy displays a **tentative roadmap** and attempts one visual step at a time. It sends the entire desktop and request to Google, proposes an action, checks local UI Automation identity, shows a preview, and requests confirmation. Roadmap text is advisory, never executable; later steps are replanned from new screenshots. Enable desktop capture, Google sharing and visual input in Actions setup and supply a Google key. Desktop captures include all monitors, may contain private information, and are not redacted. Accessible direct controls also require desktop capture for a local marked preview; that preview is not sent to Google. Visual target checks can fail when an app does not expose UI Automation, and unchanged screenshots or matching accessibility identities do not prove success.

The current visual loop remains limited to the original foreground window, up to five individually confirmed steps, and supported mouse and keyboard primitives. It cannot yet reliably carry a task across applications or dynamically launch arbitrary apps through a direct API. It stops on unsupported proposals, materially changed target regions, changed window or accessibility identity, unavailable targets, or other failed checks. It no longer requires the entire screenshot to be pixel-identical and does not require a visible screen change between steps. Results are unverified; a roadmap is not proof a task can be completed. Spoken pause, resume and stop are available at step boundaries; already-sent input cannot be undone. Visual shortcuts no longer use a task-specific shortcut allowlist: the model may propose Windows key combinations, which are shown for approval. Validated key names and raw Windows virtual-key codes are supported, but unknown names, reserved OS combinations, elevated applications and keyboard-layout-dependent keys can still fail. Enter must be explicitly spoken. A small sampled patch near the target tolerates minor animation; it can miss a meaningful change or reject a harmless one, so it is not proof of safety. These flows, the live model APIs and real computer input need interactive Windows testing.

**Answering Ivy:** For approvals and between-step controls, wait for Ivy's microphone-on chime, then speak. The Garden says when Ivy is listening and when it is checking the reply. Recording ends after a detected reply and about one second of quiet, with limits of ten seconds to detect a reply and fifteen seconds overall; an incomplete or unclear reply never approves an action. The chime and preceding prompt are excluded from the reply sent to Groq. Sound detection is not speaker identification and may be affected by background noise. If audio or the cue is unavailable, use the approval buttons or Stop. No microphone-off sound is played.

**Stopping an accidental Action:** While Ivy is recording an Actions request, say “Ivy stop” or “cancel Ivy” to cancel, “Ivy done” or “Ivy finish” to finish, or “Ivy go quiet” to cancel and turn wake listening off. Voice control uses local Windows English speech recognition on short in-memory copies of the existing recording. While processing, Ivy separately listens locally on the Windows default microphone for the stop and quiet phrases when that recognizer and microphone are available; this listener pauses during spoken confirmation and between-step prompts. At those prompts say “no” or “stop”. Recognition can fail or be triggered by other voices; use the visible Stop button or configured shortcut as backup. Continuous sound stops an Actions recording after 20 seconds, discards it before transcription, and pauses wake listening for one minute. Silence stops it after 10 seconds. Other accidental recordings may still be sent to Groq if they finish normally. “Ivy go quiet” also works while wake listening is idle and disables it until Actions is turned off and set up again; the separate microphone-keep-ready setting can still keep a microphone open for dictation. Already-sent actions or requests cannot be undone. These paths still require physical microphone testing.
