# Dictation pipeline audit

This audit describes code-level findings, not proof of live model quality or Windows delivery.

## Formatter and fidelity

- The system prompt treats speech and optional context as untrusted data, and asks the formatter to retain only clearly superseded wording. XML escaping helps preserve the envelope but is not an injection boundary. A malicious or mistaken model response can still pass heuristics.
- In batch mode a local lexical check flags some missing negations, question changes and expansions, retries once and otherwise falls back to safe transcript text. This is not semantic validation: it can reject valid paraphrases or accept changed meaning. The full-dictation test reported both drafts rejected for missing negation; inspect the opt-in comparison window's rejected drafts to distinguish a good paraphrase from a harmful omission. Do not assume either outcome.
- The former prompt example removed a negative reason while the checker demanded an explicit negation; it now retains that reason. That does not guarantee model compliance. The checker now recognizes typographic apostrophes and does not ignore a negation merely because a correction cue appeared earlier. A later cue can still be unrelated to an earlier negation; even a retained negation can refer to the wrong fact. Tests demonstrate selected cases, not semantic correctness or injection resistance.
- The question guard uses token overlap, so it can reject legitimate rewording and miss harmful outputs. Direct streaming can type content before fidelity checks; after any partial direct output there is no safe automatic retry. Default batch mode waits for complete output.
- Formatter failures still preserve a transcript rather than silently discarding the dictation. A raw fallback is not equivalent to formatted output. Quick Notes now refuses to save on a fidelity rejection, as it already did on other formatting failures; the user can recover text explicitly.

## Insertion

- SendInput accepting every event is not proof that the target rendered those characters. The user's controlled sample showed 7/7 corruptions in Notepad and 7/7 correct elsewhere on their Windows 11 setup; this is evidence of a target-specific failure, not a confirmed cause. Comparison and history display the text sent, not a verified target readback. History must not be treated as proof of delivery.
- Never automatically replay after uncertain or partial insertion: it may duplicate text or run commands. Clipboard paste can expose text to clipboard history and other apps, overwrite existing content and cause actions; changing to it by default is not a safe untested fix. UI Automation readback may hang, be unavailable, disclose sensitive fields or fail to identify the exact inserted range. Focus checks also cannot eliminate races after events are queued.
- Next step: reproduce with a Windows 11 Notepad integration harness using synthetic text; compare SendInput batches, carefully paced events and an explicitly initiated paste while measuring text actually received, including Unicode, focus changes and partial writes. Test other apps, versions and keyboard layouts. Only choose a delivery change after observing a reproducible benefit and its security/latency trade-offs. Any post-insertion verification must be opt-in or strictly bounded and privacy-safe; do not automatically retry on an inconclusive read.

## Evaluation and latency

Compare both formatter models on identical raw transcripts, including long-distance corrections, negation, multiple independent facts and adversarial dictated instructions. Human-review the actual outputs and failures, including false rejections. The local mock tests do not call Groq and passing them cannot establish semantic accuracy. A separate model verifier may help some ambiguous cases but is fallible, can be injection-influenced and increases latency; measure before adopting. Preserve the existing no-extra-call fast path and never turn a verifier into an unconditional approval authority.
