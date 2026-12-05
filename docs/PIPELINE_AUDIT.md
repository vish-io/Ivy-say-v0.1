# Dictation pipeline audit

This audit describes code-level findings, not proof of live model quality or Windows delivery.

## Formatter and fidelity

- The system prompt treats speech and optional context as untrusted data. Escaping preserves the envelope but is not a prompt-injection boundary.
- The lexical rejection system had unmeasured accuracy and rejected legitimate corrections in reported tests, so it was removed at the user's request. Nonempty complete model output is not checked for semantic fidelity or prompt injection before insertion. Prompts, token overlap and model selection cannot guarantee that an answer, a changed negation or malicious output will be caught. Review-every-dictation remains available. Direct streaming can type partial output; never retry after partial insertion.
- Empty or incomplete provider responses still fail, and network/model fallback remains separate from semantic rejection. Failures can fall back to raw transcript text. Quick Notes does not save when formatting fails.

## Insertion

- SendInput accepting every event is not proof that the target rendered those characters. The user's controlled sample showed 7/7 corruptions in Notepad and 7/7 correct elsewhere on their Windows 11 setup; this is evidence of a target-specific failure, not a confirmed cause. Comparison and history display the text sent, not a verified target readback. History must not be treated as proof of delivery.
- Never automatically replay after uncertain or partial insertion: it may duplicate text or run commands. Clipboard paste can expose text to clipboard history and other apps, overwrite existing content and cause actions; changing to it by default is not a safe untested fix. UI Automation readback may hang, be unavailable, disclose sensitive fields or fail to identify the exact inserted range. Focus checks also cannot eliminate races after events are queued.
- Next step: reproduce with a Windows 11 Notepad integration harness using synthetic text; compare SendInput batches, carefully paced events and an explicitly initiated paste while measuring text actually received, including Unicode, focus changes and partial writes. Test other apps, versions and keyboard layouts. Only choose a delivery change after observing a reproducible benefit and its security/latency trade-offs. Any post-insertion verification must be opt-in or strictly bounded and privacy-safe; do not automatically retry on an inconclusive read.

## Evaluation and latency

Compare both formatter models on identical raw transcripts, including long-distance corrections, negation, multiple independent facts and adversarial dictated instructions. Human-review the actual outputs and failures, including false rejections. The local mock tests do not call Groq and passing them cannot establish semantic accuracy. A separate model verifier may help some ambiguous cases but is fallible, can be injection-influenced and increases latency; measure before adopting. Preserve the existing no-extra-call fast path and never turn a verifier into an unconditional approval authority.
