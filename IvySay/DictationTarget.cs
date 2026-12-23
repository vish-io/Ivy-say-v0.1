using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace IvySay;

// A bounded, single-flight UI Automation probe. It never reads field text. Unknown or unavailable
// providers are not treated as proof that an input is editable or safe.
internal static class DictationTarget
{
    internal sealed record Result(DictationTargetPolicy.Verdict Verdict, int[]? RuntimeId = null);
    private static int active;

    internal static async Task<Result> CheckAsync(IntPtr window, uint process, IntPtr control, CancellationToken token)
    {
        if (Interlocked.Exchange(ref active, 1) != 0) return new Result(DictationTargetPolicy.Verdict.Unavailable);
        var work = Task.Run(() =>
        {
            try { return Inspect(window, process, control); }
            catch { return new Result(DictationTargetPolicy.Verdict.Unavailable); }
            finally { Interlocked.Exchange(ref active, 0); }
        });
        try { return await work.WaitAsync(TimeSpan.FromSeconds(2), token); }
        catch (TimeoutException) { return new Result(DictationTargetPolicy.Verdict.Unavailable); }
    }

    private static Result Inspect(IntPtr window, uint process, IntPtr control)
    {
        if (!SameTarget(window, process, control)) return new Result(DictationTargetPolicy.Verdict.Changed);
        var element = AutomationElement.FocusedElement;
        if (element == null || element.Current.ProcessId != process) return new Result(DictationTargetPolicy.Verdict.Unavailable);
        if (!element.Current.IsEnabled) return new Result(DictationTargetPolicy.Verdict.NotEditable);
        if (element.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty, true) is not bool password)
            return new Result(DictationTargetPolicy.Verdict.Unavailable);
        if (password) return new Result(DictationTargetPolicy.Verdict.Protected);
        bool? readOnly = null;
        if (element.TryGetCurrentPattern(ValuePattern.Pattern, out var value))
            readOnly = ((ValuePattern)value).Current.IsReadOnly;
        else if (element.TryGetCurrentPattern(TextPattern.Pattern, out var text))
        {
            object attribute = ((TextPattern)text).DocumentRange.GetAttributeValue(TextPattern.IsReadOnlyAttribute);
            if (attribute is bool b) readOnly = b;
        }
        var id = element.GetRuntimeId();
        var again = AutomationElement.FocusedElement;
        if (!SameTarget(window, process, control) || again == null || again.Current.ProcessId != process ||
            !again.GetRuntimeId().SequenceEqual(id)) return new Result(DictationTargetPolicy.Verdict.Changed);
        var verdict = DictationTargetPolicy.Decide(true, true, false, readOnly);
        return new Result(verdict, verdict == DictationTargetPolicy.Verdict.Editable ? id : null);
    }

    private static bool SameTarget(IntPtr window, uint process, IntPtr control) =>
        window != IntPtr.Zero && process != 0 && control != IntPtr.Zero &&
        Native.GetForegroundWindow() == window && Native.FocusedControl(window) == control &&
        Native.CaptureForeground().ProcessId == process;

}
