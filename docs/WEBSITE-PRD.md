# Ivy Say Website — Product Requirements Document

**Document status:** Draft for founder review  
**Version:** 1.0  
**Date:** December 2026  
**Owner:** Founder / Product  
**Scope:** The public marketing website for Ivy Say, including the home page, download/install flow, privacy and security pages, pricing, comparison pages, SEO pages, support, changelog, legal pages, store/listing assets, analytics and launch operations.  
**Related documents:** `README.md`, `docs/CUSTOMER-READINESS-REVIEW.md`, `docs/SECURITY.md`, `docs/UPDATES.md`, `docs/TESTING.md`  
**Base commit:** `c4d01f7` plus the readiness review at `8c7a81d`; feature status checked against `main` at `53717b2`.

> **Publishing rule:** this is a v1.0 draft. Re-check every shipped/planned label against the release being downloaded before the site goes live. The app moves faster than this document.

---

## 1. Executive summary

Ivy Say is a private, multilingual voice-typing app for Windows. The product is technically strong but has no consumer-facing front door. The repository README is written for developers, the installer is unsigned, and a new user has no clear path from “what is this?” to a successful first dictation.

This PRD defines a website that does four jobs:

1. **Explain the product in five seconds.** A stranger should understand that Ivy Say turns speech into clean text in any Windows app.
2. **Prove it in thirty seconds.** A real demo, real screenshots and honest privacy details should remove doubt.
3. **Install it in sixty seconds.** The primary path should be a trusted Microsoft Store install; the secondary path should be a verifiable developer build.
4. **Build a durable acquisition asset.** The site should rank for multilingual Windows dictation queries, capture demand before the Store launch, and support later Pro/Team monetization.

The website must be buildable at **near-zero cash cost**: a separate static repository, GitHub Pages, no CMS, no backend, cookieless analytics, free email tooling, and Microsoft Store MSIX for trusted signing. It must not claim features that do not ship.

**Primary success metric:** a new visitor reaches a successful first dictation in under 90 seconds.

---

## 2. Problem and opportunity

### 2.1 Problem

Today, a potential customer who finds Ivy Say encounters:

- a 40 KB developer README rather than a product page;
- an unsigned installer that triggers Windows SmartScreen;
- a Groq API-key requirement with no guided setup;
- a first run that still asks for a Groq key, a working microphone and a shortcut test before the first success;
- no pricing, no trust page, no support path and no comparison to alternatives;
- no way to join a waitlist or receive launch news;
- no SEO presence for “Hindi voice typing Windows”, “Punjabi dictation” or “private dictation”.

The app’s differentiation — no account, multilingual code-switching, local-first privacy, Windows-native integration — is invisible to the people who would value it.

### 2.2 Opportunity

- Windows has a large installed base and no dominant premium dictation product with strong Hindi/Punjabi/English code-switching.
- Competitors are cloud-first, account-first and subscription-first. A private, no-account, one-time-priced Windows app is a credible wedge.
- Microsoft Store individual accounts are free, and Store-signed MSIX packages remove the SmartScreen warning without buying a certificate.
- A static site can be hosted for ₹0, rank for high-intent queries, and convert without a backend.

### 2.3 Why now

The product is close enough to demonstrate but not yet packaged for mainstream trust. A website plus Store packaging creates the first credible customer-facing release. Waiting for a paid certificate or a full SaaS backend would delay learning and burn capital.

---

## 3. Goals, non-goals and success metrics

### 3.1 Business goals

| ID | Goal | Measure |
|---|---|---|
| G1 | Create a trusted install path | Store listing live, or direct build with checksums and verification |
| G2 | Increase activation | 70%+ of installs reach a successful first dictation |
| G3 | Explain privacy honestly | 80%+ of surveyed users can state what leaves their PC |
| G4 | Capture demand | 500 email subscribers before Store launch |
| G5 | Enable monetization later | Pricing page and Pro/Team interest validated with 20 design partners |
| G6 | Build organic acquisition | 10 indexed pages, 1,000 monthly organic visits within 6 months |

### 3.2 User goals

| ID | User goal | Website response |
|---|---|---|
| U1 | “What is this?” | Hero explains the category, promise and platform in one sentence |
| U2 | “Will it work in my app?” | App compatibility strip, screenshots and FAQ |
| U3 | “Will it understand my accent/language?” | Hindi/Punjabi/English demo and dictionary explanation |
| U4 | “Is it private?” | Plain-language data map and security page |
| U5 | “What does it cost?” | Clear Free/Pro/Team pricing with no hidden top-ups |
| U6 | “Can I trust the download?” | Store badge, checksums, build provenance and unsigned-build explanation |
| U7 | “What if it fails?” | Recovery, undo, diagnostics and support path |

### 3.3 Success metrics

| Metric | Target | Source |
|---|---:|---|
| Visitor → download/Store click | 5–8% | Website analytics |
| Store listing → install | 60%+ | Store analytics |
| Install → first successful dictation | 70%+ | Design-partner survey / onboarding cohort |
| Time to first dictation | <90 seconds | Moderated test |
| Demo play rate | 25%+ | Website analytics |
| Email signup rate | 3–5% | Form tool |
| Bounce rate | <50% | Analytics |
| Lighthouse performance/accessibility/SEO | 95+ | Lighthouse CI |
| Support contacts per 100 users | <5 | Inbox |
| D7 retention | 30%+ | Cohort survey / app-side future telemetry |
| Free → Pro conversion (later) | 2–5% | Payment provider |

**Important:** the app has no telemetry backend. The website cannot measure install → first dictation directly. Use a post-download survey, design-partner interviews and email cohorts. Do not invent funnel numbers.

### 3.4 Non-goals

- No web app or in-browser dictation.
- No user accounts, dashboard or billing portal in v1.
- No CMS, blog engine or community forum in v1.
- No live chat or 24/7 support.
- No paid advertising at launch.
- No mobile app marketing before a mobile app exists.
- No fake testimonials, customer logos, usage counts or “as seen in” claims.
- No dark mode, personalization or A/B testing platform in v1.
- No full localization at launch; English first, Hindi/Punjabi pages in Phase 2.
- No public status page until there is a monitored service.

---

## 4. Audience and personas

### Persona 1 — Anika, 28, marketing manager, Chandigarh

- Writes 40–60 emails and Slack messages a day.
- Mixes English and Hindi in the same sentence.
- Uses Gmail, Slack, Notion and Word.
- Hates paying another $15/month subscription.
- Worried about client data and where audio goes.
- **Needs:** proof that it works in Gmail/Slack, a clear privacy statement, a one-time price.
- **Objection:** “Will it understand my accent and my Hindi?”
- **Conversion path:** Hindi/English demo → privacy section → download.

### Persona 2 — Rohan, 34, developer, Bengaluru

- Writes prompts, documentation, commit messages and code comments.
- Uses VS Code, Terminal, Chrome and Slack.
- Keyboard-first; dislikes accounts and mouse-driven setup.
- Will verify checksums, read the security page and inspect the GitHub release.
- **Needs:** terminal/agent review behaviour, local option, shortcut control, no cloud dependency.
- **Objection:** “Does it send my code to a server?”
- **Conversion path:** technical verification page → GitHub build → Store later.

### Persona 3 — Simran, 21, student, Punjab

- Records lectures, writes essays and notes.
- Mixes Punjabi and English; budget is tight.
- Uses a mid-range Windows laptop with a built-in microphone.
- **Needs:** free tier, offline option, simple setup, student-friendly language.
- **Objection:** “Will it work on my laptop without a GPU?”
- **Conversion path:** free download → setup guide → student testimonial.

### Persona 4 — David, 42, operations lead, UK

- Has RSI and dictates more than he types.
- Needs reliability, accessibility and IT approval.
- Uses Outlook, Word, Teams and a browser.
- **Needs:** Store-signed install, clear data policy, accessibility statement, support contact.
- **Objection:** “Can I get this approved by IT?”
- **Conversion path:** Store listing → security page → team contact.

### Persona 5 — Harpreet, 38, support lead, Mohali

- Writes 150+ replies a day.
- Needs snippets, per-app tone and a shared dictionary for the team.
- **Needs:** team deployment, shared vocabulary, admin controls, invoice.
- **Objection:** “Can I deploy this to 20 machines?”
- **Conversion path:** Team section → contact → pilot.

---

## 5. Positioning and messaging

### 5.1 Category

**Voice typing / dictation for Windows.**

Avoid “AI companion”, “agent”, “copilot” or “Jarvis”. Those words create the wrong expectations and invite comparison with chatbots rather than dictation tools.

### 5.2 Positioning statement

