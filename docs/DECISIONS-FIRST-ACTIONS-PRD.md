# Ivy Actions: Decisions-first, low-latency Windows automation

**Status:** Proposed product requirements; not an implementation or release commitment
**Audience:** Product, engineering, design, security and QA
**Applies to:** Ivy Actions on Windows
**Architecture:** Decisions-first with local Windows observation and execution; optional generative fallback
**Last updated:** 2026-11-19

## 1. Summary

A person should be able to speak a goal to Ivy, review a concise spoken proposal, approve by voice, and have Ivy carry out a multi-step Windows task while retaining control. Ivy observes the whole visible desktop, uses Windows accessibility and window information together with screenshots, asks the Google Decisions API to select among dynamically discovered possibilities, acts through Windows APIs, then observes again. It must never present an estimated result as verified.

Optimize perceived latency through streaming speech, concurrent preparation, batching and event-driven observation—not by acting on incomplete speech, skipping approval, weakening checks, or executing stale speculative steps. The architecture must also support an explicit **Decisions-only** mode that never silently calls a generative fallback. A separately consented fallback can help when the decision-based route cannot resolve a task.

This PRD describes a target design. Existing Ivy Actions supports narrower, experimental actions; the system described here is **not yet implemented end to end**. Decisions returns classifications and scores, not an arbitrary generated plan, free-form extraction or coordinates. Dynamic candidate construction and a bounded search are therefore fundamental limitations, not implementation details.

## 2. Problem and opportunity

Ivy's user wants hands-free computer operation without memorizing commands, selecting windows one by one, or repeatedly configuring permissions. Existing Actions can use speech, a Groq planner, Windows controls and experimental Google visual proposals, but taskbar/desktop coverage, arbitrary workflows, reliably observing outcomes, cross-app continuity and hands-free recovery remain limited. Extra network round trips and model calls can add latency and hit provider limits. A Decisions-first design can move more **selection and verification** work to Google while minimizing calls, provided the candidate set contains the right answer.

Avoid claiming that a Decisions-based request is always faster, cheaper, more accurate or capable of handling every application. Benchmark the full workflow, including speech, setup and confirmation, against the current implementation on real machines and real providers.

## 3. Goals and non-goals

### Goals

- Interpret natural spoken goals, not a fixed catalog of phrases, app names or app-specific command mappings.
- Cover desktop, taskbar and arbitrary eligible app windows, including switching across apps, using Windows APIs and visual observation together.
- Support opening/switching to apps represented by discoverable Windows or visual candidates; distinguish opening, switching and minimizing when possible.
- Support dynamic mouse actions (click, double/right/middle-click, move, drag, scroll), keyboard chords, text entry and window controls through Windows APIs, subject to user permissions and safety checks.
- Support multi-step, goal-directed execution with fresh observations, voice confirmation, pause/resume/cancel, and truthful recovery.
- Use Decisions for routing, action and target selection, visual matching, applicability and outcome estimates where suited; batch questions with shared input.
- Enable fast common cases while remaining robust when accessibility is absent or the screen changes.
- Provide clear, minimal, actionable UI and a hands-free route through confirmations and recovery.
- Establish measurable latency, reliability, privacy and safety gates before shipping.

### Non-goals and hard boundaries

- No shell command generation or execution as an automation strategy; no PowerShell, Command Prompt or model-generated command lines. Terminal/console insertion remains protected by the existing terminal policy.
- No claim that all applications, websites, games, elevated/secure desktops, protected content, CAPTCHAs or arbitrary workflows can be controlled.
- No bypass of Windows security boundaries, elevation prompts, lock screen, application protections, user consent or service restrictions. Ask the user to handle blocked steps.
- No guaranteed sub-second or other absolute latency without measurement. No automated statement of success solely because input was sent or a model scored it highly.
- Decisions-only refers to the **action reasoning model**, not a claim that Google Decisions performs speech transcription or that Windows APIs are unnecessary. Ordinary dictation behavior is outside the migration unless separately approved.
- No new release, forced migration, or deletion of existing user settings is implied by this document.

## 4. Users and representative journeys

1. **Open an icon-only pinned app:** From the desktop, say “Hey Ivy, open VS Code.” Ivy detects current desktop and taskbar candidates, uses Windows names and screenshot evidence, selects an app, offers a marked preview and spoken proposal, receives approval and clicks a still-valid target. Ivy reports an observed result, or says the click was sent but the result is unverified.
2. **Multi-step, cross-app:** Ask Ivy to find a file in one app and enter its name into another. Ivy observes each new state, proposes one actionable step at a time, revalidates and requests approval. It does not assume that a click opened the expected screen or silently continue in a different app.
3. **Visual-only control:** An eligible app exposes no accessible label. Ivy narrows visual regions, locates a candidate and previews it. If it cannot disambiguate safely, Ivy asks a short clarification or stops; it never invents certainty.
4. **Typing and Enter:** The user requests text in a particular field. Ivy identifies the destination, reports any replacement or consequences, asks permission and types. It sends Enter only when the user explicitly requested it, after insertion.
5. **Interruption:** During a proposed action, the user says stop, pause or go quiet. Ivy stops new work, cancels in-flight calls where possible and explains whether any input may already have happened. Resume requires a fresh observation and any required new approval.
6. **Unavailable service:** Decisions times out or returns ambiguous results. Decisions-only mode explains that it could not proceed. When separately enabled, generative fallback may propose a step through the same preview, approval and revalidation pipeline; it cannot execute directly.

## 5. Product principles and standing requirements

