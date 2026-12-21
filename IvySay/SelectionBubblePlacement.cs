namespace IvySay;

// Pure physical-pixel placement: center the bubble on the selection, prefer below, then
// above, and keep it in the selected monitor's work area (including negative coordinates).
internal static class SelectionBubblePlacement
{
    internal static (double X, double Y) Place(double left, double top, double right, double bottom,
        double width, double height, double workLeft, double workTop, double workRight, double workBottom, double gap)
    {
        double minX = workLeft + gap, maxX = Math.Max(minX, workRight - gap - width);
        double minY = workTop + gap, maxY = Math.Max(minY, workBottom - gap - height);
        double x = Math.Clamp(left + (right - left) / 2 - width / 2, minX, maxX);
        double below = bottom + gap, above = top - gap - height;
        double y = below <= maxY ? below : above >= minY ? above : Math.Clamp(below, minY, maxY);
        return (x, y);
    }
}