> For Windows users who think faster than they type, Ivy Say is a private, multilingual voice keyboard that turns natural speech into clean text in any app. Unlike cloud-first dictation tools, Ivy Say requires no account, keeps your key and history on your PC, and understands English, Hindi and Punjabi mixed together.

### 5.3 One-line promise

> Press one key, speak naturally, press again. Clean text appears wherever you type.

### 5.4 Tagline options

| Option | Use |
|---|---|
| **Speak. It types. Everywhere.** | Primary hero |
| **Your voice, in every Windows app.** | Alternative hero / Store subtitle |
| **Voice typing that knows how you speak.** | Language section |
| **No account. No per-word tax. Your words.** | Privacy/pricing |
| **The private voice keyboard for Windows.** | Category descriptor |

### 5.5 Reasons to believe

1. Works in Gmail, Outlook, Word, Slack, Notion, VS Code and any standard Windows text field.
2. Cleans up fillers, punctuation and self-corrections.
3. English, Hindi, Punjabi and natural code-switching.
4. No account; key encrypted with Windows DPAPI.
5. History off by default; delete everything in one click.
6. Store-signed install when live; verifiable builds on GitHub.
7. One-time Pro, not another subscription.
8. Built by a small team, with a public changelog and honest limitations.

### 5.6 Voice and tone

- Plain, specific, calm, human.
- Short sentences. One idea per paragraph.
- Say “you”, not “users”.
- No “revolutionary”, “supercharged”, “magical”, “10x”, “AI-powered” as a headline.
- No emoji in headlines.
- Admit limitations before the customer finds them.
- Never imply a feature ships when it does not.
- Use “voice typing” and “dictation” interchangeably for SEO, but prefer “voice typing” in the hero.

### 5.7 Claims policy

Every claim on the site must be one of:

- **Shipped and testable** in the current release.
- **Clearly labelled “coming”** in a roadmap block, not in the hero or pricing.
- **A cited third-party fact** with a date and source.

No invented usage numbers. No “trusted by” logos without permission. No “works in every app” without the standard-text-field caveat.

---

## 6. Scope and release phases

### Phase 0 — Pre-launch (₹0, now)

- Static site on GitHub Pages in a separate `ivy-say-site` repository.
- Home, download, privacy, security, support, changelog, terms, 404.
- Direct GitHub developer build with checksums and verification instructions.
- Email capture for Store launch and Hindi/Punjabi beta.
- No Store badge yet; “Microsoft Store — coming soon”.
- Cookieless analytics.
- Primary CTA: “Download the developer build”; secondary: “Join the launch list”.

**Exit criteria:** site live, 20 design partners recruited, 100 email signups, no broken links, Lighthouse 95+.

### Phase 1 — Public launch (Store)

- MSIX package submitted to Microsoft Store.
- Store badge becomes primary CTA.
- Direct GitHub build remains secondary, labelled “Developer build”.
- Store listing assets, privacy policy, support URL and screenshots complete.
- Launch checklist complete.

**Exit criteria:** Store listing approved, 100 installs, 70%+ first-dictation success in design-partner cohort.

### Phase 2 — Growth

- Pricing page with Free/Pro/Team.
- Hindi and Punjabi localized pages.
- Comparison pages: Wispr Flow, Superwhisper, Windows Voice Typing.
- SEO pages for high-intent queries.
- Changelog and roadmap.
- Team/on-prem contact flow.
- Custom domain and email list.

### Phase 3 — Optional

- Localization beyond English/Hindi/Punjabi.
- Blog/guides.
- Affiliate/education program.
- Public status page only if a monitored service exists.
- Paid ads only after organic conversion is proven.

---

## 7. Information architecture and page inventory

| URL | Page | Priority | Phase | Indexable | Primary CTA |
|---|---|---|---|---|---|
| `/` | Home | P0 | 0 | Yes | Download / Store |
| `/download` | Download and install | P0 | 0 | Yes | Download / Store |
| `/privacy` | Privacy policy and data map | P0 | 0 | Yes | Contact |
| `/security` | Security and verify build | P0 | 0 | Yes | Read policy |
| `/support` | Support and troubleshooting | P0 | 0 | Yes | Email / GitHub |
| `/changelog` | Release notes | P0 | 0 | Yes | Download |
| `/terms` | Terms of use | P0 | 0 | Yes | — |
| `/refund` | Refund policy | P1 | 2 | Yes | Contact |
| `/pricing` | Free/Pro/Team | P1 | 2 | Yes | Choose plan |
| `/compare/wispr-flow` | Comparison | P1 | 2 | Yes | Download |
| `/compare/superwhisper` | Comparison | P1 | 2 | Yes | Download |
| `/compare/windows-voice-typing` | Comparison | P1 | 2 | Yes | Download |
| `/voice-typing-windows` | SEO landing | P1 | 2 | Yes | Download |
| `/hindi-voice-typing-windows` | SEO landing | P1 | 2 | Yes | Download |
| `/punjabi-dictation-windows` | SEO landing | P1 | 2 | Yes | Download |
| `/offline-dictation-windows` | SEO landing | P2 | 2 | Yes | Join waitlist |
| `/hi` | Hindi home/localized page | P2 | 2 | Yes | Download |
| `/pa` | Punjabi home/localized page | P2 | 2 | Yes | Download |
| `/about` | Founder/company trust page | P2 | 2 | Yes | Contact |
| `/accessibility` | Accessibility statement | P2 | 2 | Yes | Contact |
| `/press` | Press kit | P2 | 2 | Yes | Download assets |
| `/thanks` | Email confirmation | P1 | 0 | No | Download |
| `/404` | Not found | P0 | 0 | No | Home |

### Navigation

**Desktop:** Logo · Features · Privacy · Pricing · FAQ · `Download for Windows` (primary button).  
**Mobile:** Logo · menu · sticky `Download` button.  
**Footer:** Product (Features, Download, Pricing, Changelog), Trust (Privacy, Security, Accessibility), Support (Help, Contact, GitHub), Company (About, Press, Terms, Refund), language selector, Store badge, copyright.

### Global CTA hierarchy

1. **Primary:** “Get it from Microsoft Store” (Phase 1) or “Download for Windows” (Phase 0).
2. **Secondary:** “Watch the 30-second demo”.
3. **Tertiary:** “Join the launch list”.
4. **Technical:** “Verify this build” / “Download from GitHub”.

Never show more than one primary CTA in a viewport.

---

## 8. Global requirements

| ID | Requirement | Priority | Acceptance criteria |
|---|---|---|---|
| WEB-G-001 | Responsive from 320px to 2560px | P0 | No horizontal scroll at 320px; all CTAs visible |
| WEB-G-002 | Sticky header with primary CTA | P0 | CTA remains reachable after 200px scroll |
| WEB-G-003 | Mobile sticky download bar | P0 | Appears after hero; dismissible; 44px targets |
| WEB-G-004 | All CTAs tracked | P0 | `data-cta` + analytics event; UTM on external links |
| WEB-G-005 | No fake proof | P0 | Every number/quote has a source or is removed |
| WEB-G-006 | No autoplay audio | P0 | Demo muted by default; captions available |
| WEB-G-007 | All external links open safely | P1 | `rel="noopener"`; noopener on downloads |
| WEB-G-008 | Accessible focus states | P0 | Visible focus on all interactive elements |
| WEB-G-009 | Reduced motion respected | P0 | `prefers-reduced-motion` disables non-essential motion |
| WEB-G-010 | Cookie-free analytics | P0 | No consent banner unless legally required |
| WEB-G-011 | Content dates and versions | P1 | Downloads/changelog show version and date |
| WEB-G-012 | 404 and error pages | P0 | Helpful links; no dead end |
| WEB-G-013 | Language selector | P2 | English/Hindi/Punjabi; hidden if page not translated |
| WEB-G-014 | Print styles | P2 | Privacy/security pages print readably |
| WEB-G-015 | No dark patterns | P0 | No fake urgency, pre-checked consent or hidden costs |

---

## 9. Home page specification

### 9.1 Above-the-fold wireframe

```text
┌──────────────────────────────────────────────────────────────┐
│ Ivy Say     Features  Privacy  Pricing  FAQ     [Download]  │
├──────────────────────────────────────────────────────────────┤
│  VOICE TYPING FOR WINDOWS                                    │
│                                                              │
│  Speak. It types.                                            │
│  Everywhere.                                                 │
│                                                              │
│  Press one key, talk naturally, press again. Clean text      │
│  in Gmail, Word, Slack, Notion, VS Code — English, Hindi,    │
│  Punjabi. No account.                                        │
│                                                              │
│  [Download for Windows — free]  [Watch 30-sec demo →]        │
│                                                              │
│  Windows 10/11 · No account · Your key stays on your PC      │
│                                                              │
│  ┌────────────────────────────────────────────────────────┐  │
│  │  [Live demo: Gmail compose + pill + text appearing]    │  │
│  └────────────────────────────────────────────────────────┘  │
├──────────────────────────────────────────────────────────────┤
│  Works in Gmail · Outlook · Word · Slack · Notion · VS Code  │
└──────────────────────────────────────────────────────────────┘
```