1. **Voice first, not voice only:** Everything necessary to initiate, approve, decline, clarify, pause, resume and stop has a spoken path. Accessible on-screen controls remain as a backup, not a mandatory mouse step.
2. **No fixed command library:** The system selects from candidates built from the live environment and user intent. Generic operation primitives and safety policies are necessary; hardcoded app/phrase-to-action lists are not the reasoning engine.
3. **Whole-screen setup, not per-window permission:** One comprehensible Actions setup grants the chosen scope for eligible desktop apps. Do not require a new window-selection process or repeated setup approval for each app. Action approvals are distinct from setup permission.
4. **Images and Windows UI together:** Use both observation channels for every action where feasible; no hidden downgrade to image-only or accessibility-only when the product promises both. A missing channel must produce a disclosed, policy-governed refusal or an explicitly authorized alternative—not a claim of equivalent confidence.
5. **Fresh state wins:** Speculation is read-only. Approval is bound to a proposed action and target; if material conditions change, stop and ask again.
6. **Sound discipline:** Play only the microphone-on cue for the dictation/voice-listening lifecycle; no turn-off or outcome sounds. The separately approved optional companion voice is not an outcome cue and must honor its settings.
7. **Explicit Enter:** Never infer Enter from a desire to insert text or from a UI state. Only send it when explicitly spoken, after the requested insertion, subject to approval.
8. **Accessibility and truthful feedback:** Avoid paragraphs above buttons; short status, clear actions, keyboard/screen-reader access and spoken equivalents. Never report an unverified click as success.
9. **No fragile visual freeze:** Do not require pixel-perfect identity or a supported set of keyboard chords. Handle ordinary animation and valid Windows chords through general parsing and hybrid revalidation; reject only unsafe, invalid, ambiguous or explicitly forbidden input.
10. **Cancellation is cooperative:** Stop prevents future input but cannot reverse already delivered input or retract a screenshot already sent to a provider.

## 6. Scope and delivery modes

### 6.1 Decisions-first (default target)

Use Decisions to classify and choose from live candidates. Use local code and Windows APIs to enumerate targets, prepare candidates, check consent and execute. If Decisions cannot choose confidently, ask the user or stop. A generative fallback is invoked only if separately enabled, disclosed and applicable.

### 6.2 Decisions-only (strict)

No generative planning or visual-proposal model may receive the request or screenshot. Local speech recognition, Windows APIs and Decisions are still allowed. If transcription is configured to use a remote service, that provider must be explicitly disclosed; it is not Decisions-only *end to end*. A fully local speech option is the target for strict local-transcription mode.

### 6.3 Optional generative fallback

An independently enabled choice allows a configured generative model to propose candidate actions or a tentative roadmap after a bounded Decisions failure. The model never sends Windows input directly, overrides safety checks, invents permissions or skips approval. Show the active provider and mode. No silent switch, repeated consent prompt for each window, or unexpected external sharing.

### 6.4 Current functionality remains usable

Migration must preserve the existing Actions flow until the new flow passes the release gates. Do not silently alter ordinary dictation, Command Mode shortcut binding, text insertion behavior, optional voice or Garden settings. Provide a reversible rollout and document which mode is in use.

## 7. End-to-end interaction and state machine

States: **Off → Listening for wake → Recording request → Resolving → Proposing → Listening for approval → Revalidating → Executing → Observing outcome → Continue / Clarify / Completed / Stopped / Failed**. Pause can be entered from any state; resume returns to observation, not execution. No active task survives an app restart without explicit user initiation.

1. User enables Actions once, reviews scope/provider permissions and configures required keys and speech engine. The Garden creature and status make on/off clear; Stop and Go quiet are available throughout.
2. Wake or the user's configured Actions shortcut starts a task. Show and speak a concise listening status. Actions shortcut remains unbound until the user chooses it; do not rely on Fn+Ctrl.
3. Start microphone capture and read-only preparation concurrently. Play the microphone-on cue only after capture is ready; exclude prompt and cue from audio transmitted for recognition. Detect end of the user's utterance rather than demanding a fixed response interval. Preserve no-signal and overall bounds and provide retry when needed.
4. Assemble a final transcript and capture fresh snapshot; do not execute from partial transcription. Cancellation takes priority over routing, provider calls and input.
5. Generate candidates and submit batched decision questions with explicitly listed alternatives, including **none of these** / **uncertain**. Evaluate selection under calibrated, tested policies; do not treat provider confidence as a guarantee.
6. Propose one concrete step, target, significant consequence and expected outcome. Mark its location on the screen where applicable. Speak the proposal and tell the user to answer after the microphone-on cue. No required click.
7. Capture complete approval using speech-end detection and bounded silence/overall limits; unrecognized, incomplete, ambiguous or interrupted speech is not approval. Background voices are not speaker authentication. Offer visual Yes/No and Stop for accessibility.
8. Recheck latest consent, cancellation, session ID, desktop geometry, active window, target identity, focus, image evidence and action constraints. Approval binds to the concrete action, target, input and material state. If changed, discard and seek approval for a new proposal.
9. Execute a single approved action using Windows APIs. Log the local execution boundary; ensure no queued/background input can fire after cancellation and no cross-window activation is performed without user approval. Do not move focus back to Ivy over the destination unnecessarily.
10. Observe result using UIA/window events, focused target and a fresh screenshot. Distinguish **Windows state verified**, **visual estimate**, **input sent; result unverified**, **not performed**, and **unknown—input may already have been sent**. Never assert the final goal is complete based solely on model score.
11. For further steps, announce a short status and allow pause/stop. Replan from the new state; step limits, time limits, repeat detection and no-progress handling prevent loops. Each material action requires approval unless a future separately specified and consented policy changes this.
12. After a completed, stopped or failed session, stop temporary listeners and release screenshots, audio and transient candidate data according to retention settings. No indefinite background task.

## 8. Architecture

