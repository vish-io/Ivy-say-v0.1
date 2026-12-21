# Ivy Say — Customer Readiness Review

**Reviewed:** `c4d01f7` (branch base), December 2026
**Scope:** the whole shipped surface — install, first run, dictation, recovery, settings, notes, updates, privacy, accessibility, distribution
**Method:** static review of the 13.5k-line WPF codebase, 383 test cases, UI smoke harness, installer and release workflow, plus current competitor documentation. No Windows runtime was available in this environment, so the app and tests were not executed here. Findings that depend on a code path are marked with the file and line so they can be reproduced on a clean Windows VM.

---

## Verdict

**Customer readiness: 4.5 / 10 — late internal alpha / early design-partner beta. Not ready for public distribution or paying customers.**

The engineering is noticeably stronger than the product. The pipeline has real care in it: focus verification, no clipboard insertion, retraction and negation guards, DPAPI-encrypted stores, signed update metadata, model fallback, chunked transcription, recovery, and a coherent design language. Almost none of that survives contact with the first ten minutes, because the first ten minutes are broken and the trust surface around the binary is missing.

A useful split:

| Lens | Score | Why |
|---|---:|---|
| Engineering quality | 7.5 / 10 | Thoughtful architecture, meaningful tests, good security defaults |
| Product / UX | 5 / 10 | Beautiful system, but the onboarding path is unreachable and the permanent UI is a 48 × 16 px target |
| Customer readiness | **4.5 / 10** | Unsigned installer, external API-key signup, no support loop, no pricing or privacy policy |
| Differentiation potential | 6 / 10 | No-account privacy, local-first notes and a distinctive identity — but behind on languages, offline, mobile and teams |

**What would move it to 8/10:** fix the eight P0 issues below, add a real support/diagnostics loop, sign the installer, remove the Groq signup from the critical path, and ship a 90-second first-dictation flow with a live test.

---

## Scorecard

| Area | Score | Notes |
|---|---:|---|
| Install & trust | 2 / 10 | Unsigned EXE and installer; SmartScreen warning; no website, privacy policy or EULA; GitHub-only download |
| First run & activation | 2 / 10 | Welcome screen is effectively unreachable; no dictation shortcut is bound; forced auto-start |
| Core dictation | 7 / 10 | Good pipeline and recovery; 2-minute hard cap; internet-only; no live audio streaming |
| Settings & information architecture | 5 / 10 | Strong visual system and plain-language intent; duplicate editors and stale copy contradict it |
| Error handling & recovery | 6 / 10 | Recovery exists and is thoughtful; no logs, diagnostics or support path |
| Privacy & security | 8 / 10 | No account, DPAPI, history off by default, signed update manifest; unsigned binaries and always-on nearby text undercut it |
| Accessibility & i18n | 3 / 10 | English-only UI, tiny resting target, high contrast only disables motion, no live-region announcements |
| Support & observability | 2 / 10 | No crash reports, no redacted logs, no feedback channel, no status page |
| Distribution & business | 2 / 10 | No price, account, billing, trial, store listing, winget package or enterprise deployment |
| Competitive differentiation | 6 / 10 | Privacy-first, no account, notes/Garden; behind on 100+ languages, offline, mobile, team controls |

---

## What is genuinely good

These are worth protecting while fixing the rest:

- **Security defaults are unusually considered.** No account, key encrypted with Windows DPAPI, history off by default, opt-in audio retention, signed update manifest with a pinned key, no clipboard, no shell execution, focus re-verification before insertion.
- **Recovery is a first-class path**, not an afterthought. The last failed result is held, and the pill/tray both expose it.
- **The design system is coherent.** Paper/Moss palettes, the Bud as state, the Garden as home, motion that reflects state, plain-language labels. `docs/DESIGN-REVIEW.md` shows this was done deliberately.
- **The test intent is right.** 383 test cases, a Windows UI smoke job, and tests for plain language, tab order, first-run predicates, security audits and geometry.
- **Documents are honest.** `README.md`, `docs/SECURITY-AUDIT.md` and `docs/UPDATES.md` openly state the limitations. That honesty should become the basis of the customer-facing trust page, not remain buried in the repo.