### 9.2 Section 1 — Hero

**Purpose:** explain the category, promise, platform and primary action in one viewport.

**Eyebrow:** `VOICE TYPING FOR WINDOWS`

**H1:** `Speak. It types. Everywhere.`

**Subhead:**  
`Press one key, talk naturally, press again. Ivy Say turns messy speech into clean text in Gmail, Word, Slack, Notion, VS Code — in English, Hindi, or Punjabi. No account.`

**Primary CTA:** `Download for Windows — free`  
**Secondary CTA:** `Watch the 30-second demo →`

**Trust line:**  
`Windows 10/11 · No account · Your key stays on your PC · Audio goes to Groq only while you dictate.`

**Hero visual:**  
A 16:10 looping product demo, not an illustration:

- A Gmail compose window with a recipient and subject.
- The Ivy pill at the bottom of the screen.
- A cursor blinking in the body.
- A spoken sentence with a self-correction: “Send it Tuesday — no, Thursday.”
- The pill state changes: Listening → Writing → Done.
- Clean text appears: “Send it Thursday.”
- Loop after 8–10 seconds.
- Muted by default; captions always visible; pause/play control.
- Poster image for reduced data/reduced motion.

**Acceptance criteria:**

- H1 is readable at 320px without clipping.
- Primary CTA appears above the fold at 1366×768 and 390×844.
- Demo loads no more than 1.5 MB before user interaction; poster image under 150 KB.
- Trust line is visible without scrolling at 1366×768.
- If Store is live, primary CTA is the Store badge; otherwise direct download.

### 9.3 Section 2 — Proof strip

**Purpose:** immediate compatibility and platform reassurance.

**Copy:**  
`Works in Gmail · Outlook · Word · Slack · Notion · VS Code · Chrome · Teams`  
`Windows 10/11 · English · हिंदी · ਪੰਜਾਬੀ · No account`

**Requirements:**

- Use text chips or simple app icons with permission; no fake “partner” language.
- Do not claim “works in every app” without the standard-text-field caveat in the FAQ.
- If usage numbers exist, show them here only with a source and date; otherwise omit.

### 9.4 Section 3 — Problem

**Purpose:** create urgency without fear-mongering.

**Headline:** `You think faster than you type.`

**Copy:**  
`Typing is about 40 words a minute. Speaking is closer to 150. But most voice tools ask for an account, a monthly subscription and your audio — then leave you correcting their mistakes.`

`Ivy Say is different: one key, your words, clean text in the app you were already using.`

**Visual:** simple split — keyboard at 40 wpm, voice at 150 wpm; no fake benchmark.

**Acceptance criteria:** no unsupported precision; use “about” and link a source if challenged.

### 9.5 Section 4 — How it works

**Headline:** `Three steps. No new app to learn.`

1. **Press your key.** Toggle or hold — your choice.
2. **Speak naturally.** Say “um”, change your mind, correct yourself.
3. **Press again.** Clean text lands at your cursor.

**Visual:** three annotated screenshots or a 12-second loop.

**Small print:** `Works in standard Windows text fields. Terminal and elevated apps get a review step instead of automatic insertion.`

### 9.6 Section 5 — Live demo

**Purpose:** prove the product with real output.

**Tabs:**

- **Email:** “Hi Priya, send the deck by 2 — no, 3 — and copy Arjun.”
- **Code:** “Add a comment: retry the request three times, then log the error.”
- **Hindi/Punjabi:** “Kal meeting hai at 3, send the deck by 2.”
- **Notes:** “Bullet point: call the vendor. New line. Book the room.”

Each tab: 10–15 second video or animated GIF, transcript before/after, captions.

**Acceptance criteria:**

- Each clip is real product output, not a mock.
- Captions are editable and accurate.
- Tabs are keyboard accessible.
- No audio autoplay.

### 9.7 Section 6 — Feature pillars

Four cards, each with an icon, headline and one paragraph:

1. **Messy speech in. Clean text out.**  
   Fillers disappear. “Send it Tuesday — no, Thursday” becomes Thursday. Punctuation lands where you meant it.

2. **Every app. No plugins.**  
   If you can type in it, Ivy Say can type into it. No browser extension, no integration setup.

3. **Your languages, mixed.**  
   English, Hindi, Punjabi. Switch mid-sentence the way you actually talk.

4. **Private by default.**  
   No account. Your key is encrypted on your PC. History is off unless you turn it on.

### 9.8 Section 7 — Feature grid

Show **shipped** features only. Twelve cards maximum. Each card: icon, feature name, one-sentence benefit, optional “Shipped” badge.

| Feature | Benefit copy |
|---|---|
| One-key dictation | Toggle or hold; works from any app. |
| Clean-up | Removes fillers and fixes self-corrections. |
| Any Windows app | Gmail, Word, Slack, Notion, VS Code and more. |
| Personal dictionary | Add names it mishears once. |
| Spoken formatting | Say “new line”, “bullet point”, “comma”. |
| Command Mode | Rewrite, translate or ask about selected text. |
| Snippets | Say a phrase; the full text is typed. |
| Notes | Type or dictate; searchable Markdown notes. |
| Undo | Put your original words back. |
| Per-app styles | Clean, concise or structured by app. |
| Encrypted history | Optional, local, delete anytime. |
| Tray and recovery | Get the last dictation back if insertion fails. |

**Roadmap block** (separate, small, clearly labelled):

- Continuous long-form dictation.
- Offline/local model.
- Mobile companion.
- Team controls.

**Rule:** no roadmap item in the hero, pricing or primary feature grid.

### 9.9 Section 8 — Language section

**Headline:** `English, Hindi, Punjabi — mixed the way you actually talk.`

**Copy:**  
`Say “Kal meeting hai at 3, send the deck by 2.” Ivy Say keeps the Hindi and the English in one sentence, without making you switch modes.`

`Auto-detect the language, or pin one. Add the names it gets wrong once, and it remembers.`

**Visual:** a two-column “spoken vs written” card, with Devanagari and Gurmukhi examples; a language chip row: `Auto · English · हिंदी · ਪੰਜਾਬੀ`.

**Acceptance criteria:**

- Examples are real output from the app.
- Do not claim translation.
- Do not claim more languages than the app supports.
- Link to the language support FAQ.

### 9.10 Section 9 — Privacy and security

**Headline:** `Your words are yours.`

**Copy:**  
`No account. No profile. No ads. Ivy Say does not train on your audio. Groq’s terms apply.`

- Your Groq key is encrypted with Windows DPAPI.
- Audio is sent to Groq only while you dictate.
- History is off by default. If you turn it on, it is encrypted and local.
- Delete your key and history in one click.

**Diagram:**

```text
Microphone → Ivy Say (on your PC) → Groq (audio only while dictating) → clean text at your cursor
```

**Links:** `Read exactly what leaves your PC →` / `How to verify a build →`

**Acceptance criteria:** privacy page and app behavior match; no “nothing leaves your PC” claim while cloud transcription is the default.

### 9.11 Section 10 — Pricing preview

**Headline:** `Free to start. Own it if you love it.`

Three cards:

- **Free — ₹0** — core dictation, English/Hindi/Punjabi, dictionary, snippets, notes. Bring your own Groq key.
- **Pro — ₹999 / $29 one-time** — Command Mode, per-app styles, encrypted history, priority support, 1 year of updates, plus long-form when it ships.
- **Team — from ₹499/user/month** — shared dictionary/snippets, admin setup, on-prem, priority support.

**Line:** `No Ivy Say subscription for the desktop app. Groq usage is billed by Groq; use your own key or a local model when available.`

**Acceptance criteria:**

- If Pro is not available, show “Free while in beta” and a waitlist, not a fake checkout.
- All prices include tax treatment or a clear note.
- Link to full pricing page.

### 9.12 Section 11 — Comparison

**Headline:** `How Ivy Say is different.`

A compact table with 5–6 rows, not a wall:

| | Ivy Say | Wispr Flow | Superwhisper | Windows Voice Typing |
|---|---|---|---|---|
| Account required | No | Yes | No | No |
| Works offline | Coming | No | Yes | Limited |
| Hindi/Punjabi code-switching | Yes | 100+ languages, cloud | Many languages | Varies |
| Price | Free + one-time Pro | ~$15/month | ~$8.49/month or lifetime | Free |
| Audio leaves PC | Only while dictating | Always cloud | Local or cloud | Microsoft |

