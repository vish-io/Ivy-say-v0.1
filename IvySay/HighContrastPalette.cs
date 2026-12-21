using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IvySay;

// Windows high contrast does not replace brushes that an application supplies itself. The Living
// Ivy dictionary is made of SolidColorBrush resources, so on a high-contrast desktop we recolour
// those brushes in place and also set the effective colours on the realized tree: some
// DynamicResource lookups resolve to a frozen copy, and the property is what the user sees.
//
// The floating pill deliberately owns an inlined dark palette, so MainWindow applies the system
// colours to its surface and text separately. This is the one place where the design system gives
// way to the user's accessibility choice.
internal static class HighContrastPalette
{
    private static readonly Dictionary<SolidColorBrush, Color> originals = new();
    private static readonly ConditionalWeakTable<Window, List<Action>> windowOverrides = new();
    private static bool installed;

    // The smoke test runs on a normal desktop. This lets it prove the mapping and the restore path
    // without changing the runner's display settings.
    internal static bool? ForTests = null;

    internal static void Install(Application app)
    {
        if (installed) return;
        installed = true;
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler(WindowLoaded));
        SystemParameters.StaticPropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(SystemParameters.HighContrast)) return;
            foreach (Window window in app.Windows) Apply(window);
        };
    }

    private static void WindowLoaded(object sender, RoutedEventArgs e) => Apply((Window)sender);

    internal static void Apply(Window window)
    {
        Apply(window.Resources);
        if (window is MainWindow main) { main.ApplyHighContrast(Enabled); return; }
        if (!windowOverrides.TryGetValue(window, out List<Action>? restores))
        {
            restores = new List<Action>();
            windowOverrides.Add(window, restores);
        }
        if (!Enabled)
        {
            foreach (Action restore in restores) restore();
            restores.Clear();
            return;
        }
        if (restores.Count > 0) return;
        void Set(FrameworkElement element, DependencyProperty property, object value)
        {
            object original = element.GetValue(property);
            restores.Add(() => element.SetValue(property, original));
            element.SetValue(property, value);
        }
        Set(window, Control.ForegroundProperty, SystemColors.WindowTextBrush);
        foreach (TextBlock text in Descendants<TextBlock>(window)) Set(text, TextBlock.ForegroundProperty, SystemColors.WindowTextBrush);
        foreach (Control control in Descendants<Control>(window))
        {
            Set(control, Control.ForegroundProperty, SystemColors.WindowTextBrush);
            if (control is TextBox or PasswordBox)
            {
                Set(control, Control.BackgroundProperty, SystemColors.WindowBrush);
                Set(control, Control.BorderBrushProperty, SystemColors.WindowTextBrush);
            }
            else if (control is Button)
            {
                Set(control, Control.BackgroundProperty, SystemColors.ControlBrush);
                Set(control, Control.BorderBrushProperty, SystemColors.WindowTextBrush);
            }
        }
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (T descendant in Descendants<T>(child)) yield return descendant;
        }
    }

    private static void Apply(ResourceDictionary resources)
    {
        foreach (ResourceDictionary merged in resources.MergedDictionaries) Apply(merged);
        foreach (object keyObject in resources.Keys)
        {
            if (keyObject is not string key || resources[keyObject] is not SolidColorBrush brush) continue;
            if (!originals.ContainsKey(brush)) originals[brush] = brush.Color;
            if (brush.IsFrozen) continue;
            brush.Color = Enabled ? For(key) : originals[brush];
        }
    }

    internal static bool Enabled => ForTests ?? SystemParameters.HighContrast;

    private static Color For(string key) => key switch
    {
        "background" or "card" or "popover" or "budSurface" => SystemColors.WindowColor,
        "foreground" or "cardForeground" or "popoverForeground" or "secondaryForeground"
            or "accentForeground" => SystemColors.WindowTextColor,
        "primaryForeground" => SystemColors.HighlightTextColor,
        "destructiveForeground" => SystemColors.WindowColor,
        "secondary" or "muted" or "accent" or "budRaised" => SystemColors.ControlColor,
        "mutedForeground" or "budMutedForeground" => SystemColors.GrayTextColor,
        "primary" or "ring" or "budAccent" => SystemColors.HighlightColor,
        "border" or "input" or "budBorder" or "budText" => SystemColors.WindowTextColor,
        "leaf" or "StatusSuccess" or "StatusWarning" or "StatusDanger"
            or "destructive" or "budLeaf" or "budDanger" or "budWarning" => SystemColors.WindowTextColor,
        "Ink" => SystemColors.WindowTextColor,
        _ => SystemColors.WindowTextColor
    };
}