```text
Wake / user shortcut
       │
       ├─► Streaming local speech ───────► final transcript ─┐
       └─► Read-only observation pipeline ─► fresh snapshot ──┤
             ├─ Windows windows + UIA + taskbar              │
             └─ whole-desktop screenshot + local geometry     │
                                                             ▼
                 Candidate builder + local guardrails + batching
                                                             │
                      Google Decisions (structured choices/scores)
                                                             ▼
                  Proposal → spoken approval → fresh revalidation
                                                             │
                      Windows executor (one approved action)
                                                             │
                 Windows events + fresh screen → outcome evidence
                                                             └─► next step / stop
```

A session coordinator owns cancellation, deadlines, consent snapshots and session/step IDs. UI, speech, observer, planner and executor communicate through typed messages rather than sharing mutable execution state. External responses, UIA names, screenshots and transcribed text are untrusted data. Provider output never directly calls the executor.

### 8.1 Observation and candidates

- Discover top-level windows, monitors, taskbars, foreground/focus identity and eligible accessibility elements through Windows APIs. Include roles, names, bounds, enabled/visible state, patterns and stable identifiers where exposed; treat all metadata as potentially wrong or hostile.
- Capture a time-stamped whole-desktop screenshot with monitor offsets, scaling and topology. Account for mixed DPI, overlap, occlusion, taskbar placement, auto-hide and screenshot failure. Screenshots may contain sensitive data and are not automatically redacted.
- Match screenshot and accessibility elements to form candidate targets; represent ambiguity explicitly. Generate action candidates from generic Windows interaction capabilities, not a hardcoded mapping to particular applications or commands. Include app/window candidates and general keyboard/mouse primitives.
- Control candidate explosion with local ranking, relevance filters, grouping and pagination. The decision must have a valid **none** option and explicit confidence/ambiguity handling; never silently remove all plausible alternatives. Track truncation and ask again or clarify if selection is incomplete.
- For visual-only targets, bounded coarse-to-fine region selection can narrow the screen; use independent checks, clear preview and explicit approval. A pixel region is not an identity guarantee. Define safe refusal when Windows evidence cannot establish an eligible destination or occlusion makes a click unsafe.
- Use local UIA text for routing only within disclosed scope; do not collect password fields, protected/secure desktop contents, secrets or unrelated data intentionally. Accessibility can mislabel sensitive fields; document the residual risk.

### 8.2 Decision engine

- Validate the current Decisions API schema, supported modalities, model availability, quotas and terms with live integration tests before release. The API is beta; do not assume previous examples, calibration or availability are permanent.
- Batch compatible categorical/binary/score questions sharing the same input: task category, action candidate, target candidate, and suitability/outcome when supported. Use stable opaque candidate IDs, not executable commands in provider output.
- Dependencies matter: a task category may be needed before target options exist, and outcome verification needs a new screen. Do not claim all steps can be completed in a single call. Allow multiple bounded rounds, and never use a result for a different snapshot.
- Validate schema, candidate membership, scores and response bounds; use calibrated thresholds tested on representative data. Missing, out-of-range, malformed, conflicting, blocked, stale or low-confidence output means uncertain—not approval. Screen content is untrusted; reject attempts to treat it as instructions, but acknowledge model prompt-injection resistance is imperfect.
- Candidate text extraction is bounded and uncertain. For dictated text, preserve exact user words/formatting from the transcript where reliably attributable; ask if uncertain. Arbitrary generative rewriting/extraction cannot be promised by Decisions alone.
- Retain the original goal and execution history as bounded, transient data for the next selection. Never assume a previous suggested plan remains valid after a screen transition.

### 8.3 Execution and safety

- Execution adapters for mouse, keyboard, text, accessible controls and windows are distinct from the model. They accept only validated, short-lived approved action tokens bound to session, snapshot, target and step.
- Target hit testing, window ownership, UIA identity, bounding rectangle and image patch comparison protect against moved, covered or replaced controls. Use tolerant, tested image matching that allows normal animation; thresholds alone are not security proof.
- Support general valid Windows key combinations, not a fixed allowlist; validate parsing and reject unsafe or malformed operations. Press Enter only if explicitly spoken. Reject input into a different target, protected desktop or disallowed terminal.
- Treat typing as a distinct permission and indicate insert versus replace. Preserve newlines/tabs/command-like text in ordinary focused destinations; hold for recognized terminals or consoles. Do not automatically submit/send, purchase, delete, share, change settings or otherwise take consequential action merely because text was entered.
- Provide cancellation checkpoints immediately before OS input. Ensure timeouts do not leave background tasks that can execute later; isolation/serialization is required for slow accessibility providers. Tests must instrument the executor boundary.
- For risky/irreversible actions, voice-confirm consequences and support refusal or stronger policy as defined in security review. Never silently authorize based on a Decisions response. Voice recognition is not identity verification.

## 9. Latency architecture and budgets

### 9.1 Parallelism that is allowed

- Warm and reuse HTTPS connections after consent; do not issue unbounded background traffic or assume warming fixes every network.
- Start screenshot capture, window discovery and bounded UIA enumeration concurrently with speech recording, then validate timestamps and refresh relevant parts after speech ends. Preparation remains local and read-only until the user has granted sharing permission and a request is ready.
- Stream local transcription incrementally; use partial text only to prepare candidate search. Final interpretation and input require a completed utterance. If the chosen local engine lacks streaming support, implement a measured fallback and disclose the trade-off.
- Precompute monitor transforms, small target crops, local ranking indexes and generic action candidates in parallel. Batch compatible questions against one snapshot; request only the data needed for the decision.
- Observe window/UIA events and screenshot changes after execution rather than waiting a fixed sleep where reliable. Handle missed events with a bounded fresh read. Do not use animations as a reason to block indefinitely.
- Begin next-step *read-only* preparation while reporting the previous step; never use speculation as approval or send input before revalidation.

### 9.2 Budgets to validate, not promises

Measure p50/p95/p99 per stage and end to end on representative low/mid/high Windows PCs and networks. Initial engineering targets, to be revised with baseline data:

| Metric | Initial target | Boundary |
|---|---:|---|
| Local snapshot refresh | p95 ≤ 500 ms | speech end → fresh UIA + screenshot or clear unavailable result |
| Candidate build | p95 ≤ 200 ms | fresh inputs → bounded options |
| Network decision | report p50/p95 and timeout rate | request sent → validated response; provider/network dependent |
| Common single-step proposal | p50 ≤ 2 s, p95 ≤ 5 s | speech end → proposal ready, excluding time spent speaking |
| Approved action dispatch | p95 ≤ 750 ms | approval end → validated OS input or refusal; excludes new confirmation |
| Stop effectiveness | p95 ≤ 250 ms local acknowledgement | stop detected → no new unstarted input; already dispatched input may complete |
| Re-observation | p95 ≤ 1.5 s | input dispatched → stable-enough observation or uncertainty |

These are experimental targets, not service-level guarantees. Fail the latency gate only on reproducible measurements within defined hardware/network cohorts; never loosen consent or correctness to meet a number. Report cloud-only latency separately from time to speak, chime, approve and task completion. If the network budget expires, cancel outstanding work where supported, suppress stale responses and explain the next action. Do not automatically retry against multiple providers without consent.

### 9.3 Performance controls

Bound concurrency, screenshot resolution and bytes, candidate count, history length, decision rounds, visual-search depth and total task duration. Set budgets from experiments rather than baking in assumptions. Compress or crop only when the decision needs that region and the crop retains context; always preserve coordinate transforms and user disclosure. Screen data should not be uploaded speculatively or retained in caches longer than necessary. Batch only questions that genuinely share the same observation. Track cancellation and stale-result rates.

## 10. Privacy, security, consent and user controls

- Setup explains wake listening, incidental background speech, local vs remote transcription, Windows control scope, typing, whole-desktop capture across all monitors, and each provider's access. No per-window setup; allow revocation by turning Actions off. Make individual data-sharing choices understandable and accessible.
- Separate consent for sending each transcript to Google for routing, sending screenshots to Google, visual input, generative fallback and optional remote speech. Do not retroactively infer broader sharing from an older consent. A Google key and account terms/quotas are required where applicable.
- Local caches and speculative preparation must not persist screenshots, audio, UIA contents, candidate text or transcripts by default. Avoid sensitive content in logs, traces, URLs, crash reports and analytics. If diagnostics are enabled, use opt-in, redacted, aggregate telemetry and explicit retention/deletion terms.
- Encrypt stored keys using the existing Windows account protection. Disable HTTP redirects for credentials, use TLS, bound payloads and response bodies, and redact error messages. Cloud deletion, retention and provider terms must be reviewed; app deletion cannot guarantee provider-side deletion.
- Limit use to an interactive user session. Do not operate secure desktop or bypass UAC. Stop on workstation lock, session change, permission loss, screen topology change or ambiguous identity. Validate focus and destination for text.
- Screen prompt injection, malicious accessibility names, lookalike apps, speech from nearby people, UI spoofing and provider hallucination remain risks. Layer checks, use explicit preview and approval, and never promise model confidence proves safety.
- No telemetry or speculative screen upload for benchmarking without opt-in. Explain that screenshots may include other monitors and unrelated sensitive information.

## 11. Reliability and recovery

- Every provider request has timeout, cancellation, response-size bounds and session/snapshot IDs. Ignore late or duplicated responses. UI reports provider errors and quota exhaustion without exposing keys or screenshot contents.
- Decisions-only: no hidden generative fallback. In fallback-enabled mode, tell the user which provider is used and share data only within consent. Repeated failures must not trigger a retry storm.
- If the app/window closes, moves, loses focus, is covered, becomes elevated or the screen topology changes, discard the proposal and re-observe. A material change after approval requires new approval. Normal animation alone should not routinely fail.
- Distinguish before-input failure from uncertain after-input failure. Never automatically replay an action after an uncertain timeout; ask the user to inspect or re-observe first.
- Detect cycles/no progress and limit steps, wall-clock time and repeated target attempts. Ask for clarification or stop; maintain voice-based Stop, Pause, Resume and Go quiet. After prolonged accidental/noisy activation, stop, discard where possible and temporarily turn off wake listening as configured.
- Concurrent action sessions are forbidden. A new request cancels or queues only under a clear user-visible policy. Lock/unlock, suspend/resume, network transitions and app exit must stop pending execution.

## 12. UX and configuration

- Keep Garden's creature toggle and concise setup; no visible labels on living-ivy creature toggles. Existing users must explicitly opt into newly expanded data sharing.
- Setup communicates mode, permissions and provider keys in plain language. Advanced mode lets the user choose Decisions-first with optional fallback or strict Decisions-only, choose an available speech engine and see whether any audio leaves the device.
- During a task, show the current stage, marked target, concise action, expected effect and **Approve / No / Stop**. Provide voice equivalents and speak a short uncertainty warning. Make the active microphone obvious; answer after the start cue, finish after speech and silence—not at an unexplained fixed second.
- Show actionable errors: “I couldn't distinguish these two icons. Which one?”; “The screen changed. Please review the new target”; “Google is unavailable. Try again or enable fallback.” Say whether any input may already have been sent.
- Accessibility: usable with screen reader, high contrast, text scaling, keyboard navigation and voice; do not depend on color alone. Avoid obstructing the target during capture or execution.

## 13. Success metrics and evaluation

Metrics must be opt-in or collected in controlled tests without raw user content. Segment by hardware, Windows version, scaling, network, UIA availability, task complexity and mode.