---

## The ten things a new customer will actually hit

### 1. The welcome screen never appears on a clean install

This is the most serious product bug in the repo, and it invalidates the headline claim of `docs/DESIGN-REVIEW.md`.

Trace:

1. `App.OnStartup` constructs `MainWindow` before deciding whether to show the welcome (`IvySay/App.xaml.cs:17`).
2. `MainWindow`'s constructor calls `PinToBottomEdge` (`IvySay/MainWindow.xaml.cs:123`).
3. That calls `RememberPlacement`, which loads preferences and saves them (`IvySay/MainWindow.xaml.cs:1669-1681`). On a clean install this creates `%LOCALAPPDATA%\IvySay\preferences.json`.
4. Only after `window.Show()` does `App` test `File.Exists(...preferences.json)` as part of `FirstRun.IsWelcomeNeeded` (`IvySay/App.xaml.cs:29`).
5. The file now exists, so `IsWelcomeNeeded(keyExists: false, preferencesExist: true, ...)` returns **false** (`IvySay/FirstRun.cs:17-18`).
6. `MainWindow`'s `Loaded` handler independently opens Settings when no key exists (`IvySay/MainWindow.xaml.cs:184`), which is exactly the pre-redesign behaviour the welcome screen was meant to replace.

So a brand-new user is dropped into the five-tab Settings page, not the one-screen welcome. The `FirstRunTests` only test the pure predicate; no test launches a clean install and asserts that the welcome window is visible. The UI smoke test constructs `WelcomeWindow` directly (`IvySay.UiSmoke/Program.cs:380`), which bypasses the startup decision entirely.

**Reproduce:** clear `%LOCALAPPDATA%\IvySay`, launch the installed app, observe Settings open and no welcome.

### 2. Onboarding tells the user to press a shortcut that is not bound

Even if the welcome window were reachable, it instructs the user to "press the key above Tab" (`IvySay/WelcomeWindow.xaml:33`, `IvySay/WelcomeWindow.xaml.cs:41-44`) or falls back to "Win + Alt + Space" (`IvySay/WelcomeWindow.xaml.cs:44`).

The shipped dictation shortcut is **unset**, by design: `Preferences.Shortcut` defaults to `""`, `ShortcutBinding.From` maps that to `None`, and `MainWindow` reports "Set your shortcut" (`IvySay/MainWindow.xaml.cs:326-329`). The UI smoke test asserts the button says "Not set" (`IvySay.UiSmoke/Program.cs:140`).

The Settings page makes the contradiction worse: a hardcoded hint says **"Key above Tab. No conflict detected."** (`IvySay/SettingsView.xaml:50`) beside a button that reads "Not set". The "no conflict detected" claim is static, not the result of a check.

The user follows onboarding, presses the backtick key, and either triggers the undo shortcut (see below) or nothing happens. Their first experience of the product is that it does not work.

### 3. The global undo shortcut is a bare backtick key

`ShortcutBinding.DefaultKey = 0xC0` (VK_OEM_3, the key above Tab) with `DefaultModifiers = 0` (`IvySay/ShortcutBinding.cs:9-10`). `Preferences.UndoShortcutKey` defaults to it, and `MainWindow` registers it globally at startup (`IvySay/MainWindow.xaml.cs:322-323`).

