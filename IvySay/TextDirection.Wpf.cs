using System.Windows;

namespace IvySay;

internal static partial class TextDirection
{
    public static void Apply(FrameworkElement element, string? text) =>
        element.FlowDirection = IsRightToLeft(text) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
}
