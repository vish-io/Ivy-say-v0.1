using System.Runtime.InteropServices;

namespace IvySay;

// Windows Shell AppsFolder exposes installed Start apps as Shell items. Invoke the
// locally enumerated item's default Shell verb, never a model-generated path or command.
internal static class InstalledApps
{
    private static T OnSta<T>(Func<T> operation)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() => { try { done.SetResult(operation()); } catch (Exception ex) { done.SetException(ex); } });
        thread.IsBackground = true;
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task.GetAwaiter().GetResult();
    }
    private static T WithFolder<T>(Func<object, T> action)
    {
        Type shellType = Type.GetTypeFromProgID("Shell.Application") ?? throw new InvalidOperationException("Windows app discovery is unavailable.");
        object shell = Activator.CreateInstance(shellType) ?? throw new InvalidOperationException("Windows app discovery is unavailable.");
        object? folder = null;
        try
        {
            folder = ((dynamic)shell).NameSpace("shell:AppsFolder");
            if (folder == null) throw new InvalidOperationException("Windows app discovery is unavailable.");
            return action(folder);
        }
        finally
        {
            if (folder != null && Marshal.IsComObject(folder)) Marshal.FinalReleaseComObject(folder);
            if (Marshal.IsComObject(shell)) Marshal.FinalReleaseComObject(shell);
        }
    }
    private static List<InstalledAppSelection.Candidate> Collect(object folderObject, CancellationToken token)
    {
        dynamic folder = folderObject;
        object itemsObject = folder.Items();
        dynamic items = itemsObject;
        try
        {
            int count = items.Count;
            if (count is < 0 or > 10000) throw new InvalidOperationException("Windows returned an unsupported app inventory.");
            var found = new List<InstalledAppSelection.Candidate>();
            for (int i = 0; i < count; i++)
            {
                token.ThrowIfCancellationRequested();
                object? item = items.Item(i);
                if (item == null) continue;
                try
                {
                    string name = ((dynamic)item).Name ?? "";
                    string identity = ((dynamic)item).Path ?? "";
                    if (name.Length is > 0 and <= 200 && identity.Length is > 0 and <= 2048 && !name.Any(char.IsControl) && !identity.Any(char.IsControl)) found.Add(new(name, identity));
                }
                finally { if (Marshal.IsComObject(item)) Marshal.FinalReleaseComObject(item); }
            }
            return found;
        }
        finally { if (Marshal.IsComObject(itemsObject)) Marshal.FinalReleaseComObject(itemsObject); }
    }
    internal static InstalledAppSelection.Candidate? Find(string requested, bool requestMode, CancellationToken token) => OnSta(() => WithFolder(folder => requestMode ? InstalledAppSelection.SelectFromRequest(requested, Collect(folder, token)) : InstalledAppSelection.Select(requested, Collect(folder, token))));
    internal static void Open(string requested, bool requestMode, InstalledAppSelection.Candidate approved, CancellationToken token, Action recheck)
    {
        OnSta(() => WithFolder(folder => {
            token.ThrowIfCancellationRequested();
            var candidates = Collect(folder, token);
            var match = requestMode ? InstalledAppSelection.SelectFromRequest(requested, candidates) : InstalledAppSelection.Select(requested, candidates);
            if (match != approved) throw new InvalidOperationException("The installed app changed or became ambiguous.");
            dynamic shellFolder = folder;
            object itemsObject = shellFolder.Items(); dynamic items = itemsObject;
            try
            {
                int count = items.Count;
                for (int i = 0; i < count; i++)
                {
                    token.ThrowIfCancellationRequested();
                    object? item = items.Item(i);
                    if (item == null) continue;
                    try
                    {
                        if (((dynamic)item).Name == approved.Name && ((dynamic)item).Path == approved.Identity)
                        {
                            recheck(); token.ThrowIfCancellationRequested();
                            ((dynamic)item).InvokeVerb(); // The local Shell item, not a generated command.
                            return true;
                        }
                    }
                    finally { if (Marshal.IsComObject(item)) Marshal.FinalReleaseComObject(item); }
                }
            }
            finally { if (Marshal.IsComObject(itemsObject)) Marshal.FinalReleaseComObject(itemsObject); }
            throw new InvalidOperationException("The installed app is no longer available.");
        }));
    }
}
