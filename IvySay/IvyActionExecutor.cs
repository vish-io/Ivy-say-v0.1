using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace IvySay;

internal static class IvyActionExecutor
{
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    internal static async Task<bool> ExecuteAsync(IvyActionKind kind, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        // Fixed shell targets only; user/model text is never passed into the executor.
        var target = kind switch {
            IvyActionKind.OpenSettings => "ms-settings:",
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
    private static bool ForegroundMatches(IvyActionKind kind)
    {
        try
        {
            IntPtr hwnd = GetForegroundWindow(); if (hwnd == IntPtr.Zero) return false;
            GetWindowThreadProcessId(hwnd, out uint id); using var p = Process.GetProcessById((int)id);
            string path = p.MainModule?.FileName ?? "";
            if (kind == IvyActionKind.OpenSettings)
                return string.Equals(path, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "ImmersiveControlPanel", "SystemSettings.exe"), StringComparison.OrdinalIgnoreCase);
            // The Calculator window is commonly hosted by ApplicationFrameHost, not CalculatorApp.
            // Without verified package identity, fail closed instead of calling an unrelated app success.
            return false;
        }
        catch { return false; }
    }
}
