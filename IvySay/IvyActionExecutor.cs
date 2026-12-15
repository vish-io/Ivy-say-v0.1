using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using System.Windows;

namespace IvySay;

internal static class IvyActionExecutor
{
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr wparam, string lparam, uint flags, uint timeout, out IntPtr result);
    private const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    internal static async Task<bool> ExecuteAsync(IvyActionKind kind, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (kind is IvyActionKind.DarkMode or IvyActionKind.OpenSettingsAndDark or IvyActionKind.LightMode)
        {
            if (SystemParameters.HighContrast) throw new InvalidOperationException("Colour preferences are unavailable while high contrast is active.");
            if (kind == IvyActionKind.OpenSettingsAndDark) Process.Start(new ProcessStartInfo("ms-settings:personalization-colors") { UseShellExecute = true });
            token.ThrowIfCancellationRequested();
            return SetColourPreferences(kind == IvyActionKind.LightMode ? 1 : 0);
        }
        // Fixed shell targets only; user/model text is never passed into the executor.
        var target = kind switch {
            IvyActionKind.OpenSettings => "ms-settings:",
            IvyActionKind.OpenDisplaySettings => "ms-settings:display",
            IvyActionKind.OpenSoundSettings => "ms-settings:sound",
            IvyActionKind.OpenNetworkSettings => "ms-settings:network-status",
            IvyActionKind.OpenCalculator => "shell:AppsFolder\\Microsoft.WindowsCalculator_8wekyb3d8bbwe!App",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        for (int i = 0; i < 40; i++)
        {
            token.ThrowIfCancellationRequested();
            if (ForegroundMatches(kind)) return true;
            await Task.Delay(125, token);
        }
        return false;
    }
    private static bool SetColourPreferences(int value)
    {
        using var key = Registry.CurrentUser.CreateSubKey(Personalize, writable: true) ?? throw new InvalidOperationException("Windows colour settings are unavailable.");
        string[] names = { "AppsUseLightTheme", "SystemUsesLightTheme" };
        object?[] old = names.Select(name => key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames)).ToArray();
        RegistryValueKind[] kinds = names.Select((name, i) => old[i] == null ? RegistryValueKind.None : key.GetValueKind(name)).ToArray();
        try
        {
            foreach (string name in names) key.SetValue(name, value, RegistryValueKind.DWord);
            if (names.Any(name => key.GetValue(name) is not int actual || actual != value)) throw new InvalidOperationException("Windows did not retain both colour preferences.");
        }
        catch
        {
            for (int i = 0; i < names.Length; i++) try { if (old[i] == null) key.DeleteValue(names[i], false); else key.SetValue(names[i], old[i]!, kinds[i]); } catch { }
            throw;
        }
        // The values can be verified, but applications or policy may ignore them.
        SendMessageTimeout(new IntPtr(0xffff), 0x001A, IntPtr.Zero, "ImmersiveColorSet", 0x0002, 1000, out _);
        return true;
    }
    private static bool ForegroundMatches(IvyActionKind kind)
    {
        try
        {
            IntPtr hwnd = GetForegroundWindow(); if (hwnd == IntPtr.Zero) return false;
            GetWindowThreadProcessId(hwnd, out uint id); using var p = Process.GetProcessById((int)id);
            string path = p.MainModule?.FileName ?? "";
            // The foreground process alone does not prove which Settings page is open.
            if (kind == IvyActionKind.OpenSettings)
                return string.Equals(path, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "ImmersiveControlPanel", "SystemSettings.exe"), StringComparison.OrdinalIgnoreCase);
            // The Calculator window is commonly hosted by ApplicationFrameHost, not CalculatorApp.
            // Without verified package identity, fail closed instead of calling an unrelated app success.
            return false;
        }
        catch { return false; }
    }
}
