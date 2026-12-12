namespace IvySay;

// One recording device as the microphone picker and the recorder see it.
// WinMM is the audio path Ivy Say actually records through, so its index and product
// name are the only identities that matter. Product names are not unique, which is why
// the index travels with the name wherever two devices could otherwise be confused.
internal sealed record MicrophoneDevice(int Number, string Name)
{
    // Friendly label: the raw WinMM product name is what Windows shows for the endpoint,
    // but "Microphone (Realtek(R) Audio)" with a device index appended disambiguates two
    // identical USB headsets.
    public string Label => Name;
}

// Decides which microphone a dictation should record from.
//
// The rule the user cares about: a device that is gone must never block dictation.
// The saved preference names a device; if that device is no longer present (headset
// unplugged, dock removed) recording falls back to the Windows default input instead of
// failing, and the fallback is explained in the pill rather than happening silently.
internal static class MicrophoneSelection
{
    // Matches how the preference is stored: by product name, with the index used only to
    // disambiguate duplicates at record time.
    // Case-insensitive: the name is stored verbatim, but Windows exposes it from the
    // driver's own metadata, which can change case between driver updates. A user who
    // renames their input should not lose the setting over capitalisation.
    public static bool Matches(MicrophoneDevice device, string? preferredName) =>
        !string.IsNullOrWhiteSpace(preferredName) &&
        string.Equals(device.Name.Trim(), preferredName.Trim(), StringComparison.OrdinalIgnoreCase);

    public sealed record Resolution(int DeviceNumber, string? DeviceName, bool FellBack, string Detail);

    // preferredName == null means "Windows default", which is WAVE_MAPPER (-1) and follows
    // whatever the user plugs in, exactly like Windows itself.
    public static Resolution Resolve(IReadOnlyList<MicrophoneDevice> devices, string? preferredName)
    {
        if (string.IsNullOrWhiteSpace(preferredName))
            return new Resolution(-1, null, false, "Following the Windows default microphone");

        var matches = devices.Where(d => Matches(d, preferredName)).ToList();
        if (matches.Count == 1) return new Resolution(matches[0].Number, matches[0].Name, false, matches[0].Label);
        if (matches.Count > 1)
            return new Resolution(-1, null, true,
                $"Two inputs are both called {preferredName}. Using the Windows default; set the intended one as default, or pick Windows default here.");

        return new Resolution(-1, null, true,
            $"{preferredName} is not connected. Using the Windows default microphone until it comes back.");
    }

    // The option list for Settings: Windows default first, then each present device.
    // A saved device that is currently absent is still shown (and marked) so the user can
    // see what is remembered instead of silently losing their choice.
    public static IReadOnlyList<(string Label, string? DeviceName, bool Unavailable)> Options(
        IReadOnlyList<MicrophoneDevice> devices, string? preferredName)
    {
        var options = new List<(string, string?, bool)> { ("Use Windows default", null, false) };
        foreach (var device in devices)
            options.Add((device.Label, device.Name, false));
        if (!string.IsNullOrWhiteSpace(preferredName) && !devices.Any(d => Matches(d, preferredName)))
            options.Add((preferredName + " (not connected — using Windows default)", preferredName, true));
        return options;
    }
}