Footnote: `Competitor details checked December 2026. See full comparison →`

**Acceptance criteria:**

- Facts are sourced and dated.
- No disparaging claims.
- Full comparison pages have more detail and a clear “who it’s for” verdict.
- Legal review before launch.

### 9.13 Section 12 — Testimonials and proof

**If real testimonials exist:** three quotes with name, role, company (with permission), and a specific outcome.

**If not:** replace with a design-partner block:

> Built with 20 writers, developers and students.  
> “The first tool that lets me mix Hindi and English without stopping.” — Design partner, Chandigarh

No fake names, logos or star ratings.

### 9.14 Section 13 — Use cases

Four short cards:

- **Writers and creators:** first drafts, emails, scripts.
- **Developers:** prompts, docs, comments, commit messages.
- **Students:** notes, essays, lecture capture.
- **Multilingual teams:** Hindi/Punjabi/English support and sales replies.

Each links to a relevant SEO page when it exists.

### 9.15 Section 14 — FAQ

Twelve questions, accordion, searchable on desktop. Full copy in Appendix A.

### 9.16 Section 15 — Final CTA

**Headline:** `Your next sentence doesn’t need a keyboard.`

**Copy:** `Press one key. Speak. Get clean text in the app you were already using.`

**CTA:** `Download for Windows — free` / `Get it from Microsoft Store`  
**Secondary:** `Join the launch list`

**Trust line:** `No account. Windows 10/11. English, Hindi, Punjabi.`

### 9.17 Section 16 — Footer

Columns:

- **Product:** Features, Download, Pricing, Changelog, Roadmap.
- **Trust:** Privacy, Security, Accessibility, Verify build.
- **Support:** Help, Contact, GitHub, Report a bug.
- **Company:** About, Press, Terms, Refund.
- **Bottom:** Store badge, Windows requirement, copyright, “Made in India for multilingual Windows.”

---

## 10. Download and install page

### Purpose

Convert intent into a successful first dictation, and handle the trust problem honestly.

### Content

1. **Choose your install**
   - **Microsoft Store** (primary when live): “Signed by Microsoft. Updates automatically.”
   - **Developer build** (secondary): version, date, size, SHA-256, “Windows may warn you — here’s why.”
2. **System requirements**
   - Windows 10 1809+ / Windows 11, x64 (ARM64 when available), microphone, internet for cloud, optional local model.
3. **Install steps**
   - Store: open Store → Install → Open.
   - Direct: download → SmartScreen “More info” → “Run anyway” → install → launch.
   - Explain the warning without encouraging users to disable security.
4. **First dictation**
   - Paste Groq key (with a “Get a free key” guide and screenshots).
   - Choose shortcut.
   - Click a text box, press shortcut, speak, press again.
   - Confirm text appears.
5. **If something goes wrong**
   - Microphone permission, shortcut conflict, Groq 401/429, no internet, elevated app, terminal review.
   - Link to support.
6. **Verify the build**
   - SHA-256, GitHub attestation, source commit, release notes.
7. **Uninstall and delete data**
   - Settings → Remove key; uninstall; delete `%LOCALAPPDATA%\IvySay`; notes folder.

### Acceptance criteria

- The primary CTA is unambiguous.
- Direct download never masquerades as Store-signed.
- The page never tells users to disable Smart App Control, antivirus or Windows security.
- All version/checksum data comes from a single `downloads.json`.
- Download event fires with version and channel.

---

## 11. Privacy page

### Purpose

Be the canonical, plain-language explanation of data handling. It must match the app and survive scrutiny.

### Required sections

1. **The short version** — no account; key encrypted; history off; audio to Groq only while dictating.
2. **What stays on your PC** — key, preferences, dictionary, notes, optional history, diagnostics.
3. **What leaves your PC** — audio while dictating, transcript for formatting, optional nearby text, optional app name; exact list.
4. **Who receives it** — Groq; Microsoft Store if installed there; GitHub if updating; payment provider if paid; email provider if subscribed.
5. **Why** — transcription, formatting, updates, support, payments.
6. **How long** — no Ivy Say retention by default; Groq’s terms; local history retention; email list until unsubscribe.
7. **Your controls** — remove key, disable history, delete history, delete dictionary, uninstall, delete local data.
8. **Model training** — Ivy Say does not train on audio; Groq’s terms apply. Phrase exactly.
9. **Security limits** — DPAPI protects against other users, not malware running as you.
10. **Website analytics** — cookieless, no cross-site tracking, no PII.
11. **Email list** — purpose, double opt-in, unsubscribe, processor.
12. **Children** — not directed at children under 13/16.
13. **Changes and contact** — last updated, email.

### Acceptance criteria

- Reviewed against `docs/SECURITY.md` and actual network calls.
- No claim broader than the code.
- Linked from footer, download page, Store listing, app Settings.
- Printable and accessible.
- Dated and versioned.

---

## 12. Security and verify-build page

### Purpose

Turn the app’s security work into visible trust, and give technical users a way to verify the binary.

### Required sections

- **Trust model** — per-user app, no service, no elevation, no driver.
- **Key storage** — DPAPI current user, owner-only ACL, never plaintext.
- **Updates** — signed update manifest, pinned public key, SHA-256, no downgrade.
- **Store signing** — Microsoft Store re-signs MSIX; developer builds are unsigned.
- **Insertion safety** — no clipboard, focus re-verification, terminal review, no auto-retry.
- **No shell execution** — voice commands cannot run shell commands.
- **Limitations** — prompt injection, malware as same user, elevated apps, terminal detection best effort, unsigned builds.
- **Verify a build** — step-by-step SHA-256 and GitHub attestation.
- **Report a vulnerability** — email, PGP optional, response expectation.
- **Links** — `docs/SECURITY.md`, `docs/SECURITY-AUDIT.md`, `docs/UPDATES.md`.

### Acceptance criteria

- Technical claims match the code.
- No “military-grade”, “unhackable” or “zero-risk” language.
- A non-technical reader understands the short version.
- A technical reader can verify the build in under 5 minutes.

---

## 13. Pricing page

### Purpose

Make the cost legible in under 30 seconds, and support both BYO-key and future Pro/Team.

### Structure

1. **Headline:** `Simple pricing. No per-word games.`
2. **Three cards:** Free, Pro, Team.
3. **Feature comparison table.**
4. **Groq cost explainer:** “Ivy Say does not mark up Groq. You pay Groq directly. A typical 1,000-word day costs roughly…” — only with real calculations and a date.
5. **Local model note:** “Offline mode is coming; local models run on your PC.”
6. **Refund and cancellation.**
7. **FAQ:** What counts as a word? What if I run out? Can I use my own key? Is there a team trial? Do you offer student pricing?
8. **CTA:** Start free / Buy Pro / Contact for Team.

### Pricing assumptions (require founder approval)

| Plan | Price | Includes | Notes |
|---|---|---|---|
| Free | ₹0 | Core dictation, 3 languages, dictionary, snippets, notes | BYO Groq key |
| Pro | ₹999 / $29 one-time | Command Mode, per-app styles, encrypted history, priority support, 1 year updates; long-form when shipped | No subscription |
| Team | ₹499–799/user/month (planned) | Shared dictionary/snippets, admin setup, on-prem, priority support | Do not sell until the admin surface exists | Annual invoice |

### Acceptance criteria

- No “free” claim that hides a required paid key.
- No “unlimited” claim if Groq limits apply.
- Currency and tax treatment clear.
- Store IAP vs web checkout explained.
- Refund policy linked.
- If payments are not live, the page is a waitlist, not a fake checkout.

---

## 14. Comparison pages

### Pages

- `/compare/wispr-flow`
- `/compare/superwhisper`
- `/compare/windows-voice-typing`
- `/compare/dragon` (later)

### Structure

1. **H1:** “Ivy Say vs Wispr Flow: which Windows dictation app fits you?”
2. **Short verdict:** who each product is for.
3. **Comparison table:** price, platforms, account, offline, languages, privacy, max length, team.
4. **Where Ivy Say wins:** no account, multilingual code-switching, one-time Pro, Windows-native.
5. **Where the competitor wins:** 100+ languages, mobile apps, meeting notes, brand maturity.
6. **Cost example.**
7. **Migration/setup.**
8. **FAQ.**
9. **CTA.**

### Rules

- Facts dated and sourced.
- No trademark in domain names.
- No “best” claims without a methodology.
- No disparagement.
- Legal review before publishing.
- Update quarterly.

