namespace IvySay;

// Turns a Windows audio failure into something a user can act on.
//
// Ivy Say used to collapse every unrecognised failure into "Could not complete. Check your
// microphone, key, and network connection" — which told the user nothing and, because it was
// raised while preparing the device, appeared every single time they pressed the shortcut.
// The numbers here are the WinMM / WAVE / HRESULT codes NAudio surfaces; only the code is
// used, never the driver's own message, so nothing opaque or localised reaches the screen.
internal static class AudioCapture
{
    internal enum Fault
    {
        DeviceRemoved,
        DeviceBusy,
        PermissionDenied,
        UnsupportedFormat,
        NoDevice,
        Timeout,
        Interrupted,
        Unknown,
    }

    internal readonly record struct Verdict(Fault Fault, int Code, string Explanation, bool CanRetryWithDefault);

    // Carried out of the recorder as a *type*, not a message: FailureDetails routes on this,
    // so the explanation can never be mistaken for an unknown exception and replaced by the
    // generic sentence. That substitution is what produced the dialog the user kept seeing.
    internal sealed class AudioCaptureException : Exception
    {
        public AudioCaptureException(Verdict verdict, Exception? inner = null) : base(verdict.Explanation, inner) => Verdict = verdict;
        public Verdict Verdict { get; }
    }

    // No recording endpoint exists at all: nothing to open, and no amount of retrying helps.
    internal static Verdict NoDevice() => new(Fault.NoDevice, MMSYSERR_NODRIVER,
        "No recording device is available. Plug in a microphone, or enable one in Settings › System › Sound › Recording, then try again.", false);

    // WinMM error codes: see mmsystem.h. The low numbers are generic MMSYSERR_*, the 32+
    // range are WAVERR_* returned by waveInOpen/waveInPrepareHeader.
    private const int MMSYSERR_ERROR = 1;
    private const int MMSYSERR_BADDEVICEID = 2;
    private const int MMSYSERR_NOTENABLED = 3;
    private const int MMSYSERR_ALLOCATED = 4;
    private const int MMSYSERR_INVALHANDLE = 5;
    private const int MMSYSERR_NODRIVER = 6;
    private const int MMSYSERR_NOMEM = 7;
    private const int MMSYSERR_NOTSUPPORTED = 8;
    private const int WAVERR_BADFORMAT = 32;
    private const int WAVERR_STILLPLAYING = 33;
    private const int WAVERR_UNPREPARED = 34;
    private const int E_ACCESSDENIED = unchecked((int)0x80070005);
    private const int E_HANDLE = unchecked((int)0x80070006);

    // wasPinned: the user chose a specific device rather than the Windows default. That is
    // what decides whether retrying through WAVE_MAPPER can plausibly help.
    internal static Verdict Classify(Exception error, bool wasPinned)
    {
        // A timeout or cancellation is not a device fault; StartAsync reports those directly.
        if (error is TimeoutException or OperationCanceledException)
            return new(Fault.Timeout, 0, "No audio arrived in time. Check that the microphone is not muted and that Windows allows microphone access, then try again.", false);

        int code = CodeOf(error);

        if (error is UnauthorizedAccessException || code == E_ACCESSDENIED)
            return new(Fault.PermissionDenied, code,
                "Windows blocked access to the microphone. Turn on Settings › Privacy & security › Microphone › Let apps access your microphone, then try again.", false);

        switch (code)
        {
            case MMSYSERR_BADDEVICEID:
            case MMSYSERR_NODRIVER:
            case MMSYSERR_INVALHANDLE:
            case E_HANDLE:
                return new(Fault.DeviceRemoved, code,
                    "That recording device is no longer connected.", wasPinned);
            case MMSYSERR_ALLOCATED:
            case WAVERR_STILLPLAYING:
                return new(Fault.DeviceBusy, code,
                    "Another app has the microphone locked in exclusive mode. Close it, or pick a different input in Settings.", wasPinned);
            case MMSYSERR_NOTENABLED:
                return new(Fault.DeviceRemoved, code,
                    "The recording device is disabled in Windows. Enable it in Settings › System › Sound › More sound settings › Recording.", wasPinned);
            case MMSYSERR_NOMEM:
                return new(Fault.Unknown, code, "Windows ran out of memory opening the microphone.", false);
            case MMSYSERR_ERROR:
            case MMSYSERR_NOTSUPPORTED:
            case WAVERR_BADFORMAT:
            case WAVERR_UNPREPARED:
                return new(Fault.UnsupportedFormat, code,
                    "The microphone does not support the format Ivy Say needs (16 kHz, mono, 16-bit). Try the Windows default input or another device.", wasPinned);
        }

        if (code != 0)
            return new(Fault.Unknown, code,
                $"Windows returned audio error {code} for the selected input. Try the Windows default input, then restart Ivy Say.",
                wasPinned);

        // Raised when the endpoint behind an open handle is invalidated: the device was
        // unplugged, the USB dock slept, or a driver update replaced it while Ivy Say sat
        // idle. This is the shape of "it works, then fails a few minutes later".
        if (error is ObjectDisposedException or System.IO.IOException)
            return new(Fault.DeviceRemoved, code,
                "That recording device is no longer connected. Reconnect it, or pick the Windows default input in Settings.", wasPinned);

        if (error is InvalidOperationException)
            return new(Fault.Interrupted, code, "The microphone stopped responding.", wasPinned);

        // WASAPI surfaces audio failures as COMException; the HRESULT low word is not a WinMM
        // code, so the numeric branch above cannot describe it. Name the code, not the text.
        if (error is System.Runtime.InteropServices.COMException)
            return new(Fault.Unknown, code,
                $"Windows refused to start the selected input (audio code 0x{(uint)error.HResult:X8}). Try the Windows default input in Settings, then try again.", wasPinned);

        return new(Fault.Unknown, code,
            "Windows could not start the selected input. Try the Windows default input, then restart Ivy Say.", wasPinned);
    }

    // NAudio's MmException carries the WinMM result as a public property; reading it through
    // reflection keeps this class free of the audio stack so it can be unit tested anywhere.
    private static int CodeOf(Exception error)
    {
        for (Exception? current = error; current != null; current = current.InnerException)
        {
            if (current is TimeoutException or OperationCanceledException or UnauthorizedAccessException) continue;
            var result = current.GetType().GetProperty("Result")?.GetValue(current);
            if (result != null)
            {
                try { return Convert.ToInt32(result); } catch { /* fall through to HResult */ }
            }
            // HRESULT low word carries the WinMM code for wrapped audio errors.
            int hr = current.HResult;
            if (hr != 0 && (hr & 0xFFFF) != 0 && (hr >> 16) == 0) return hr;
            if (hr is E_ACCESSDENIED or E_HANDLE) return hr;
        }
        return 0;
    }

    // One-line, driver-free description for the pill tooltip.
    internal static string Describe(Verdict verdict) => verdict.Explanation;
}
