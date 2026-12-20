namespace IvySay;

internal static class FirstRunSession
{
    private static string Marker => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IvySay", "onboarding.pending");
    public static bool Prepare()
    {
        string prefs = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IvySay", "preferences.json");
        bool resuming = System.IO.File.Exists(Marker);
        bool fresh = !KeyStore.Exists && !System.IO.File.Exists(prefs);
        if (!fresh && !resuming) return false;
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Marker)!);
        if (!resuming) System.IO.File.WriteAllText(Marker, "pending");
        if (fresh)
        {
            var p = new Preferences { ShortcutKey = ShortcutBinding.OnboardingDefault.Key, ShortcutModifiers = ShortcutBinding.OnboardingDefault.Modifiers };
            p.Save();
        }
        return true;
    }
    public static void Complete()
    {
        var p = Preferences.Load(); p.WelcomeSeen = true; p.Save();
        System.IO.File.Delete(Marker);
    }

}
