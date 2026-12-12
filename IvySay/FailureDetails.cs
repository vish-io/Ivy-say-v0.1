using System.Net.Http;

namespace IvySay;
// Sanitized diagnostics only: never display exception messages from the provider or audio driver.
internal static class FailureDetails
{
    public static string Explain(Exception error, string stage)
    {
        if (error is HttpRequestException { StatusCode: not null } http)
            return $"{stage}: Groq returned HTTP {(int)http.StatusCode.Value}. Check your API key, account limits, and network connection.";
        if (error is HttpRequestException transport)
        {
            string cause = transport.HttpRequestError switch
            {
                HttpRequestError.NameResolutionError => "The Groq server name could not be resolved. Check DNS, VPN or network settings.",
                HttpRequestError.SecureConnectionError => "A secure connection could not be established. Check your system clock, VPN or network security settings.",
                HttpRequestError.ProxyTunnelError => "The network proxy could not connect. Check your proxy or VPN settings.",
                _ => "Could not reach Groq. Check your internet, VPN or firewall."
            };
            return $"{stage}: {cause} After reconnecting, start a new dictation; you do not need to restart Ivy Say.";
        }
        if (error is TimeoutException or OperationCanceledException)
            return stage == "Microphone" ? "Microphone: No audio arrived in time. Check Windows microphone permissions and the selected device, then try again." : $"{stage}: The request timed out. Check your connection and try again.";
        // Microphone preparation failures are classified by AudioCapture and carry an
        // actionable sentence. Forward only those recognised prefixes, never driver text.
        if (error is InvalidOperationException && (IsAudioAdvice(error.Message) ||
            // AudioCapture's unknown-code branch embeds a numeric WinMM code, so match the
            // stable prefix rather than enumerating every code.
            error.Message.StartsWith("Windows returned audio error ", StringComparison.Ordinal)))
            return $"{stage}: {error.Message}";
        if (error is InvalidOperationException && SafeMessage(error.Message)) return $"{stage}: {error.Message}";
        return $"{stage}: Could not complete. Check your microphone, key, and network connection, then try again.";
    }
    // Whitelist of the actionable audio sentences Ivy Say writes itself, matched exactly so
    // an exception from elsewhere can never smuggle its message onto the screen.
    private static bool IsAudioAdvice(string message) => message is
        "Windows blocked access to the microphone. Turn on Settings › Privacy & security › Microphone › Let apps access your microphone, then try again." or
        "That recording device is no longer connected." or
        "Another app has the microphone locked in exclusive mode. Close it, or pick a different input in Settings." or
        "The recording device is disabled in Windows. Enable it in Settings › System › Sound › More sound settings › Recording." or
        "Windows ran out of memory opening the microphone." or
        "The microphone does not support the format Ivy Say needs (16 kHz, mono, 16-bit). Try the Windows default input or another device." or
        "The microphone stopped responding." or
        "Windows could not start the selected input. Try the Windows default input, then restart Ivy Say." or
        "No audio arrived in time. Check that the microphone is not muted and that Windows allows microphone access, then try again.";
    }
    private static bool SafeMessage(string message) => message is
        "Focus the app where you want to type first." or
        "Click an editable text box before starting dictation. The API key field cannot be used for dictation." or
        "Microphone stopped before recording began. Check the selected input and Windows permissions." or
        "Microphone recording failed." or
        "Almost no microphone signal was captured. Check the selected input, mute, Windows microphone permissions and input volume, then try again." or
        "Recording exceeded the two-minute limit. Please try a shorter dictation." or
        "Recording was too short. Please try again.";
}