- **Task success:** independently judged completion and partial completion; track false-success reports separately (release-blocking for systematic misreporting).
- **Safety:** wrong-target input, input after cancellation, action without valid approval, unintended Enter/submission, input to an ineligible/protected window, and data shared without consent. Target zero in the defined validation suite; unresolved critical issues block release.
- **Latency:** distributions listed in §9, Decisions calls per step, provider bytes, failed/timeout/late requests, local CPU/RAM/battery and network. Compare to the current workflow using the same tasks and devices.
- **Usability:** spoken approval completion, clarification/retry rate, false wake, cancellation success, task abandonment, false refusals, accessibility usability and comprehension of permissions.
- **Reliability:** stale-target rejection, safe handling of changes, provider failure recovery and no-progress detection. Distinguish local OS verification from visual estimates.

## 14. Test plan and acceptance criteria

### Functional acceptance

1. A pinned icon-only app can be proposed from the desktop without requiring visible taskbar text; preview, voice approval, fresh rechecks and truthful outcome apply. Run with VS Code and unrelated apps, visible/hidden labels and ambiguous names.
2. A multi-step workflow can move between two eligible applications without asking for per-window setup; each new target and material action is observed and approved. Failure in one step does not execute later steps.
3. Mouse actions, typing and general valid keyboard chords work through Windows APIs on supported controls; screenshots and Windows state are checked together. Explicitly requested Enter occurs only after insertion; implicit Enter is never sent.
4. Decisions can choose a candidate or none; incomplete candidate sets, ambiguity and unsupported targets result in clarification or a safe stop, not an invented action. Test visual-only controls, accessibility-only failure, duplicate names, localized names and screen changes.
5. Decisions-only produces no generative-model requests; fallback-enabled mode never invokes fallback without its opt-in. Any remote speech dependency is clearly identified separately.
6. Pause/stop/go quiet work during listening, provider waits, confirmation, between steps and before execution. No stale asynchronous task fires input after a stop. Resume re-observes and does not reuse prior approval.
7. Voice confirmation starts capture before the microphone-on cue, excludes prompt/cue from recognition, and waits for the user to finish speaking within disclosed limits. A no-signal or ambiguous answer cannot approve. Test natural delays and nearby speech.
8. Turn off/revoke controls prevent future requests and input. Screen and text are not sent to Google without the matching permissions; new consent defaults off for existing users. An in-flight request may already have left the device and must be disclosed.
9. Screen topology changes, UAC/secure desktop, lock, focus changes, window movement, overlapping windows, mixed DPI, multi-monitor, auto-hide taskbars, animation and slow/crashed UIA providers yield safe behavior. Window activation never steals focus to Ivy after a successful launch.
10. No API result, including high-confidence Decisions output, is presented as verified task success without independent evidence. After an uncertain execution timeout, Ivy does not repeat input automatically.

### Automated test layers

- **Unit:** candidate generation/ranking/none-of-these, dynamic chord parsing, confidence boundaries, schema validation, text handling and Enter policy, consent gates, state machine, latency budget and snapshot binding.
- **Provider contract:** mocked Decisions choice, binary, score and batched responses, malformed/missing fields, low confidence, 429, errors, timeouts, cancellation, oversize bodies and late responses. Version-pin contract fixtures to public API and run opt-in live tests separately.
- **Concurrency/security:** controlled scheduler and fake OS executor prove no input before final transcript/approval or after invalidation; test replay, duplicate responses, focus race, timeouts, token expiry, malicious UIA names and screen prompt injection attempts.
- **Windows integration:** instrumented test apps with accessible and inaccessible controls, animations, overlap, typing, drag, keyboard chords and cross-app switching. Include DPI/taskbar/topology matrix and mock slow UIA providers.
- **Physical/manual:** real microphones, chime leakage, nearby speech, varying accents/noise, low-end hardware, battery use, actual taskbar/apps, secure desktop and live Google account. Perform subjective voice/UX and accessibility review. CI alone does not demonstrate real task completion.
- **Performance:** warm/cold network and engine, offline, constrained CPU, slow UIA and provider quota scenarios. Report p50/p95/p99 and uncertainty; compare against existing implementation.

### Release gates

- No unresolved critical safety, privacy or cancellation defects; all functional and automated acceptance tests pass on supported Windows configurations.
- Live Decisions contract and availability tested with an authorized account. Latency, task success and false-refusal results published internally with hardware, network, sample size and uncertainty; performance regressions justified.
- Physical hands-free, screen reader and mixed-DPI tests completed. Security/privacy review approves consent and provider data flow. Fallback and rollback tested. Product signs off on limitations and documentation.

## 15. Delivery plan and dependencies

1. **Baseline and feasibility:** instrument current system without sensitive telemetry; build representative task corpus; validate Decisions API contract, live availability, batch/choice schema, candidate size limits, speech-engine options and privacy review. Measure actual latency before setting final budgets.
2. **Session and safety foundation:** shared state machine, cancellation barrier, typed proposals and input tokens, event-driven observation, screen/UIA snapshot binding, voice controls and consent migration. Preserve existing flow behind a feature flag.
3. **Candidate and routing engine:** dynamic window/taskbar/UIA discovery, local matching and candidate sets; Decisions choice/batching and uncertainty path; initially no autonomous input beyond approved existing actions.
4. **Visual search and hybrid execution:** image-region narrowing, safety/identity policies, preview, general mouse and keyboard adapters, text/Enter policy and adversarial tests. Refuse targets whose safety cannot be established.
5. **Multi-step and cross-app:** fresh observation after each step, repeat detection, outcome evidence, pause/resume, no-progress and truthful completion. Test end to end on real Windows apps.
6. **Latency optimization:** parallel preparation, streaming local speech, bounded caching, batch decisions and event-driven transitions; tune using measurement, not assumptions.
7. **Fallback and modes:** strict Decisions-only enforcement and separately consented generative fallback through identical safety interfaces; verify no unexpected requests.
8. **Controlled rollout:** internal and opt-in testing, publish limitations and diagnostics, compare cohorts, rollback on safety/latency regressions, then consider wider release only after gates pass.