---

## 15. SEO landing pages

### Keyword map

| Page | Primary keyword | Secondary keywords | Intent |
|---|---|---|---|
| `/voice-typing-windows` | voice typing for Windows | Windows dictation, speech to text Windows | Commercial |
| `/hindi-voice-typing-windows` | Hindi voice typing Windows | Hindi dictation, Hindi speech to text | Commercial |
| `/punjabi-dictation-windows` | Punjabi dictation Windows | Punjabi voice typing, Gurmukhi dictation | Commercial |
| `/offline-dictation-windows` | offline dictation Windows | private dictation, local speech to text | Commercial |
| `/compare/wispr-flow` | Wispr Flow alternative | Wispr Flow Windows, Wispr Flow price | Comparison |
| `/compare/superwhisper` | Superwhisper alternative | Superwhisper Windows, local dictation | Comparison |
| `/compare/windows-voice-typing` | Windows Voice Typing alternative | Windows 11 voice typing | Comparison |
| `/dictation-for-developers` | dictation for developers | voice coding, VS Code dictation | Niche |
| `/voice-typing-for-accessibility` | voice typing accessibility | RSI dictation, dyslexia writing | Niche |

### Requirements per page

- Unique H1, title, meta description, intro and examples.
- 800–1,500 words of genuinely useful content, not keyword stuffing.
- At least one real screenshot or demo.
- Internal links to home, download, pricing, privacy.
- FAQ schema.
- Canonical and hreflang.
- No doorway pages; each must answer a distinct intent.

---

## 16. Support and troubleshooting

### Channels

- **Email:** `support@ivysay.app` (or a free alias until domain).
- **GitHub Issues:** bug reports and feature requests.
- **FAQ:** self-serve.
- **Diagnostics:** “Copy diagnostics” from the app, paste into the email/issue.

### SLA

- Best effort, 2 business days.
- No 24/7 promise.
- Security reports acknowledged within 3 business days.

### Required articles

- Install from Store.
- Install developer build and handle SmartScreen.
- Get a Groq key.
- Set a shortcut.
- Fix microphone permission.
- Fix shortcut conflict.
- Fix 401/429.
- Use offline mode (when available).
- Recover a failed dictation.
- Uninstall and delete data.
- Report a bug with diagnostics.

### Acceptance criteria

- Every error mentioned in the app has a support article.
- Contact link is one click from every page.
- No login required to read help.
- Users can copy diagnostics without sharing audio/transcripts.

---

## 17. Changelog and roadmap

### Changelog

- One entry per release: version, date, summary, fixes, known issues.
- Link to GitHub release and checksums.
- RSS/Atom feed.
- “Shipped” only.

### Roadmap

- Maximum five items.
- Status: Exploring / Building / Next.
- No dates unless committed.
- No roadmap item in pricing or hero.

### Acceptance criteria

- Latest release visible on home/footer.
- Changelog and Store release notes agree.
- “Coming” labels are consistent.

---

## 18. Legal pages

### Terms of use

- Acceptance, licence, permitted use, restrictions, third-party services, no warranty, limitation of liability, termination, governing law, contact.
- Not legal advice; review with a lawyer before paid launch.

### Privacy policy

- As Section 11.

### Refund policy

- 30-day money-back guarantee for Pro, if launched.
- How to request, processing time, exclusions.
- Store purchases follow Microsoft’s refund policy; explain.

### Accessibility statement

- Conformance target, known limitations, contact, date.

### Cookie policy

- Only if cookies are used. Prefer cookieless analytics and no banner.

### Acceptance criteria

- Linked in footer and checkout.
- Versioned with effective date.
- Store listing links match.
- Contact method works.

---

## 19. Store and listing assets

### Microsoft Store listing

| Field | Draft |
|---|---|
| App name | Ivy Say — Voice Typing |
| Subtitle | Private dictation for Windows |
| Category | Productivity |
| Age rating | 3+ |
| Short description | Press a key, speak, and clean text appears in any Windows app. English, Hindi, Punjabi. No account. |
| Keywords | voice typing, dictation, speech to text, Hindi, Punjabi, Windows, privacy, offline, accessibility |
| Website | `https://ivysay.app` (or GitHub Pages until domain) |
| Privacy policy | `/privacy` |
| Support | `/support` |
| System requirements | Windows 10 1809+, x64/ARM64, microphone, internet for cloud, optional local model |
| Screenshots | 5: Gmail, Hindi/Punjabi, privacy, Command Mode, Notes |
| Package | MSIX, Store-signed |
| Release notes | Changelog entry |

### Asset specifications

- Store icon: 300×300 PNG.
- Hero/OG image: 1200×630 PNG/JPG.
- Screenshots: 1920×1080, 1366×768, 1280×800; no fake UI.
- Demo video: 30s 16:9; 15s 9:16 for social.
- Captions: WebVTT + burned-in option.
- Favicon: 32/180/512.
- Press kit: logo, founder photo, product shots, one-paragraph description.

### Other listings

| Channel | Asset | Angle | Priority |
|---|---|---|---|
| GitHub Releases | Installer, checksums, release notes | Developer build | P0 |
| winget | Manifest | Command-line install | P1 |
| Product Hunt | Gallery, tagline, first comment | “Voice typing that speaks Hindi, Punjabi and English” | P1 |
| Hacker News | Show HN post | “I built a private Windows dictation app” | P1 |
| Reddit | r/Windows, r/India, r/developersIndia | Only where self-promotion is allowed | P2 |
| AlternativeTo / Slant | Listing | “Wispr Flow alternative” | P2 |
| Indie Hackers / BetaList / Uneed | Launch listing | Design partners | P2 |

---

## 20. Design system

### 20.1 Brand direction

Calm, editorial, botanical, precise. The site should feel like a well-made Windows tool, not an AI startup.

### 20.2 Tokens

| Token | Value | Use |
|---|---|---|
| Paper | `#F3F6EC` | Page background |
| White | `#FFFFFF` | Cards |
| Ink | `#14221B` | Text |
| Moss | `#2F6B3A` | Primary accent |
| Leaf | `#5FD39A` | Success/highlight |
| Amber | `#FFB454` | Attention |
| Destructive | `#B3261E` | Errors |
| Muted | `#5E6B62` | Secondary text |
| Hairline | `#D8DFD2` | Borders |

### 20.3 Typography

- Display: **Afacad Flux** 600/700.
- Body: **Instrument Sans** 400/500.
- Mono: **Source Code Pro** 400/500.
- Self-host WOFF2; subset Latin + Devanagari + Gurmukhi; `font-display: swap`.
- Base 16px; body line-height 1.6; display line-height 1.05–1.15.

### 20.4 Layout

- Max width 1200px; text column 680px.
- 12-column grid; 24px gutters; 96–160px section spacing.
- Hero split 48/52 on desktop; stacked on mobile.
- Cards: 16px radius, 1px hairline, no glassmorphism.
- Leaf-shaped corner accent used sparingly.

### 20.5 Components

- Sticky header.
- Primary/secondary/quiet buttons.
- Store badge.
- Demo player.
- Feature card.
- Language chip.
- Privacy diagram.
- Pricing card.
- Comparison table (scrollable on mobile).
- FAQ accordion.
- Email form.
- Footer.
- Toast/banner for launch/news.
- 404 illustration.

### 20.6 Motion

- Vine draws on scroll (once).
- Pill morphs in the demo.
- Text types in the demo.
- Buttons press in.
- All non-essential motion disabled under `prefers-reduced-motion`.
- No parallax that causes motion sickness.

### 20.7 Imagery

- Real screenshots and screen recordings.
- Botanical line art as accent.
- One authentic founder photo for the About page.
- No generic stock photos of people wearing headsets.
- No AI-generated “product” screenshots.

### 20.8 Copy rules

- Headlines under 10 words.
- Body sentences under 20 words.
- No internal vocabulary: “formatter”, “pipeline”, “DPAPI”, “Groq” only where necessary.
- Explain acronyms on first use.
- Use “voice typing” and “dictation” naturally.
- Use “coming” only for roadmap.

---

## 21. Technical architecture

### 21.1 Repository and hosting

- New repository: `ivy-say-site`.
- Static site; GitHub Pages.
- Optional Cloudflare in front for CDN, headers and analytics.
- Custom domain later (`ivysay.app` or `ivysay.in`); GitHub Pages URL until then.
- No CMS, no database, no server.

### 21.2 Stack

Preferred:

- **Astro** for components and content collections, output static.
- Or hand-written HTML/CSS with a small build script.
- No React/Vue runtime unless needed.
- No jQuery, no Bootstrap, no icon font.

