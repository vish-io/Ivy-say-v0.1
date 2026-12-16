using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;

namespace IvySay;

// The local matcher keeps names local. The separate Decisions candidate route shares names only
// with explicit consent. A taskbar button can launch, switch to or minimize an app.
internal static class TaskbarPinnedActions
{
    internal sealed record Candidate(IntPtr Taskbar, uint ProcessId, string Name, int[] RuntimeId, HybridTargetIdentity.Bounds Bounds);
    private delegate bool EnumProc(IntPtr hwnd, IntPtr arg);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc callback, IntPtr arg);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder name, int max);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [StructLayout(LayoutKind.Sequential)] private struct POINT { internal int X, Y; internal POINT(int x, int y) { X = x; Y = y; } }
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(POINT point);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [StructLayout(LayoutKind.Sequential)] private struct INPUT { internal uint type; internal InputUnion data; }
    [StructLayout(LayoutKind.Explicit)] private struct InputUnion { [FieldOffset(0)] internal MOUSEINPUT mouse; }
    [StructLayout(LayoutKind.Sequential)] private struct MOUSEINPUT { internal int dx, dy; internal uint mouseData, flags, time; internal UIntPtr extra; }
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, INPUT[] inputs, int size);
    private static INPUT Mouse(uint flag) => new() { type = 0, data = new InputUnion { mouse = new MOUSEINPUT { flags = flag } } };

    private static string ClassOf(IntPtr hwnd) { var b = new System.Text.StringBuilder(256); GetClassName(hwnd, b, b.Capacity); return b.ToString(); }
    private static bool IsTaskbar(IntPtr hwnd) => IsWindowVisible(hwnd) && ClassOf(hwnd) is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd";
    private static List<IntPtr> Taskbars()
    {
        var result = new List<IntPtr>();
        EnumWindows((hwnd, _) => { if (IsTaskbar(hwnd)) result.Add(hwnd); return true; }, IntPtr.Zero);
        return result;
    }
    internal static Candidate Observe(string spokenName, CancellationToken token)
    {
        var candidates = Enumerate(token, false).Where(c => TaskbarNameMatcher.Matches(spokenName, c.Name)).ToList();
        token.ThrowIfCancellationRequested();
        if (candidates.Count != 1) throw new InvalidOperationException(candidates.Count == 0 ? "No matching visible taskbar app was found." : "More than one taskbar app matches; nothing was selected.");
        return candidates[0];
    }
    // Never silently truncate: the model must see the full eligible set or decline.
    internal static List<Candidate> Enumerate(CancellationToken token, bool bounded = true)
    {
        var candidates = new List<Candidate>();
        foreach (var handle in Taskbars())
        {
            token.ThrowIfCancellationRequested();
            GetWindowThreadProcessId(handle, out uint pid);
            if (pid == 0) continue;
            var root = AutomationElement.FromHandle(handle);
            if (root == null) continue;
            var found = root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
            foreach (AutomationElement item in found)
            {
                token.ThrowIfCancellationRequested();
                var c = item.Current;
                string name = c.Name ?? "";
                // Never speak untrusted content that could be interpreted as a voice approval.
                if (c.ProcessId != pid || !c.IsEnabled || c.IsOffscreen || c.IsPassword || name.Length is < 1 or > 120 || name.Any(char.IsControl) || System.Text.RegularExpressions.Regex.IsMatch(name, @"\b(yes|confirm)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant)) continue;
                var rect = c.BoundingRectangle;
                var bounds = new HybridTargetIdentity.Bounds(rect.X, rect.Y, rect.Width, rect.Height);
                int[] id = item.GetRuntimeId();
                if (!bounds.Valid || id.Length == 0) continue;
                candidates.Add(new(handle, pid, name, id, bounds));
                if (bounded && candidates.Count > 40) throw new InvalidOperationException("Too many taskbar candidates for a complete decision.");
            }
        }
        token.ThrowIfCancellationRequested();
        return candidates;
    }
    // For an icon without an accessibility label, Google may suggest the point; the point
    // still has to hit an enabled taskbar button with a stable Windows accessibility identity.
    internal static Candidate ObserveAt(int x, int y, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        IntPtr taskbar = GetAncestor(WindowFromPoint(new POINT(x, y)), 2);
        if (!IsTaskbar(taskbar)) throw new InvalidOperationException("The proposed point is not on a taskbar.");
        GetWindowThreadProcessId(taskbar, out uint pid);
        if (pid == 0) throw new InvalidOperationException("Taskbar process unavailable.");
        var element = AutomationElement.FromPoint(new Point(x, y));
        for (int depth = 0; element != null && depth < 24; depth++)
        {
            token.ThrowIfCancellationRequested();
            var c = element.Current;
            if (c.ProcessId != pid || !c.IsEnabled || c.IsOffscreen || c.IsPassword) throw new InvalidOperationException("The taskbar control is unavailable.");
            if (c.ControlType == ControlType.Button)
            {
                var r = c.BoundingRectangle;
                var bounds = new HybridTargetIdentity.Bounds(r.X, r.Y, r.Width, r.Height);
                var id = element.GetRuntimeId();
                if (!bounds.Valid || id.Length == 0 || x < r.Left || x >= r.Right || y < r.Top || y >= r.Bottom) throw new InvalidOperationException("Invalid taskbar button bounds.");
                return new(taskbar, pid, "", id, bounds); // Never use the untrusted label in speech.
            }
            element = TreeWalker.RawViewWalker.GetParent(element);
        }
        throw new InvalidOperationException("No accessible taskbar button at that point.");
    }
    internal static bool Same(Candidate a, Candidate b) => a.Taskbar == b.Taskbar && a.ProcessId == b.ProcessId && a.Name == b.Name && a.RuntimeId.SequenceEqual(b.RuntimeId) && a.Bounds.Near(b.Bounds);
    private static bool HitMatches(Candidate target, int x, int y, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!IsTaskbar(target.Taskbar) || GetAncestor(WindowFromPoint(new POINT(x, y)), 2) != target.Taskbar) return false;
        GetWindowThreadProcessId(target.Taskbar, out uint pid);
        if (pid != target.ProcessId) return false;
        var element = AutomationElement.FromPoint(new Point(x, y));
        for (int depth = 0; element != null && depth < 24; depth++)
        {
            token.ThrowIfCancellationRequested();
            var current = element.Current;
            if (current.ProcessId != pid || current.IsPassword || !current.IsEnabled || current.IsOffscreen) return false;
            if (element.GetRuntimeId().SequenceEqual(target.RuntimeId)) return true;
            element = TreeWalker.RawViewWalker.GetParent(element);
        }
        return false;
    }
    internal static void ExecuteVisual(Candidate approved, int x, int y, CancellationToken token, Action recheckPermissions)
    {
        token.ThrowIfCancellationRequested();
        if (!Same(approved, ObserveAt(x, y, token)) || !HitMatches(approved, x, y, token)) throw new InvalidOperationException("The proposed taskbar button changed.");
        if (!SetCursorPos(x, y)) throw new InvalidOperationException("Windows could not move the pointer.");
        if (!Same(approved, ObserveAt(x, y, token)) || !HitMatches(approved, x, y, token)) throw new InvalidOperationException("The taskbar button changed.");
        recheckPermissions(); token.ThrowIfCancellationRequested();
        SendClick();
    }
    private static void SendClick()
    {
        var inputs = new[] { Mouse(0x0002), Mouse(0x0004) };
        if (SendInput(2, inputs, Marshal.SizeOf<INPUT>()) != 2)
        {
            SendInput(1, new[] { Mouse(0x0004) }, Marshal.SizeOf<INPUT>());
            throw new InvalidOperationException("Windows did not accept the complete click; check the taskbar.");
        }
    }
    internal static void Execute(string spokenName, Candidate approved, CancellationToken token, Action recheckPermissions)
    {
        token.ThrowIfCancellationRequested();
        var current = Observe(spokenName, token);
        if (!Same(approved, current)) throw new InvalidOperationException("The taskbar item changed after approval.");
        var point = ActionScreen.Center(current.Bounds);
        if (!HitMatches(current, point.X, point.Y, token)) throw new InvalidOperationException("The taskbar item is covered or changed.");
        if (!SetCursorPos(point.X, point.Y)) throw new InvalidOperationException("Windows could not move the pointer.");
        if (!HitMatches(current, point.X, point.Y, token)) throw new InvalidOperationException("The taskbar item changed.");
        recheckPermissions(); token.ThrowIfCancellationRequested();
        SendClick();
    }
}