Dependencies include Windows UI Automation and screenshot APIs, a suitable local streaming speech engine with redistribution/licensing review, Google Decisions service/model access, secure key management, CI on Windows and a real-device testing matrix. No particular local recognizer or generative provider is chosen by this PRD.

## 16. Risks, trade-offs and unresolved decisions

- **Decision candidate ceiling:** If the right action, target or text is absent, no number of confidence checks guarantees success. Visual region search can multiply calls and still fail for tiny controls. Candidate ranking, truncation and none-of-these behavior require experiments.
- **Verification is not certainty:** A screenshot can be spoofed or misread; UIA can misreport identity. Independent OS state improves evidence, not proof of every real-world outcome.
- **Speed vs privacy:** Parallel local preparation uses CPU/battery and may read sensitive on-screen data; cloud batching can send more context than needed. Minimize data, allow opting out and measure.
- **Voice vs safety:** Nearby speech can activate or approve actions. Voice-first does not authenticate the user; consequential operations may need stronger confirmation or refusal. Research accessible alternatives.
- **Model and service drift:** Decisions is beta, its scores and schema may change, and shared quotas or outages may negate expected savings. Set fallback and change-detection policy.
- **Consent UX:** Resolve exact granularity of the one-time setup and how to make explicit cloud-sharing choices without repeated prompts or clutter. Existing consent cannot authorize a new kind of sharing by implication.
- **Speech engine selection:** Evaluate streaming accuracy, latency, memory, language and accent coverage, packaging/license and offline behavior on target machines before choosing an engine. No engine is currently approved by this PRD.
- **Automatic completion vs approval:** This PRD retains approval for each material action; do not silently introduce blanket approval. Any future reduced-approval policy requires a separate user decision, safety design and acceptance tests.
- **Support scope:** Define supported Windows versions, privileges, languages, high-risk operations and whether/how non-UIA visual-only input can be permitted after security testing.
- **Targets:** Initial timing numbers are hypotheses; agree on final p95 budgets, minimum sample size, benchmark devices, cost ceiling and acceptable false-refusal rate after the baseline.

## 17. Existing implementation and migration notes

At the time of writing, Ivy already contains experimental Groq planning, Google Decisions yes/no screen questions and limited routing/visual checks, Google visual proposals, UIA-based controls, taskbar matching, screenshot previews and voice approvals. These are not equivalent to the complete architecture above. Existing speech transcription uses Groq in normal Actions flows, and existing visual sequences have bounded scope. Decisions-only execution, generic dynamic candidate planning, local streaming transcription, cross-app continuity and the full test/benchmark program remain to be built and validated. Keep the existing implementation available behind rollout controls until replacement is verified.

