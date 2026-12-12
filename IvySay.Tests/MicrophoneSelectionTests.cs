using IvySay;
using Xunit;

namespace IvySay.Tests;

/// <summary>
/// The microphone rule the app promises: a device that has gone away must never block
/// dictation, and the fallback must be explainable rather than silent.
/// </summary>
public class MicrophoneSelectionTests
{
    private static readonly MicrophoneDevice[] Devices =
    {
        new(0, "Microphone (Realtek(R) Audio)"),
        new(1, "Headset Microphone (Jabra Evolve2 65)"),
        new(2, "Microphone Array (Intel Smart Sound)"),
    };

    [Fact]
    public void WindowsDefaultFollowsTheSystemInput()
    {
        var resolution = MicrophoneSelection.Resolve(Devices, null);
        Assert.Equal(-1, resolution.DeviceNumber); // WAVE_MAPPER
        Assert.False(resolution.FellBack);
        Assert.Null(resolution.DeviceName);
    }

    [Fact]
    public void ConnectedDeviceIsUsedByItsWinMmNumber()
    {
        var resolution = MicrophoneSelection.Resolve(Devices, "Headset Microphone (Jabra Evolve2 65)");
        Assert.Equal(1, resolution.DeviceNumber);
        Assert.False(resolution.FellBack);
        Assert.Contains("Jabra", resolution.Detail);
    }

    [Fact]
    public void UnpluggedHeadsetFallsBackInsteadOfFailing()
    {
        // The reported bug: a headset saved yesterday is gone today, and dictation refused to
        // start. It must now record from the Windows default and say so.
        var resolution = MicrophoneSelection.Resolve(Devices, "Headset Microphone (Plantronics)");
        Assert.Equal(-1, resolution.DeviceNumber);
        Assert.True(resolution.FellBack);
        Assert.Contains("not connected", resolution.Detail);
        Assert.Contains("Windows default", resolution.Detail);
        Assert.Contains("Plantronics", resolution.Detail);
    }

    [Fact]
    public void NoDevicesAtAllStillFallsBackRatherThanThrowing()
    {
        var resolution = MicrophoneSelection.Resolve(Array.Empty<MicrophoneDevice>(), "Headset Microphone (Jabra Evolve2 65)");
        Assert.Equal(-1, resolution.DeviceNumber);
        Assert.True(resolution.FellBack);
    }

    [Fact]
    public void DuplicateNamesUseTheWindowsDefaultAndExplainWhy()
    {
        var duplicates = new[] { new MicrophoneDevice(0, "USB Audio"), new MicrophoneDevice(1, "USB Audio") };
        var resolution = MicrophoneSelection.Resolve(duplicates, "USB Audio");
        Assert.Equal(-1, resolution.DeviceNumber);
        Assert.True(resolution.FellBack);
        Assert.Contains("Two inputs", resolution.Detail);
    }

    [Fact]
    public void DeviceLookupIgnoresCaseAndSurroundingSpace()
    {
        Assert.Equal(1, MicrophoneSelection.Resolve(Devices, "headset microphone (JABRA evolve2 65)").DeviceNumber);
        Assert.Equal(1, MicrophoneSelection.Resolve(Devices, "  Headset Microphone (Jabra Evolve2 65) ").DeviceNumber);
    }

    [Fact]
    public void BlankPreferenceMeansWindowsDefaultRatherThanNoDevice()
    {
        // Older preference files can hold an empty or whitespace value; that must behave
        // exactly like "Use Windows default" instead of trying to match "".
        Assert.Equal(-1, MicrophoneSelection.Resolve(Devices, "").DeviceNumber);
        Assert.Equal(-1, MicrophoneSelection.Resolve(Devices, "   ").DeviceNumber);
        Assert.False(MicrophoneSelection.Resolve(Devices, "   ").FellBack);
    }

    [Fact]
    public void OptionsListDefaultFirstAndKeepAnAbsentChoiceVisible()
    {
        var options = MicrophoneSelection.Options(Devices, "Headset Microphone (Plantronics)");
        Assert.Equal("Use Windows default", options[0].Label);
        Assert.Null(options[0].DeviceName);
        Assert.Equal(Devices.Length + 2, options.Count);
        var missing = options[^1];
        Assert.True(missing.Unavailable);
        Assert.Contains("not connected", missing.Label);
        Assert.Equal("Headset Microphone (Plantronics)", missing.DeviceName);
    }

    [Fact]
    public void OptionsDoNotDuplicateAPresentChoice()
    {
        var options = MicrophoneSelection.Options(Devices, "Headset Microphone (Jabra Evolve2 65)");
        Assert.Equal(Devices.Length + 1, options.Count);
        Assert.DoesNotContain(options, o => o.Unavailable);
        Assert.Contains(options, o => o.DeviceName == "Headset Microphone (Jabra Evolve2 65)");
    }
}