### 21.3 Structure

```text
ivy-say-site/
  src/
    components/
      Header.astro
      Hero.astro
      Demo.astro
      FeatureGrid.astro
      PrivacyDiagram.astro
      PricingTable.astro
      ComparisonTable.astro
      Faq.astro
      CtaBand.astro
      Footer.astro
    layouts/
      Base.astro
    pages/
      index.astro
      download.astro
      privacy.astro
      security.astro
      pricing.astro
      support.astro
      changelog.astro
      terms.astro
      compare/
      [locale]/
    content/
      faq.json
      features.json
      downloads.json
      pricing.json
      changelog.json
      seo.json
    styles/
      tokens.css
      global.css
  public/
    fonts/
    images/
    video/
    og/
  scripts/
    check-links.mjs
    check-downloads.mjs
```

### 21.4 Content sources

- `downloads.json`: version, date, size, SHA-256, Store URL, GitHub URL.
- `pricing.json`: plans, prices, features, currency.
- `features.json`: name, status (shipped/next), icon, copy.
- `faq.json`: question, answer, category.
- `changelog.json`: version, date, notes.
- `seo.json`: title, description, keywords per page.

A single source of truth prevents the site, Store listing and app release from disagreeing.

### 21.5 Forms and email

- Buttondown, Substack or Formspree free tier.
- Double opt-in.
- Honeypot + rate limit.
- Privacy notice next to the field.
- No email address in analytics.

### 21.6 Headers and security

- Strict CSP; no inline scripts except hashed.
- HSTS.
- `X-Content-Type-Options: nosniff`.
- `Referrer-Policy: strict-origin-when-cross-origin`.
- `Permissions-Policy` denying camera, geolocation, microphone.
- No third-party scripts unless necessary.

### 21.7 CI

- Build on pull request.
- HTML validation.
- Broken-link check.
- Lighthouse CI budgets.
- Axe accessibility check.
- Deploy on `main`.
- Preview deploy per PR if cheap.

---

## 22. SEO requirements

| ID | Requirement | Priority |
|---|---|---|
| SEO-001 | Unique title/meta per page | P0 |
| SEO-002 | One H1 per page; logical H2/H3 | P0 |
| SEO-003 | Canonical URLs | P0 |
| SEO-004 | Sitemap and robots.txt | P0 |
| SEO-005 | JSON-LD `SoftwareApplication` + `FAQPage` | P0 |
| SEO-006 | Open Graph and Twitter cards | P0 |
| SEO-007 | Internal links from home to key pages | P1 |
| SEO-008 | Comparison pages cite sources and dates | P1 |
| SEO-009 | Hindi/Punjabi hreflang | P2 |
| SEO-010 | No keyword stuffing or doorway pages | P0 |
| SEO-011 | 301 redirects for renamed URLs | P1 |
| SEO-012 | Search Console and Bing verification | P0 |

### Title templates

- Home: `Ivy Say — Private Voice Typing for Windows (English, Hindi, Punjabi)`
- Download: `Download Ivy Say for Windows — Free Voice Typing`
- Hindi: `Hindi Voice Typing for Windows — Ivy Say`
- Punjabi: `Punjabi Dictation for Windows — Ivy Say`
- Compare: `Ivy Say vs Wispr Flow — Which Windows Dictation App?`

### Meta description template

`Press one key, speak, and clean text appears in any Windows app. English, Hindi, Punjabi. No account. Free to start.`

---

## 23. Analytics and consent

### Principles

- Cookieless by default.
- No personal data, no cross-site tracking, no fingerprinting.
- No consent banner unless legally required.
- No analytics on `/privacy` form submissions beyond an aggregate event.
- No advertising pixels.

### Recommended tool

Cloudflare Web Analytics or Plausible. Both are lightweight and privacy-friendly. Choose one; do not stack.

### Event schema

| Event | Trigger | Properties |
|---|---|---|
| `page_view` | Page load | path, referrer, locale |
| `cta_click` | Any CTA | cta_id, location, target |
| `download_click` | Download button | channel (store/github), version, os |
| `store_click` | Store badge | placement |
| `demo_play` | Demo interaction | clip_id, tab |
| `pricing_view` | Pricing section in viewport | plan_count |
| `faq_open` | FAQ expanded | question_id |
| `email_submit` | Form success | source |
| `compare_view` | Comparison page | competitor |
| `lang_switch` | Language selector | from, to |
| `support_click` | Support link | placement |

### Funnel

`visit → demo play → download click → install → first dictation`

The website can measure the first three. Install and first dictation require a post-download survey, email cohort or future app telemetry (opt-in). Do not fabricate them.

### Dashboards

- Weekly: visitors, CTA conversion, download clicks, email signups, top pages.
- Monthly: SEO impressions/clicks, Store page views/conversion, support volume.
- Quarterly: cohort activation, willingness to pay, competitor traffic.

---

## 24. Accessibility requirements

| ID | Requirement | Priority |
|---|---|---|
| A11Y-001 | WCAG 2.2 AA | P0 |
| A11Y-002 | Keyboard-only navigation | P0 |
| A11Y-003 | Visible focus | P0 |
| A11Y-004 | Semantic headings/landmarks | P0 |
| A11Y-005 | Alt text for informative images | P0 |
| A11Y-006 | Captions and transcripts for video | P0 |
| A11Y-007 | 4.5:1 text contrast | P0 |
| A11Y-008 | 200% zoom without loss | P0 |
| A11Y-009 | Reduced motion | P0 |
| A11Y-010 | Form labels and error messages | P0 |
| A11Y-011 | No keyboard traps | P0 |
| A11Y-012 | Screen-reader tested | P1 |
| A11Y-013 | 44px minimum targets | P0 |
| A11Y-014 | `lang` attributes per locale | P1 |

Test with Windows Narrator, NVDA, keyboard only, 200% zoom and mobile.

---

## 25. Performance requirements

| Metric | Budget |
|---|---:|
| LCP | <1.5s on 4G |
| INP | <200ms |
| CLS | <0.1 |
| Total JS | <100KB compressed |
| Fonts | <150KB per page |
| Above-fold images | <500KB |
| Demo video | lazy-loaded; poster <150KB |
| TTFB | <200ms |
| Lighthouse performance | 95+ |

Techniques: static HTML, self-hosted fonts, AVIF/WebP, responsive images, lazy video, no heavy libraries, CDN, cache headers.

---

## 26. Website security and privacy

- No backend, no database, no user accounts.
- Forms post to a reputable provider; no PII in analytics.
- No secrets in the repo.
- CSP and security headers.
- Dependency minimalism; no npm package without review.
- Download links point to official GitHub releases or Store.
- Checksums published and verified in CI.
- If the site is compromised, users can still verify binaries independently.
- Contact email protected from scrapers (simple obfuscation; no CAPTCHA unless spam).

---

## 27. Localization

### Phase 1

- English only.
- Hindi and Punjabi pages as Phase 2; do not machine-translate the entire site without native review.

### Phase 2

- `/hi` and `/pa` home pages.
- Localized hero, features, privacy summary, FAQ, download instructions.
- Localized screenshots where the app UI is English; show the language spoken, not a fake localized UI.
- Currency INR/USD.
- `hreflang` and language selector.
- Native review for Hindi/Punjabi.
- Do not translate legal pages without review.

---

## 28. Conversion optimization

### Hypotheses

1. A concrete product demo converts better than an abstract hero illustration.
2. “Speak. It types. Everywhere.” outperforms a feature-led headline.
3. A Store badge converts better than an unsigned download.
4. Showing the price (even “free”) reduces bounce.
5. A privacy diagram increases trust more than a policy link.
6. A sticky mobile CTA increases download clicks.

### Experiments

| Test | Variant A | Variant B | Metric |
|---|---|---|---|
| Hero headline | “Speak. It types. Everywhere.” | “Voice typing for Windows.” | CTA click |
| Hero visual | Demo video | Static screenshot | Download click |
| CTA | “Download for Windows — free” | “Get Ivy Say — free” | Download click |
| Pricing | Free + Pro | Free only | Email signup |
| Social proof | Design partners | No proof | Bounce |

Do not run A/B tests until there is enough traffic for statistical significance. Start with 5-user qualitative tests.

### Guardrails

- No fake countdowns.
- No pre-checked email consent.
- No hidden Groq costs.
- No “free” if a paid key is mandatory without explanation.
- No exit-intent popups.

---

## 29. Content operations

### Ownership

- Founder: product facts, pricing, roadmap, approvals.
- Writer/contractor: copy, SEO pages, changelog.
- Designer: visuals, screenshots, store assets.
- Engineer: build, analytics, performance.
- External advisor: legal/privacy review before paid launch.

