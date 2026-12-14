# Security and bug-bounty review — Ivy Say v1.0.13

Scope: the whole shipped surface of Ivy Say as of v1.0.13 (`3a2cb80`), reviewed statically against
the source in this repository. Every finding below was fixed in the same change that shipped the
report; the commit column points at the code that closes it.

Method: adversarial reading of each trust boundary, not a black-box test. No fuzzing, no dynamic
analysis, no live-network testing of Groq, and no run on real audio hardware. What that means for
confidence is stated at the end.

## Verdict

No P1 (remotely exploitable, or a compromise of another user's data) issues were found. Two P2
and three P3 issues were found and fixed. Everything else reviewed held up.

A "bug bounty" of this shape has a narrow honest answer: Ivy Say is a per-user desktop app with no
server, no multi-tenancy, no privileged service, and no elevation path, so the classic bounty
payout classes (remote code execution off the network, cross-tenant data leaks, auth bypass) do not
have a surface here. What remains is local-attacker and hostile-input territory, which is where the
findings sit.

---

## P2 · Crash dialog echoed exception messages (fixed)

`IvySay/CrashGuard.cs:51`

The unhandled-exception dialog rendered `Type: Message` for the exception and up to two inner
exceptions. Exception messages are not attacker-controlled in most paths, but they routinely
contain data the user did not choose to publish to someone looking over their shoulder or to a
screenshot they paste into a support thread:

- full paths and window titles (`FileNotFoundException` from the history or key store),
- provider response fragments and request URLs (`HttpRequestException` from the Groq client),
- whatever a third-party or reflection-based component chose to put in its message.

Impact: information disclosure to a shoulder-surfer / screenshot audience, not privilege
escalation. It is the kind of finding a bounty program marks "informative" but a privacy reviewer
marks as real.

Fix: `Describe` now reports **type names only** — at most three links of the exception chain,
joined with `←`, capped at 401 characters. Messages never leave the process. The message still
tells the user which component failed, which is what they need to report the crash.

Regression cover: `IvySay.UiSmoke` gained `CheckCrashReportHidesMessages`, which throws an
exception whose message contains a path, a patient name and a nested HTTP failure, then asserts via
reflection that none of that text reaches the dialog string while `InvalidOperationException`
survives. It runs in the Windows smoke job.

## P2 · Shell commands were quoted by cmd.exe, not by Ivy Say (resolved by removal)

`IvySay/MainWindow.xaml.cs:999-1000`, `IvySay/ShellCommand.cs`

Voice commands can run a shell command the user has stored. The old call passed
`/d /s /c <command>` through `ArgumentList`, which puts the boundary between "our argument" and
"the command's own arguments" in the hands of cmd.exe's undocumented quote-stripping rules for
`/s`. That is a dependency on a parser we do not control and cannot test.

Impact: a spoken/stored command containing quotes could be reinterpreted rather than passed
through, so the thing that executes is not necessarily the thing the user saw. Reaching it requires
the user to have enabled shell commands and to dictate or store a hostile string, so it is not
remotely triggerable.

Fix: `ShellCommand.Wrap` validates with `VoiceCommand.ValidShell`, refuses any command containing a
literal double quote rather than guessing an escape, and returns the command wrapped in exactly one
pair of quotes. `MainWindow` now passes `/d /c` plus that single quoted argument — the documented
form, where the first and last quote are consumed and everything between them is the command,
untouched. `ValidShell` also now rejects whitespace-only commands (a new test caught that they were
passing validation).

**Resolution:** the finding was fixed by quoting in `ShellCommand.Wrap`, and then the whole feature
was removed. Voice commands could start processes from speech, which is not something a dictation
product should ship as a setting. `VoiceCommand.cs`, `ShellCommand.cs` and the command review window
are deleted, Ctrl+Alt+Win+V is no longer registered, and `SecurityAuditTests.NoSpeechCanReachAShell`
guards against any of it returning. The quoting analysis above is kept because it is what decided
the outcome.

## P3 · Key, personalization and history directories inherited their parent's ACL (fixed)

`IvySay/DictationHistory.cs:63`, used from `IvySay/KeyStore.cs:20` and
`IvySay/PersonalizationStore.cs:50`

`Directory.CreateDirectory` gives the new directory the parent's inherited DACL. Under
`%LOCALAPPDATA%` that normally resolves to "user + Administrators + SYSTEM", and if the user's
profile ever sits somewhere with wider inheritance (roaming profile, redirected folder, a
permissive `D:` layout), the encrypted blobs and the local history would inherit that width too.
DPAPI still protects the ciphertext against other users, so this is defence in depth rather than a
break: it hardens the container, it does not rescue a weak key.

Fix: `EnsurePrivateDirectory` sets `SetAccessRuleProtection(isProtected: true,
preserveInheritance: false)` and grants `FullControl` to the current user only, with
container/object inheritance. It is called from `AtomicWrite` and from both stores, so any future
caller of the history path gets the ACL for free.

## P3 · Unsaved API key stayed referenced after Settings closed (fixed)

`IvySay/SettingsWindow.xaml.cs:116,228`

If a key was typed, revealed with "Show", and the window was closed without saving, the plaintext
sat in two `PasswordBox`/`TextBox` string instances for the rest of the session. .NET strings cannot
be zeroed, so "wipe" here means dropping the references and removing the visual-tree copy.

Fix: `WipeKeyBuffers` clears both editors, overwrites the plaintext box, and collapses it, and runs
from `Closed` alongside the existing `ClearKeyEditors`.

## P3 · Crash-report test coverage had no assertion on the leak (fixed)

The smoke suite exercised dialogs and the tray but never asserted that the crash path kept user data
out of the visible string. Closed by the new smoke check described under the first P2.

---

## Reviewed and sound

These were attacked and held; recording them is the point of the exercise as much as the findings.

| Surface | Why it held |
| --- | --- |
| Encrypted stores (`KeyStore`, `PersonalizationStore`) | DPAPI `CurrentUser` scope, no plaintext on disk, corrupted blob fails closed to "no key" rather than to a default. |
| Signed update manifest (`SignedUpdateManifest`) | ECDSA P-256 with a pinned public key embedded at build time, `KeySize == 256` enforced, exactly three JSON fields, strict semver regex, `parsed <= currentVersion` rejected (no downgrade), fixed asset filename, SHA-256 compared with `FixedTimeEquals`. Wrong-key manifests are refused. |
| Update eligibility | Only `%LOCALAPPDATA%\Programs\Ivy Say\IvySay.exe` plus `unins000.exe` are eligible, with a `update-failed` back-off file. A portable copy elsewhere never self-updates. |
| Groq client (`GroqClient`) | Bearer header only (never a query parameter), `EnsureSuccess` never surfaces provider bodies, bounded response reads (256 KiB), 60 s timeouts, transcript XML-escaped inside a user message separate from the system prompt. |
| Snippet markers (`SmartSnippets`) | Random 12-byte markers, fail-closed on invented or repeated markers, snippet *values* never leave the device. |
| Insertion (`InsertionGuard`, `Native`, `BatchInsertion`) | Unicode `KEYEVENTF_UNICODE` input, per-character foreground + focused-control recheck, no clipboard usage, no blind retry, rejects controls except `\r\n\t`, bidi overrides/isolates and lone surrogates, forces review for terminals and unknown targets. |
| App context (`AppContextData.Normalize`) | ≤80 chars, alnum plus ` _-.`, rejects anything path-like; window titles and paths are never collected for this feature. |
| Quick Notes (`QuickNotes`) | Requires a fully-qualified existing directory, refuses traversal, append-only, no automatic retry. |
| Startup registration (`StartupCommand`) | Per-user `Run` key, quotes and newlines rejected, command must resolve to `IvySay.exe` at its full path. |
| Privilege | No elevation, no service, no scheduled task, no driver, no kernel component anywhere in the tree. |
| Network surface | Outbound HTTPS to Groq and the release feed only. Nothing listens on a socket. |

## Accepted risk

- **No Authenticode signature on the installer or binaries.** SmartScreen will warn, and users have
  no cryptographic way to confirm who built the binary they downloaded. The signed *update* manifest
  protects the update path, not the first install. This is the largest remaining real risk and is a
  procurement/trust issue rather than a code bug.
- **Prompt injection is mitigated, not prevented.** Escaping and message separation protect the
  request structure; a model can still obey instructions inside a transcript. `docs/SECURITY.md`
  states this; it is repeated here so no reader takes the audit as clearing it.
- **Level 0 insertion is unsafe by design.** No content, terminal or target review. Documented.
- **DPAPI is user-scoped, not a defence against malware already running as that user.**

## Confidence

This is a static review by one reader. It did not include: fuzzing the parsers, dynamic analysis
under a debugger, a live hostile network or hostile model, a test on real audio hardware, or a
second independent reviewer. The two P2s were both in code paths that no existing test covered, which
is a fair signal that other uncovered paths could still hide something. Treat this as a solid first
pass, not a certification.