If Windows accepts that registration, every backtick typed anywhere is consumed by Ivy Say. That breaks Markdown, code, shell commands, and any app where `` ` `` is a character. If Windows refuses it, undo is silently unavailable — there is no user-facing explanation of a failed undo-hotkey registration.

A global product should not claim a bare punctuation key. This is a developer-first decision leaking into a consumer product.

### 4. Saving Settings loses preferences

`SettingsView` saves by constructing a **new** `Preferences` object (`IvySay/SettingsView.xaml.cs:308`) instead of mutating the loaded one. Everything not explicitly copied is reset to its default, including:

- `PillAnchorX` — the bar's remembered position. Drag the Bud somewhere, change any setting, relaunch: it is back in the middle.
- `ReviewOfferSeen` — the app can offer review mode again after a recovery, despite the design promise that it never asks twice.
- `WelcomeSeen` — a one-time flag that becomes false again.

Any future preference added will be silently dropped by this save path unless someone remembers to add it to the initializer. This is a data-loss bug in the one screen users visit to change their setup.

**Fix shape:** load the existing `Preferences`, assign fields, save. Add a reflection-based round-trip test that every public settable property survives a save.

### 5. The binary and installer are unsigned, and there is no trust surface

`docs/SECURITY-AUDIT.md:132` calls this "the largest remaining real risk"; `docs/UPDATES.md:17` repeats that SmartScreen will warn. `README.md` says not to ship the installer to customers until it is tested and code-signed. `installer/IvySay.iss` contains no EULA, privacy policy, publisher URL, support URL, or Authenticode step.

A stranger downloading this gets "Windows protected your PC — unknown publisher". Most will stop. Those who continue have no privacy policy, no terms, no company identity, and no way to verify the download beyond a GitHub release page.

### 6. The front door is a Groq API-key signup

The first thing the welcome window asks for is a Groq key, with the only help being "Get one free at console.groq.com" (`IvySay/WelcomeWindow.xaml:42`). To get one, a user must create a developer account, navigate a console, create an API key, understand model access, and trust a third party with audio. Competitors give a working free tier in one install.

This is the single largest conversion drop after signing. It also shifts cost and billing complexity to the customer and makes the product unusable when Groq is unavailable.

### 7. Startup with Windows is forced and re-adds itself

`MainWindow` writes the per-user Run entry on every launch (`IvySay/MainWindow.xaml.cs:318-320`), `ProductDefaults.StartOnLogin` is `true`, and there is no Settings switch. The README says so explicitly (`README.md:76`) and explains that Task Manager's disable is overridden the next time the app is started deliberately.

For a consumer app this is intrusive; for enterprise procurement it is a blocker. It also contradicts the "nothing to set up, no account" trust story: the app claims to stay out of the way while installing itself into sign-in.

### 8. There is no support loop

- `CrashGuard` shows exception **type names only**, once per run (`IvySay/CrashGuard.cs`), by deliberate privacy design.
- There are no rotated logs, no timing history, no "copy diagnostics" action, no crash upload, no feedback form, no status page.
- `AutomaticUpdates.LastProblem` is a good start, but it is a single string in Settings, not a support artifact.
- The only way to report a problem is to find the GitHub repo and write an issue, which most customers will not do.

With no telemetry and no diagnostics, the team cannot see activation, first-dictation failure rates, crash-free sessions, or where users abandon. Every support case becomes an interview.

### 9. The only permanent UI is a 48 × 16 px target

The resting Bud is `Width="48" Height="16"` (`IvySay/MainWindow.xaml:17`). It is topmost, borderless, has no visible label or affordance, and its menu is right-click only. The design review calls it "10 px tall at rest" and argues every pixel is load-bearing, but a 16 px-high target is far below the 44 px touch/pointer baseline and hard to hit with a mouse, let alone a trackpad or accessibility pointer.

For a product whose entire discovery model is "the bar is there", the bar has to be findable. It also has no screen-reader live region, no keyboard focus path, and no first-run coach mark.

### 10. Hard product limits that competitors do not have

- **Two minutes maximum.** `AudioRecorder.MaxBytes` caps at 120 seconds and throws "Recording exceeded the two-minute limit" (`IvySay/AudioRecorder.cs:17,270`), with a 115-second auto-stop.
- **Internet only.** Groq is the only provider; there is no local model, no offline mode, and no queue-and-retry.
- **Four language options.** Auto, English, Hindi, Punjabi (`IvySay/SettingsView.xaml:73-80`). Whisper supports far more; competitors advertise 100+.
- **No streaming audio.** Text is applied only after the full AI response; the README explicitly says sub-450 ms cannot be guaranteed.
- **Windows x64 only.** No ARM64 build, no Mac, no Linux, no mobile.

---

## The 20 highest-leverage improvements

Ordered by customer impact. Effort: **S** < 1 week, **M** 1–3 weeks, **L** 1–2 months, **XL** a quarter or more.

### P0 — do not put this in front of customers without these

#### 1. Rebuild first run as one working path, and test it end-to-end — S
**What:** decide the welcome before `MainWindow` can write preferences (or use an explicit `onboarding.json` marker); remove the `preferencesExist` heuristic; make the screen a real 3-step flow: key → shortcut picker with a live key test → practice dictation in the app. Make the progress dots reflect actual steps (today they show six dots and "Step 5" with no steps 1–4: `IvySay/WelcomeWindow.xaml:15-33`). Add a clean-`LOCALAPPDATA` integration test that asserts the welcome is visible and Settings is not open behind it.

**Why:** This is the front door, and it is currently locked. It is also the clearest example of why the existing pure-function test was not enough.

#### 2. Ship safe defaults and stop hijacking the backtick — S
**What:** bind a default dictation shortcut with modifiers (e.g. `Ctrl+Alt+Space`) during onboarding, or require the user to choose one before the first dictation. Replace the bare-backtick undo with `Ctrl+Alt+Z` or a scoped, 60-second undo that only registers after an insertion. Never register a bare punctuation key globally. Replace the hardcoded "Key above Tab. No conflict detected." with live status from the actual registration result.

**Why:** The first instruction must work. A global bare backtick breaks normal typing; a silent registration failure makes undo unreliable.

#### 3. Remove the Groq key from the critical path — L
**What:** offer a working free tier without a developer-console signup. Options, in order of customer friendliness:
1. Ivy Say-hosted proxy with anonymous device credits and a transparent paid plan.
2. A one-click Groq device/OAuth flow that creates or links a key for the user.
3. A bundled trial with a hard usage cap, then BYO key in Advanced.

Keep BYO key for developers and privacy purists; do not make it the default. Add a usage meter, cost estimate, and a clear "what leaves your PC" panel.

**Why:** This is the biggest conversion cliff, the biggest support burden, and the reason the product has no revenue path. Competitors ask for an account, not an API console.

#### 4. Sign the installer and build a trust surface — M
**What:** Authenticode-sign the EXE and installer (OV or EV), sign update metadata (already done), publish SHA-256 checksums and a short SBOM, add a real download page, privacy policy, terms, security page, and support contact. Publish to winget and the Microsoft Store. Put the publisher name in the installer and the Add/Remove Programs entry.

**Why:** SmartScreen is the first reviewer every customer meets. Without publisher identity, none of the privacy engineering is verifiable and enterprise buyers cannot proceed.

#### 5. Make preference saves lossless — S
**What:** stop constructing `new Preferences` in the save path (`IvySay/SettingsView.xaml.cs:308`); load, mutate, save. Add a round-trip test that every public settable property survives a save, including `PillAnchorX`, `WelcomeSeen`, `ReviewOfferSeen` and future fields.

**Why:** It silently breaks two advertised behaviours (remembered bar position, one-time offer) and is a trap for every future setting.

#### 6. Make startup with Windows opt-in — S
**What:** add a "Start with Windows" switch in Start here, default it to off for new installs (or ask once during onboarding), and stop re-adding the Run entry after the user disables it in Task Manager. Keep the status line that reports when Windows blocks startup.

**Why:** Forced auto-start is a trust and procurement problem, and it contradicts the "nothing to set up" story. A dictation utility should not install itself into sign-in without consent.

#### 7. Make the Bud discoverable, hittable and accessible — M
**What:** keep the visual 16 px but give it an invisible hit area of at least 44 px; show a one-time coach mark/pointer on first run; add a hover label ("Ivy Say — right-click for menu" or a small `⋯` affordance); make the pill reachable by keyboard and expose state through a screen-reader live region; support 200% scaling and high-contrast palettes; add visible focus rings to all custom controls.

**Why:** The only permanent UI is currently a 48 × 16 px unlabeled target. If users cannot find it, every other feature is hidden.

#### 8. Add a real support and diagnostics loop — M
**What:** a "Help & diagnostics" page with:
- Copy diagnostics: version, build commit, Windows build, mic name, last 20 state transitions and timings (redacted).
- Report a problem: prefilled GitHub issue or email with the diagnostics attached.
- Local rotating logs with privacy redaction, off by default or opt-in.
- Anonymous, opt-in crash reports and a small activation funnel (install → key → first dictation → D7).
- A status page link for Groq/update outages.

**Why:** Privacy-first does not have to mean support-blind. Right now a customer with a failure has no artifact to send and the team has no signal.

### P1 — make it feel effortless

#### 9. Expand language coverage and localize the UI — L
**What:** 25+ speech languages in a searchable picker with recent languages, per-app language, script/RTL support and code-switching (Hinglish, Spanglish). Localize the UI into the top 8 languages; externalize strings instead of hardcoding English in XAML and C#.

**Why:** Four options versus 100+ is a market-defining gap, and the app's existing Hindi/Punjabi focus is a real differentiator that should be expanded, not capped.

#### 10. Add a local/offline engine and provider choice — L
**What:** bundle a local Whisper/ONNX or Windows AI model for offline dictation, auto-fall back when the network or Groq fails, and let the user choose "local only", "cloud", or "auto". Queue audio locally and retry when connectivity returns. Show the active engine in the pill and diagnostics.

**Why:** Internet-only means no dictation on planes, trains, secure networks or during Groq outages. Local-first is also the strongest privacy claim available and the one Superwhisper uses to win.

#### 11. Remove the two-minute wall with a continuous mode — M
**What:** remove the hard 2-minute cap; support 30+ minute sessions with VAD-based segmentation, pause/resume, and a "keep listening" control. Reuse the existing chunked transcription path and show memory/disk safeguards. Keep a short-dictation fast path.

**Why:** 115-second auto-stop is a hard wall for notes, emails, brain dumps and meetings. It is the first limitation a reviewer will hit.

#### 12. Cut perceived latency with pre-roll and a safe streaming preview — M
**What:** hold a 300–500 ms ring buffer before "listening" so the first phoneme is never clipped; start transcription earlier; stream preview text into the pill with an explicit "not inserted yet" state; commit atomically when complete, with one-click undo. Measure p50/p95 end-to-end and expose it in diagnostics.

**Why:** The product currently waits for the entire AI response before typing. Perceived latency, not raw model speed, is what makes dictation feel magical.

#### 13. Consolidate Settings and Garden into one information architecture — M
**What:** one canonical surface per setting. Today corrections, vocabulary and phrases are editable in both the Garden's **Your words** page (`IvySay/GardenWindow.xaml:209-310`) and Settings' **My words** tab (`IvySay/SettingsView.xaml:214-309`), with different copy. Make Garden pages link into Settings, or move the editors wholly into one place. Add settings search and "reset this section". Remove stale labels:
- "Session recovery" in the pill menu vs "Get last text back" in the tray (`IvySay/MainWindow.xaml:37`, `IvySay/NotificationArea.cs:43`).
- "Formatting style" vs "Tone of the tidy-up".
- `Ctrl+,` shown in the pill menu but only handled inside the Garden window (`IvySay/GardenWindow.xaml.cs:662`).

**Why:** The design review's plain-language pass is strong, but the duplicate surfaces and stale strings make the product feel less finished than it is.

#### 14. Promote Command Mode from hidden feature to hero — M
**What:** rename it to something a person would say ("Rewrite selection" or "Ask Ivy"), bind a default shortcut, show a small selection bubble when text is highlighted, and preview the rewrite as a diff with Accept / Try again / Discard. Add per-app styles, translation and tone presets. Keep the existing safety checks.

**Why:** It is the highest-value differentiated feature in the app and is unbound by default and buried in a settings row. Competitors charge for this.

**Status: shipped as Ask Ivy.** It is bound to `Ctrl + Alt + R`, the selection bubble is on by default, and the preview shows a word-level diff with Accept, Try again, Discard, five tone presets, translation and a press-Enter notice. The flow reuses the existing focus, terminal, password, selection and insertion checks; per-app style hints come from the existing learned-style store when that switch is on. Manual microphone/desktop acceptance remains outstanding.

#### 15. Close the correction loop and build Dictionary 2.0 — M
**What:** after insertion, show a small "Heard / Wrote" card with one-click edit and "remember this". Make on-device learning opt-in but genuinely automatic, with a review queue; add import/export and a larger vocabulary budget (the current prompt hints cap at 160 characters; the vocabulary box caps at 1,000). Keep corrections local and encrypted.

**Why:** Names and jargon are where every dictation product wins or loses. The current learning is heuristic, opt-in, and limited; competitors make the dictionary a first-class, shareable asset.

#### 16. Add privacy controls that are visible, not just documented — M
**What:** per-app allow/deny lists (banking, password managers, health, private browsing), pause for 15 minutes / 1 hour / until tomorrow, a visible mic-in-use indicator, a data dashboard showing exactly what is sent to Groq and when, and a one-click delete-all. Make the always-on nearby-text excerpt opt-in (currently `UseNearbyText` and `ShareNearbyText` are pinned true and sent to Groq).

**Why:** "It reads up to 256 characters near your cursor and sends them to Groq" is a big trust ask. Users need a switch and a visible boundary, especially in regulated work.

#### 17. Snippets/templates 2.0 — M
**What:** replace the single `say = text` textarea with a proper library: folders/tags, search, variables (date, clipboard, name, app), per-app snippets, import/export, and optional team sharing. Keep the privacy property that snippet bodies never leave the device.

**Why:** Snippets are a daily-use retention feature in every competitor. A raw textarea is a developer tool, not a customer feature.

### P2 — differentiate and scale

#### 18. Encrypt and optionally sync Notes — M
**What:** encrypt note files at rest with DPAPI (or a user passphrase), add optional end-to-end encrypted sync, and expose Markdown export. Today notes are plaintext and the README warns "Do not keep secrets in notes" — which directly undercuts the privacy positioning.

**Why:** Notes are a genuine differentiator if they are private and portable. Right now they are the least private surface in the app.

#### 19. Add a mobile companion and cross-device sync — XL
**What:** start with an iOS keyboard/share-sheet and an Android keyboard, sync dictionary/snippets/settings end-to-end encrypted, and add desktop↔phone handoff. Do not require an account for desktop use; make sync an optional encrypted vault.

**Why:** Every major competitor is multi-platform. Windows-only caps the addressable market and makes the product a companion rather than a daily habit.

#### 20. Modernize delivery and update infrastructure — L
**What:** ARM64 build, winget and Microsoft Store packages, delta updates, staged rollout, rollback, in-app "What's new", an offline installer, and a configurable update endpoint rather than a hardcoded repo URL (`IvySay/AutomaticUpdates.cs:21`). Add an enterprise MSI/GPO path if teams are on the roadmap.

**Why:** The current updater is a full ~200 MB installer from one GitHub repo, unsigned, with no rollback and no staged rollout. That is fragile for customers and risky for the team.

---

## Competitive position (December 2026)

| | **Ivy Say** | **Wispr Flow** | **Superwhisper** | **Aqua Voice** |
|---|---|---|---|---|
| Platforms | Windows 10/11 x64 | Mac, Windows, iOS, Android | Mac, Windows, Linux, iOS, Android | Mac, Windows, iOS, Android |
| Processing | Groq cloud only | Cloud only | Local + cloud + BYO key | Cloud |
| Offline | No | No | Yes | Varies by platform/mode |
| Languages | Auto, English, Hindi, Punjabi | 100+ | Many (Whisper family and others) | Many |
| Pricing | BYO Groq usage; no app price | Free weekly allowance; Pro $15/user/mo or $144/yr | Free local; $8.49/mo, $84.99/yr or $249.99 lifetime | Free starter words; Pro ~$12/mo, ~$10/mo annual |
| Setup | Groq account + API key | Account, no card for free | App + optional local model | Account |
| Teams / compliance | None | Pro/Growth/Enterprise, SSO, HIPAA on higher tiers | Teams, SOC 2, HIPAA, SSO | Business, SOC 2, HIPAA |
| Max dictation | 2-minute hard cap | Long / unlimited on Pro | Long / unlimited | Long / unlimited |
| Distinctive strength | No account, encrypted, notes/Garden, design | 100+ languages, mobile, notetaker | Local-first, lifetime licence, model choice | Speed, command mode |

Sources: Wispr Flow plans and product page; Superwhisper comparison pages; PeakFlow and LumeVoice comparisons (checked December 2026). Prices and plan details change; verify before quoting publicly.

**Where Ivy Say can win:** no-account privacy, transparent bring-your-own-key cost, local-first notes, a distinctive Windows-native design, and a more careful insertion/recovery model than most competitors. **Where it currently loses:** install trust, time-to-first-dictation, languages, offline, mobile, support and teams.

The strategic tension to resolve: **"no account" is a differentiator, but it is currently used as an excuse not to build onboarding, support, billing or sync.** Make the account optional, not absent. Anonymous device credits can preserve the privacy story while removing the Groq console from the front door.

---

## 90-day plan

### Weeks 1–2: stop the bleeding
- Fix #1, #2, #5 and #6.
- Add the clean-install integration test and the preferences round-trip test.
- Sign the installer and EXE; add privacy policy, terms and support links to the installer and app.
- Add "Copy diagnostics" and a prefilled report path.
- Publish a one-page download site with checksums.

### Weeks 3–6: make the first ten minutes excellent
- Replace the Groq key with a managed free tier / device flow (#3).
- Rebuild onboarding as a 3-step, live-tested flow (#1) with mic and shortcut tests.
- Redesign the Bud hit target and add the coach mark (#7).
- Consolidate Settings/Garden and purge stale copy (#13).
- Add per-app privacy controls and a visible mic indicator (#16).
- Instrument an opt-in activation funnel: install → key → shortcut → first dictation → D7.

### Weeks 7–12: differentiate
- Language expansion and UI localization (#9).
- Local/offline engine and provider choice (#10).
- Long-form/continuous dictation (#11).
- Command Mode as **Ask Ivy** (#14) — shipped; manual desktop acceptance remains.
- Dictionary 2.0 and correction loop (#15).
- Encrypted notes (#18).
- ARM64 + winget/Store + delta updates (#20).

### Definition of customer-ready
- Signed installer and binary, publisher identity visible, privacy policy and terms linked in-app and in the installer.
- A new user reaches a successful first dictation in **under 90 seconds**, without visiting a developer console.
- First-dictation success rate **> 85%** (measured, not guessed).
- Crash-free sessions **> 99.5%**, with opt-in reporting.
- p95 end-to-end latency **< 1.5 s** for a short dictation on a normal connection.
- Offline fallback works; 10+ languages; accessible at 200% scaling and with Narrator.
- In-app support path, uninstall data choice, and a public status page.

---

## What to keep, and what not to do

**Keep:** no-account desktop use, DPAPI encryption, history off by default, no clipboard insertion, focus verification, no shell execution, Markdown notes, the Bud/Garden design language, plain-language copy, model fallback and recovery.

**Do not:** add telemetry without consent; make the account mandatory for desktop; add a wake word or always-listening mode before the privacy controls exist; chase meetings/notetaker features before the core dictation loop is excellent; expand to Mac/Linux before Windows activation is fixed.

**Parking lot (not in the 20 because they follow product-market fit):** meeting notetaker, team workspace and admin, SSO/SCIM, HIPAA/BAA, audit logs, browser extension, Mac/Linux, wake word, speaker diarization, billing/affiliate program.

---

## Verification caveats

- This review is **static**. The WPF app and the 383 test cases were not executed in this Linux environment; Windows-only code paths were traced by reading the source.
- The clean-install welcome failure and the preferences-loss bug are deterministic from the code but should be confirmed on a clean Windows 10/11 VM before being filed as release blockers.
- Competitor facts are from vendor and third-party pages checked in December 2026; pricing and plan limits change frequently.
- The review does not evaluate real-world transcription accuracy, microphone behaviour, insertion compatibility across target apps, or accessibility with a screen reader. Those require the manual checklist in `docs/TESTING.md` on real hardware.