### Cadence

- Weekly: broken-link check, download checksum check, support inbox.
- Per release: changelog, download manifest, screenshots if UI changed, Store notes.
- Monthly: analytics review, FAQ updates.
- Quarterly: competitor facts, privacy policy review, SEO audit.
- Annually: legal review, accessibility audit.

### Source of truth

- App release: GitHub release + `downloads.json`.
- Pricing: `pricing.json`.
- Features: `features.json`.
- FAQ: `faq.json`.
- Changelog: `changelog.json`.

No copy-pasted version numbers.

---

## 30. QA and acceptance

### Definition of done

- All P0 requirements implemented.
- All links return 200 (except intentional external).
- Lighthouse 95+ performance/accessibility/SEO.
- No console errors.
- No horizontal scroll at 320px.
- Keyboard-only path works.
- Screen reader reads hero, CTA and FAQ.
- Privacy/security claims verified against app.
- Store/download links verified.
- Checksums match release.
- Analytics events fire.
- Email form works with double opt-in.
- 404 works.
- OG image renders on X/LinkedIn/WhatsApp.
- Tested on Chrome, Edge, Firefox, Safari, iOS Safari, Android Chrome.
- Tested at 320, 390, 768, 1024, 1366, 1920.
- Tested at 200% zoom.

### Page acceptance criteria

| Page | Must have |
|---|---|
| Home | Hero, demo, features, privacy, pricing preview, FAQ, CTA |
| Download | Store + developer build, checksums, install steps, troubleshooting |
| Privacy | Data map, third parties, retention, controls, contact |
| Security | Trust model, limitations, verify build, report vulnerability |
| Pricing | Free/Pro/Team, Groq cost, refund, FAQ |
| Compare | Dated facts, verdict, CTA, sources |
| Support | Install, mic, key, shortcut, recovery, uninstall |
| Changelog | Version, date, notes, known issues |
| 404 | Helpful links, search, home CTA |

---

## 31. Launch plan and milestones

| Milestone | Timing | Owner | Exit criteria |
|---|---|---|---|
| PRD approved | Week 0 | Founder | Decisions in Section 35 resolved |
| Copy deck | Week 1 | Founder/Writer | Hero, features, privacy, pricing approved |
| Demo recorded | Week 1 | Founder | 30s 16:9 + 15s 9:16, captions |
| Screenshots | Week 1 | Designer | 5 Store + 6 site images |
| Site build | Week 2 | Engineer | Pages, components, responsive |
| Privacy/security/legal | Week 2 | Founder/Advisor | Reviewed against app |
| Store assets | Week 3 | Founder | Listing copy, screenshots, MSIX |
| QA | Week 3 | Engineer | Lighthouse, links, a11y, mobile |
| Soft launch | Week 4 | Founder | 20 design partners, feedback |
| Public launch | Week 4 | Founder | Site live, Store submitted/live, launch posts |
| Post-launch review | Week 5 | Founder | Metrics, fixes, next experiments |

### Launch day checklist

- [ ] Site deployed with HTTPS
- [ ] Store listing live or “coming soon” accurate
- [ ] Download links verified
- [ ] Checksums published
- [ ] Privacy, terms, security pages live
- [ ] Support inbox monitored
- [ ] Analytics events verified
- [ ] Email form tested
- [ ] OG images tested
- [ ] 404, sitemap, robots
- [ ] Product Hunt / Show HN / community posts scheduled
- [ ] 10 design partners notified
- [ ] Rollback plan: previous deploy tag

---

## 32. Roles and responsibilities

At zero capital, the founder wears most hats. This is the minimum split:

| Area | Owner | Support |
|---|---|---|
| Product decisions | Founder | Advisors |
| Copy | Founder | Writer/editor |
| Design | Founder/designer | — |
| Build | Founder/engineer | — |
| Privacy/security claims | Founder | Security reviewer |
| Legal | Founder | Lawyer (before paid launch) |
| Store submission | Founder | — |
| Support | Founder | Community |
| Analytics | Founder | — |
| Launch/community | Founder | Design partners |

---

## 33. Risks and mitigations

| Risk | Impact | Likelihood | Mitigation |
|---|---|---|---|
| Store rejects MSIX | High | Medium | Test packaging early; fallback to direct build + SignPath if OSS |
| Unsigned direct download kills conversion | High | High | Store first; checksums; honest warning; design-partner focus |
| Privacy claim exceeds app behavior | High | Medium | Review against code; legal review; plain data map |
| Competitor facts go stale | Medium | High | Date every claim; quarterly review; link sources |
| No testimonials at launch | Medium | High | Design-partner quotes; no fake proof |
| Pricing uncertainty | Medium | High | Launch free; validate Pro with 20 users before checkout |
| Traffic too low for A/B tests | Medium | High | Qualitative tests; no fake significance |
| MSIX breaks startup/hotkey/notes | High | Medium | Prototype early; test on clean Windows 10/11 |
| Support load overwhelms founder | Medium | Medium | FAQ, diagnostics, best-effort SLA |
| Legal/tax burden of paid sales | Medium | Medium | Merchant of record; advisor; delay payments |
| Hindi/Punjabi quality inconsistent | High | Medium | Real demos; don’t overclaim; tester cohort |
| Website becomes a maintenance burden | Medium | Medium | Static, no CMS, single source of truth |

---

## 34. Open questions and decisions required

| ID | Question | Recommendation | Owner |
|---|---|---|---|
| D1 | Is Pro one-time or subscription? | One-time ₹999/$29 with 1 year updates | Founder |
| D2 | Is the Store the primary channel? | Yes; GitHub is developer build | Founder |
| D3 | Individual or company Store account? | Decide before publishing; cannot convert later | Founder |
| D4 | Custom domain now or later? | Later; GitHub Pages first | Founder |
| D5 | Payment provider? | Merchant of record; validate India payouts | Founder |
| D6 | Can we claim “no training”? | Only if true for Ivy Say and Groq terms checked | Founder/Advisor |
| D7 | Is local/offline mode shipping soon? | Do not put in hero/pricing until shipped | Founder |
| D8 | What is the real installer size? | Measure and show; do not guess | Engineer |
| D9 | Which languages ship? | Only English/Hindi/Punjabi until tested | Founder |
| D10 | Do we have testimonials? | If not, use design-partner proof | Founder |
| D11 | What is the support email/domain? | Use a free alias until domain | Founder |
| D12 | Is there a legal entity? | Needed for paid sales and Store company account | Founder |
| D13 | Do we need a cookie banner? | No if cookieless; verify legal | Advisor |
| D14 | Who owns translations? | Native reviewer, not machine-only | Founder |
| D15 | Is ARM64 supported? | Build and test before claiming | Engineer |

---

## 35. Out of scope

- Web app, account dashboard, billing portal, team admin.
- CMS, blog platform, forum, community.
- Live chat, 24/7 support, phone support.
- Public status page without monitored service.
- Mobile app marketing before mobile ships.
- Paid ads, affiliate program, influencer campaign.
- Dark mode and personalization.
- Full localization beyond English/Hindi/Punjabi.
- A/B testing platform before traffic.
- Meeting notes/notetaker marketing.
- Enterprise compliance claims (SOC 2, HIPAA) before certification.

---

## 36. Appendix A — Home page copy deck

### Hero

**Eyebrow:** VOICE TYPING FOR WINDOWS

**H1:** Speak. It types. Everywhere.

**Subhead:** Press one key, talk naturally, press again. Ivy Say turns messy speech into clean text in Gmail, Word, Slack, Notion, VS Code — in English, Hindi, or Punjabi. No account.

**Primary CTA:** Download for Windows — free

**Secondary CTA:** Watch the 30-second demo →

**Trust line:** Windows 10/11 · No account · Your key stays on your PC · Audio goes to Groq only while you dictate.

### Problem

**H2:** You think faster than you type.

Typing is about 40 words a minute. Speaking is closer to 150. But most voice tools ask for an account, a monthly subscription and your audio — then leave you correcting their mistakes.

Ivy Say is different: one key, your words, clean text in the app you were already using.

### How it works

**H2:** Three steps. No new app to learn.

1. **Press your key.** Toggle or hold — your choice.
2. **Speak naturally.** Say “um”, change your mind, correct yourself.
3. **Press again.** Clean text lands at your cursor.

Works in standard Windows text fields. Terminal and elevated apps get a review step instead of automatic insertion.

### Feature pillars

**H2:** Made for the way you actually write.

