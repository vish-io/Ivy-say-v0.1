using System.Net.Http;

namespace IvySay;
// Sanitized diagnostics only: never display exception messages from the provider or audio driver.
internal static class FailureDetails
{
    public static string Explain(Exception error, string stage)
    {
        // Audio faults carry their own verdict, so the sentence is chosen by the audio stack
        // and not matched against a string whitelist below. The whitelist is a second line of
        // defence for text that arrives from elsewhere; an audio failure must never depend on
        // it, because a miss there is what replaced the real cause with the generic line.
        if (error is AudioCapture.AudioCaptureException audio)
            return $"{stage}: {audio.Verdict.Explanation}";
        if (error is LocalSpeechException speech)
            return $"{stage}: {speech.Message}";
        // Legacy text path, still used by tests and by callers that only carry a message. The
        // whitelist below is closed by construction and a unit test fails if AudioCapture grows
        // a sentence that is not listed, so the two cannot drift apart again.
        if (error is InvalidOperationException && IsAudioAdvice(error.Message)) return $"{stage}: {error.Message}";
        if (error is HttpRequestException { StatusCode: not null } http)
        {
            string cause = (int)http.StatusCode.Value switch
            {
                401 => "Groq rejected the API key. Check the key in Settings.",
                403 => "Groq denied access. Check the key and account permissions.",
                408 => "Groq timed out. Check your connection and try again.",
                429 => "Groq's rate or usage limit was reached. Check account limits and try again later.",
                413 => "Groq refused this recording because it is too large. Try a shorter dictation.",
                >= 500 => "Groq is temporarily unavailable. Try again later.",
                _ => $"Groq rejected the request (HTTP {(int)http.StatusCode.Value}). Check your settings."
            };
            return $"{stage}: {cause} (HTTP {(int)http.StatusCode.Value})";
        }
        if (error is HttpRequestException transport)
        {
            string cause = transport.HttpRequestError switch
            {
                HttpRequestError.NameResolutionError => "The Groq server name could not be resolved. Check DNS, VPN or network settings.",
                HttpRequestError.SecureConnectionError => "A secure connection could not be established. Check your system clock, VPN or network security settings.",
                HttpRequestError.ProxyTunnelError => "The network proxy could not connect. Check your proxy or VPN settings.",
                _ => "Could not reach Groq. Check your internet, VPN or firewall."
            };
            return $"{stage}: {cause} If a retry is offered, you can resend the same recording after reconnecting; you do not need to restart Ivy Say.";
        }
        if (error is TimeoutException or OperationCanceledException)
            return stage == "Microphone" ? "Microphone: No audio arrived in time. Check Windows microphone permissions and the selected device, then try again." : $"{stage}: The request timed out. Check your connection and try again.";
        // Microphone preparation failures are classified by AudioCapture and carry an
        // actionable sentence. Forward only those recognised prefixes, never driver text.
        // These two branches embed a numeric WinMM/HRESULT code, so match the stable prefix
        // rather than enumerating every code.
        if (error is InvalidOperationException && (error.Message.StartsWith("Windows returned audio error ", StringComparison.Ordinal) ||
            error.Message.StartsWith("Windows refused to start the selected input (audio code 0x", StringComparison.Ordinal)))
            return $"{stage}: {error.Message}";
        if (error is InvalidOperationException && SafeMessage(error.Message)) return $"{stage}: {error.Message}";
        // An unexpected exception while the microphone was being prepared is still an audio
        // fault. Classify it: naming the device beats a sentence that blames the network and
        // the API key for something the audio stack did.
        if (stage == "Microphone")
            return $"Microphone: {AudioCapture.Classify(error, wasPinned: false).Explanation}";
        return $"{stage}: Could not complete. Check your microphone, key, and network connection, then try again.";
    }
    // Whitelist of the actionable audio sentences Ivy Say writes itself, matched exactly so
    // an exception from elsewhere can never smuggle its message onto the screen.
    private static bool IsAudioAdvice(string message) => message is
        "Windows blocked access to the microphone. Turn on Settings › Privacy & security › Microphone › Let apps access your microphone, then try again." or
        "That recording device is no longer connected." or
        "That recording device is no longer connected. Reconnect it, or pick the Windows default input in Settings." or
        "No recording device is available. Plug in a microphone, or enable one in Settings › System › Sound › Recording, then try again." or
        "Windows could not start the selected input. Try the Windows default input, then restart Ivy Say." or
        "Another app has the microphone locked in exclusive mode. Close it, or pick a different input in Settings." or
        "The recording device is disabled in Windows. Enable it in Settings › System › Sound › More sound settings › Recording." or
        "Windows ran out of memory opening the microphone." or
        "The microphone does not support the format Ivy Say needs (16 kHz, mono, 16-bit). Try the Windows default input or another device." or
        "The microphone stopped responding." or
        "No audio arrived in time. Check that the microphone is not muted and that Windows allows microphone access, then try again.";
    private static bool SafeMessage(string message) => message is
        "Focus the app where you want to type first." or
        "Ask Ivy is not available in terminals or consoles." or
        "Can't read this field's selection. Select text in a supported non-password field." or
        "Focus changed before Ask Ivy started." or
        "Click an editable text box before starting dictation." or
        "This field is protected. Choose a non-password text box." or
        "Focus changed before recording. Click the intended text box and try again." or
        "Ivy Say could not verify this text box. Choose an editable text box and try again." or
        "Recording stopped when Windows slept. No recording is available to retry. Start a new dictation." or
        "Click an editable text box before starting dictation. The API key field cannot be used for dictation." or
        "Microphone stopped before recording began. Check the selected input and Windows permissions." or
        "Microphone recording failed." or
        "Almost no microphone signal was captured. Check the selected input, mute, Windows microphone permissions and input volume, then try again." or
        "Recording exceeded the two-minute limit. Please try a shorter dictation." or
        "Recording was too short. Please try again." or
        "Ask Ivy needs a Groq key. Add one in Settings." or
        "Ask Ivy needs the cloud. Choose Auto or Cloud in Settings." or
        "A Groq key or offline speech language is needed before dictating." or
        "A Groq key or offline speech language is needed before a retry can be sent." or
        "Text contained unsafe control characters, so it was not inserted.";
}
