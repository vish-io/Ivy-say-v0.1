# Privacy

Pre-roll is off by default. When enabled with Keep Microphone Ready, Ivy Say holds up to the most recent 500 ms of microphone audio in process memory before a shortcut. You can delete the buffered audio or turn pre-roll off in Settings. The buffer is not sent before a dictation starts and is cleared when consumed, paused, stopped, disabled, the device changes, or the app exits.

Once a dictation starts, the consumed pre-roll is part of its normal Groq transcription audio. The existing in-session chunk retry and full-recording fallback may send the captured audio again through that same transcription path; an explicit retry of a failed dictation may also resend it. It is not sent to warmup, formatting, diagnostics or updates. Ivy Say does not write pre-roll audio or its hash to its files, history or diagnostic reports. If a dictation used pre-roll, no audio is saved for that history entry, even when audio history is enabled; transcript and result may still be saved under the existing opt-in. Windows paging and crash dumps or other software may retain process memory outside Ivy Say's control.

See [SECURITY.md](SECURITY.md) for the wider data-handling and security details, including Groq, optional encrypted history, notes and diagnostics.