- **Messy speech in. Clean text out.** Fillers disappear. “Send it Tuesday — no, Thursday” becomes Thursday.
- **Every app. No plugins.** If you can type in it, Ivy Say can type into it.
- **Your languages, mixed.** English, Hindi, Punjabi — switch mid-sentence.
- **Private by default.** No account. Key encrypted. History off unless you turn it on.

### Language

**H2:** English, Hindi, Punjabi — mixed the way you actually talk.

Say “Kal meeting hai at 3, send the deck by 2.” Ivy Say keeps the Hindi and the English in one sentence, without making you switch modes.

Auto-detect the language, or pin one. Add the names it gets wrong once, and it remembers.

### Privacy

**H2:** Your words are yours.

No account. No profile. No ads. Ivy Say does not train on your audio. Groq’s terms apply.

- Your Groq key is encrypted with Windows DPAPI.
- Audio is sent to Groq only while you dictate.
- History is off by default. If you turn it on, it is encrypted and local.
- Delete your key and history in one click.

**Link:** Read exactly what leaves your PC →

### Final CTA

**H2:** Your next sentence doesn’t need a keyboard.

Press one key. Speak. Get clean text in the app you were already using.

**CTA:** Download for Windows — free

**Trust:** No account. Windows 10/11. English, Hindi, Punjabi.

---

## 37. Appendix B — Feature inventory and page placement

| Feature | Status | Hero | Grid | Pricing | FAQ | Store |
|---|---|---|---|---|---|---|
| One-key dictation | Shipped | Yes | Yes | Free | Yes | Yes |
| Toggle/hold | Shipped | — | Yes | Free | Yes | Yes |
| Clean-up | Shipped | Yes | Yes | Free | Yes | Yes |
| Any Windows app | Shipped | Yes | Yes | Free | Yes | Yes |
| English/Hindi/Punjabi | Shipped | Yes | Yes | Free | Yes | Yes |
| Personal dictionary | Shipped | — | Yes | Free | Yes | Yes |
| Spoken formatting | Shipped | — | Yes | Free | Yes | Yes |
| Command Mode | Shipped | — | Yes | Pro | Yes | Yes |
| Snippets | Shipped | — | Yes | Free | Yes | Yes |
| Notes | Shipped | — | Yes | Free | Yes | Yes |
| Undo | Shipped | — | Yes | Free | Yes | Yes |
| Per-app styles | Shipped | — | Yes | Pro | Yes | Yes |
| Encrypted history | Shipped | — | Yes | Pro | Yes | Yes |
| Tray/recovery | Shipped | — | Yes | Free | Yes | Yes |
| First-run onboarding | Shipped | — | Yes | Free | Yes | Yes |
| Local diagnostics | Shipped | — | Support page | Free | — | — |
| Dictation past 2 minutes | Shipped | — | Yes | Free | Yes | Yes |
| Long-form | Planned | No | Roadmap | Pro later | Yes | No |
| Offline/local | Planned | No | Roadmap | Pro later | Yes | No |
| Mobile | Planned | No | Roadmap | — | Yes | No |
| Team | Planned | No | — | Team | Yes | No |

---

## 38. Appendix C — Analytics event map

| Funnel step | Event | Where | Notes |
|---|---|---|---|
| Arrival | `page_view` | All pages | Path, referrer, locale |
| Interest | `demo_play` | Home hero/demo | Clip ID |
| Consideration | `pricing_view` | Home/pricing | Plan count |
| Intent | `cta_click` | All CTA | CTA ID, placement |
| Conversion | `download_click` | Download/home | Channel, version |
| Store | `store_click` | Header/hero/download | Placement |
| Email | `email_submit` | Footer/launch | Source |
| Trust | `security_view` | Security page | — |
| Language | `lang_switch` | Header | From/to |
| Support | `support_click` | Footer/FAQ | Placement |

No PII. No email addresses in analytics. No cross-site identifiers.

---

## 39. Appendix D — SEO content brief template

```text
URL:
Primary keyword:
Secondary keywords:
Search intent:
Title (≤60 chars):
Meta description (≤155 chars):
H1:
Intro (40–60 words):
Sections:
  1. What is [keyword]?
  2. How Ivy Say does it
  3. Real example / screenshot
  4. Privacy and pricing
  5. Setup steps
  6. FAQ (3–5)
  7. CTA
Internal links:
Schema: SoftwareApplication + FAQPage
Last reviewed:
```

---

## 40. Appendix E — Store listing draft

**Name:** Ivy Say — Voice Typing  
**Subtitle:** Private dictation for Windows  
**Short description:** Press a key, speak, and clean text appears in any Windows app. English, Hindi, Punjabi. No account.

**Full description:**

Ivy Say is a private voice keyboard for Windows. Press one key, speak naturally, and press again. Your words appear as clean text in Gmail, Outlook, Word, Slack, Notion, VS Code and any standard Windows text field.

- Works in any app you can type in.
- Removes fillers and fixes self-corrections.
- English, Hindi and Punjabi — mixed naturally.
- Add names it mishears to your personal dictionary.
- Say “new line” or “bullet point” to format as you speak.
- No account. Your key is encrypted on your PC.
- History is off by default. Delete everything in one click.

Free to start. Bring your own Groq key, or use a local model when available. No Ivy Say subscription.

**Keywords:** voice typing, dictation, speech to text, Hindi, Punjabi, Windows, privacy, offline, accessibility.

**Screenshots:** Gmail dictation; Hindi/Punjabi; privacy panel; Command Mode; Notes.

**Category:** Productivity.  
**Age rating:** 3+.  
**System requirements:** Windows 10 1809+, x64/ARM64, microphone, internet for cloud, optional local model.

---

## 41. Appendix F — Launch checklist

- [ ] PRD approved
- [ ] Hero copy tested with 5 users
- [ ] Demo recorded with captions
- [ ] Screenshots captured on clean Windows
- [ ] Home page built
- [ ] Download page built
- [ ] Privacy page reviewed against app
- [ ] Security page reviewed against audit
- [ ] Terms and refund policy drafted
- [ ] Pricing approved or replaced with waitlist
- [ ] Store account created
- [ ] MSIX package tested
- [ ] Store listing assets ready
- [ ] Download manifest and SHA-256
- [ ] GitHub release notes
- [ ] Changelog live
- [ ] Support inbox monitored
- [ ] Email form double opt-in
- [ ] Analytics events verified
- [ ] Lighthouse 95+
- [ ] Axe zero critical issues
- [ ] Keyboard-only pass
- [ ] Screen-reader pass
- [ ] Mobile pass
- [ ] 404 and redirects
- [ ] Sitemap and robots
- [ ] OG images tested
- [ ] Product Hunt / Show HN drafts
- [ ] Design partners notified
- [ ] Rollback deploy tag
- [ ] Post-launch metrics review scheduled

---

## 42. Appendix G — Comparison fact sheet

Before publishing any comparison, verify and date:

| Fact | Source | Checked |
|---|---|---|
| Wispr Flow platform, languages, price | Wispr Flow plans/product page | Dec 2026 |
| Superwhisper platform, local models, price | Superwhisper site | Dec 2026 |
| Windows Voice Typing platform/limits | Microsoft docs | Dec 2026 |
| Ivy Say platform, languages, price | This repo / app | Every release |
| Store signing/fees | Microsoft Store docs | Dec 2026 |

Do not publish a comparison without a source link and a “last checked” date.

---

## 43. Appendix H — Asset checklist

- Logo SVG + PNG.
- Favicon 32/180/512.
- OG image 1200×630.
- Store icon 300×300.
- Hero demo 30s 16:9 (MP4/WebM).
- Social demo 15s 9:16.
- Poster images.
- 6 site screenshots.
- 5 Store screenshots.
- Founder photo.
- Privacy diagram SVG.
- Comparison table data.
- Testimonial photos/permissions.
- Press kit ZIP.

---

## 44. Appendix I — Open content questions

1. Do we say “free” if a Groq key is required? Recommendation: “Free app. Bring your own key; you pay Groq directly.”
2. Do we mention Groq by name in the hero? Recommendation: trust line, not hero.
3. Do we show the 32-minute memory-safety stop? Recommendation: FAQ only, stated plainly; never market “unlimited” or “endless” dictation.
4. Do we mention Windows-only? Yes, in hero trust line.
5. Do we mention Hindi/Punjabi in the H1? Recommendation: subhead, not H1.
6. Do we show pricing before the Store launch? Recommendation: preview only; no checkout.
7. Do we use “AI”? Recommendation: sparingly; “voice typing” first.
8. Do we show the roadmap? Recommendation: small block, shipped features first.
9. Do we use customer logos? Only with written permission.
10. Do we claim “no training”? Only after legal/privacy review.

---

**End of PRD.**