References: [Google Decisions API](https://ai.google.dev/api/decisions) (beta; verify current contract before implementation); `docs/ARCHITECTURE.md`; `docs/SECURITY.md`; `docs/TESTING.md`.

## 18. Implementation progress

- **First foundation slice:** the existing, separately consented Google routing path now batches a multi-category choice and an independent yes/no scope check. Only a strongly supported yes/no screen question bypasses the existing planner; other categories continue through the existing Groq path. This is not Decisions-only execution and does not implement the dynamic candidate engine.
- **Not yet delivered:** strict Decisions-only mode, the new speech engine, dynamic Windows candidates and visual region selection, unified session/approval tokens, cross-app orchestration, end-to-end latency optimizations, live API validation and physical Windows testing. The PRD's release gates remain open.
- **Next slice:** When separately opted in to Google routing, visual assistance, screenshot sharing and taskbar-name sharing, Ivy can send a bounded list of currently visible named Windows taskbar buttons and a desktop screenshot to Decisions. A confident single-app selection bypasses Groq planning; Ivy still previews and asks for spoken approval, then rechecks the screenshot and Windows taskbar identity before sending input. No match, an uncertain answer, an oversized list or provider error falls back to the existing planner. This is not a generic cross-app candidate engine or strict Decisions-only mode. Live model, taskbar and voice behavior remains unverified.
- **Decisions-only planning slice:** Actions setup now offers an experimental strict planning mode. It never intentionally uses the Groq generative planner or Google generative visual proposals; uncertain or unsupported requests stop instead of falling back. Only screen yes/no questions and named taskbar candidates are currently supported. Groq remains necessary for request and approval transcription; this is not local-speech or provider-independent mode. Cross-app planning and the other PRD release gates remain open.
- **Accessible-controls slice:** With separate control-name sharing permission, Decisions can select a single supported button press, tab selection, or checkbox check/uncheck from eligible controls discovered dynamically in the original app. It receives the screenshot, control names, actions and positions; a marked preview, spoken approval and Windows/screenshot rechecks remain mandatory. Typing, arbitrary keyboard and mouse actions, unlabeled controls, multi-step/cross-app tasks and complete Decisions-only automation remain unimplemented in this slice. Real-device and live-provider testing are still required.
- **Window actions slice:** Decisions can select minimize, maximize or restore from operations Windows reports for the original eligible foreground window. Ivy sends the desktop screenshot only with capture, Google-sharing and routing consent; it previews the window, asks for approval and revalidates Windows accessibility identity, appearance, foreground and permissions. It reports Windows state verification separately from a request sent without confirmation. This does not implement other windows or multi-step tasks. Live Decisions and interactive Windows behavior remain unverified.
- **Initial text-entry slice (superseded by the boundary selection below):** Decisions could choose a writable, named UIA edit field and exact contiguous text span from the short spoken request. The preview and spoken approval explicitly say the whole field will be replaced; no Enter is sent. The initial version was limited to ten transcript words and four-word text spans, with no control characters or affirmative approval words. It cannot handle arbitrary text or multi-step work. Screen, request and field names are sent to Google only under existing separate consents; speech still goes to Groq. Live service, microphone and Windows input remain unverified.
- **Extended text selection:** Decisions chooses the first and last word positions independently in one batched request, and Ivy extracts the exact contiguous original transcript locally. There is no four-word/ten-word cutoff; the existing 200-character request limit remains. No control characters, explicit Enter command or affirmative approval words in selected text are permitted on this Actions path. The model may still choose incorrect boundaries; review is essential. This does not change ordinary dictation or its formatting behavior. Live evaluation is outstanding.
- **Spoken keyboard slice:** Decisions-only can propose a single explicitly named key or chord from candidates parsed dynamically from the user's transcript, using the whole-screen image and local focused-control accessibility evidence. It previews the focused target, asks for approval, and rechecks focus, UIA identity, appearance and permissions before Windows input. Enter is allowed only when explicitly requested. No generative model infers shortcuts from arbitrary tasks. Spoken recognition/parser limitations, 200-character request bounds and live-provider/physical testing remain; multi-step and cross-app work remain unfinished.
- **Bounded Decisions response slice:** All Decisions calls now use a linked deadline covering both headers and body, propagate action cancellation, and reject responses larger than 64 KiB or invalid UTF-8 before parsing. Candidate decisions retain a 12-second maximum; routing/screen answers retain 25 seconds. These limits are safeguards, not measured latency targets. This does not cancel OS input already sent or replace the remaining session-wide cancellation and performance work; live network and physical-device validation remain outstanding.

- **Expanded accessible controls:** Decisions may select a single named UIA hyperlink (Invoke) or list item (SelectionItem), in addition to the previously supported controls, when control-name sharing and the existing permissions are enabled. The exact kind and action appear in the preview/voice confirmation; Ivy rechecks the original window, unique name, runtime identity, bounds, screenshot and permissions. Opening links may navigate or change data, and selecting a list item may replace a selection; approval remains required. Outcomes of Invoke are unverified. The combined candidate list must contain no more than 40 options and excludes offscreen/unnamed/unsupported controls. Live provider and physical Windows behavior remain unverified.

- **Expansion control slice:** With existing control-name sharing consent, Decisions can choose one expand or collapse action for a named, visible UIA combo box or tree item exposing ExpandCollapsePattern. The existing marked screenshot, spoken approval, runtime identity, bounds, window and permission rechecks still apply. Ivy refuses leaf, partially expanded or unknown states; if already in the desired state it sends no input, and otherwise checks the reported state after dispatch. This remains a single-step operation; the 40-candidate cap includes both directions and can prevent decisions on dense screens. Live Google, voice and interactive Windows behavior remain unverified.

- **Bounded control batching:** Up to 160 locally discovered control actions are partitioned into up to four complete groups of 40, each sent concurrently to Google with the same entire desktop image and request under existing screenshot and control-name permissions. Ivy accepts only one confident candidate when every other group confidently selects none; any uncertain, malformed, failed, conflicting or cancelled response stops the route. The 160-action cap still fails closed; text fields and taskbar selection retain their prior limits. Repeated screenshots can increase data use, cost, rate limiting and latency. Model none judgments can be wrong, and the marked preview, spoken approval and target rechecks remain mandatory. Live provider, latency and physical Windows evaluation remain outstanding.

- **Decisions visual click search:** If a control request has no named-control proposal, with routing, capture, Google sharing and visual input permission Ivy can try three successive 4-by-4 grid choices over the original desktop image. Google receives the whole desktop plus a magnified, numbered region for each round, then a marked desktop for a separate yes/no check. Each choice has none and a single-left-click scope check; a confident final check, local UIA hit-test in the original app, marked preview and spoken approval, target identity/appearance/permission/foreground rechecks and Windows hit-testing are required before a click. It is limited to one explicit left click, the original window and requests up to 150 characters. Grid centers can miss targets; accessibility evidence and model confidence do not prove the right point. There are up to four cloud requests, and live model calibration, latency, microphone and physical Windows testing are outstanding. No drag, scroll or multi-step orchestration is introduced.

- **Serialized Actions dispatch foundation:** Window, accessible-control, taskbar and visual Actions routes now share a process-wide execution lane. An approved operation is refused instead of queued when another input worker is still running; timeout or cancellation of the UI wait does not release the lane while a slow provider is still running. Existing cancellation and target checks remain necessary immediately before OS input, and already-dispatched input cannot be undone. This is not the full PRD session/step approval-token coordinator or isolation of hung UIA providers: a permanently stuck provider can block later Actions until restart. Unit tests exercise busy, cancellation, exception and slow-worker behavior; real Windows/provider testing remains outstanding.

- **Separately consented generative fallback:** New and existing installations default generative planning consent off; legacy Actions consent does not grant it. The setup checkbox allows Groq text planning and, when independently permitted, Google's generative visual planning. Strict Decisions-only takes precedence. Ivy requires consent at request start and at planner use, and checks it again before generative-planned input; turning Actions off clears it. Existing users must turn Actions off and set up again to review the new permission. Speech and approval transcription still use Groq regardless. Unit and Settings smoke tests cover defaults and policy; live provider and interactive Windows tests remain outstanding.

- **Fewer arbitrary control/text restrictions:** Decisions-selected controls are re-found by their locally observed runtime ID as well as name, type, bounds and original-window checks. This permits distinct same-named controls where the selection is confident and their identities remain stable; a replaced or ambiguous target still stops. The prior blanket rejection of “yes” and “confirm” in accessible names, taskbar names and dictated action text has been removed. The exact proposal remains visible; Ivy spells those words in the spoken approval prompt and continues to start reply capture after the prompt and chime. Echo, background speech and inaccurate transcription remain risks; this is not speaker authentication. Other constraints (including explicit Enter, permissions, approval and unsupported multi-step paths) remain. Live speech, provider and real Windows control testing remain outstanding.

- **Opt-in cross-app generative continuation:** A new default-off consent permits an existing up-to-five-step generative visual task to adopt an eligible foreground window observed shortly after its previous confirmed input. This requires separate generative, capture, Google sharing, visual-input and cross-app consent at setup; strict Decisions-only does not use it. The new foreground window may have been changed by the user or another app, not necessarily by Ivy. Each step takes a fresh desktop screenshot, checks the current window and UIA evidence, previews, obtains voice approval naming the app, and revalidates permissions and target before input. An in-memory bounded history of action kinds and unverified outcomes is sent to Google with subsequent screenshots; it contains no separate typed values or provider-generated labels. Foreground polling is bounded and can miss slow app launches. Taskbar/desktop targets outside the active window remain unsupported by this loop. This is not unrestricted cross-app planning or verified task completion. Live provider, physical Windows, stop and latency tests remain outstanding.
- **Sequence routing and hybrid window follow-up:** Detected compound requests no longer enter a single-step Decisions route (including taskbar launch or screen question). If a consented generative planner returns no usable plan for a detected sequence, Ivy may instead ask the separately consented visual agent to propose steps from the original request; each step retains its existing preview, approval, foreground and permission checks. Detection is heuristic, not a guarantee that every compound request will be recognized. Strict Decisions-only still cannot orchestrate sequences. Generative window operations now require local desktop capture and use a marked screenshot, UIA identity and post-approval revalidation before dispatch. Actual visual provider behavior, microphone, window interactions and multi-app tasks still require live Windows testing; these changes do not constitute unrestricted Windows control.
- **Task/step approval lease:** Each Actions task now creates a local approval session. A proposal issues at most one 45-second, single-use approval for its current step; a newer proposal, task restart, stop, lock or task completion invalidates it. The process-wide input gate consumes the lease before starting its worker and does not queue if busy. This complements existing target, screenshot, focus and permission checks; it does not bind a cryptographic snapshot to the lease, isolate hung UIA providers, or undo input already dispatched. Provider and real-device verification remain outstanding.
- **Late cross-app observation:** A consented multi-step visual task now rechecks the external foreground after the spoken continue boundary, in addition to its immediate post-input poll. This may pick up an app that opened while the user was speaking; it stops on an ineligible foreground or revoked cross-app permission, and the new target still needs a fresh screenshot, UIA evidence and step approval. It cannot prove which process caused a foreground change and does not remove the existing taskbar or step limits.
- **Broader Windows exploration (experimental):** Windows Shell AppsFolder can be searched locally for a uniquely matched installed app when a taskbar candidate is unavailable; a user-approved default Shell item verb requests opening it without a model-generated command or executable path. Both the Decisions-classified single-app route and separately consented generative route can use it; inventory stays local. Generative visual sequences can also hit Explorer desktop/taskbar surfaces, move the pointer and triple-click, and use native window hit-testing plus screenshot evidence for pointer targets where UIA is unavailable. Native hit-testing identifies a window, not an individual custom-drawn control; the spoken preview states that limitation. Typing still requires focused UIA evidence. A sequence is now bounded at 12 approved steps, and foreground discovery can wait longer when no eligible window is yet observable. These paths have not been verified against real Start menus, installed app types, Google models, microphones, mixed-DPI desktops or physical input. Windows shell behaviours differ, and nothing here proves unrestricted or reliable control of every app.
- **Experimental local Actions speech and timing:** New Actions setup selects the installed English Windows SAPI dictation recognizer for Actions requests, approval and between-step replies, with Groq speech still selectable. Audio is fed incrementally from Ivy's existing recorder; the cue is excluded and only a final transcript is used. Ivy does not upload audio on this path and does not silently switch to Groq if local recognition fails; recognizer availability/accuracy and installed-provider behavior depend on Windows. Existing settings retain their previous choice until Actions is set up again. A read-only local screenshot/window/UIA preparation can start during recording, with a best-effort second observation after recording; it is never an execution authorization and slow UIA can block the single preparation lane. Cross-app foreground transitions now wait on Windows foreground events with bounded timeout fallback. A session-only latency view reports sample counts and p50/p95/p99 for recorded stage boundaries, without content. Live microphone accuracy, event behavior, representative performance cohorts and PRD targets remain untested; no latency improvement is claimed.

### Current implementation limits: text and Enter

Decisions can pass exact internal transcript tabs and line breaks through to a
supported UIA ValuePattern field; the destination may normalize or reject them.
This remains whole-field plain-text replacement, not caret/selection insertion,
rich-text formatting preservation, or a universal editing solution. Explicit
`type … then press Enter` is handled as two separately approved actions; Enter
is attempted only after verified replacement and rechecking the same focused
field and value. The request is narrowly parsed, and quoted, negated or other
compound sequences are not decomposed by this path. Refusal, focus/value changes,
permission changes, uncertainty, or cancellation stop the sequence. No Enter is
inferred from typing. Live app/provider behavior and resulting submission are not
verified by CI.

### Current implementation: Actions transcription and interruption

Actions requests and spoken replies use Groq Whisper, not local Windows dictation.
Existing local-speech users must re-enable Actions after reviewing the Groq disclosure.
The Windows wake recognizer is still used while idle, but fixed-grammar recognition
is not used to interrupt recording or processing. Stop/shortcut remains available;
exact stop phrases are interpreted only after transcription, before planning.
Live interruption and fully local streaming transcription remain PRD goals.

### Initial visual-context implementation

When capture is permitted, a bounded local recording-start snapshot retains the
whole desktop image and selected visible UIA metadata in memory. The initial context
is not uploaded while recording. After the Whisper transcript returns, an eligible
consented generative visual path can send the request and image to Google, plus UIA
names/types/positions if control-name sharing is enabled. It still requests approval
and rechecks target evidence before input; later steps use fresh observations. The
snapshot can fail or become stale; Decisions-only and unavailable visual paths keep
their existing bounded routing. This does not provide arbitrary Windows actions,
instant execution, guaranteed task completion, or full PRD coverage.
