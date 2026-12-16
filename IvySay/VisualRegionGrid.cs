namespace IvySay;

// Coordinates use the visual executor's [0,1000) virtual-desktop space. Each
// decision chooses one cell, never arbitrary executable coordinates.
internal static class VisualRegionGrid
{
    internal const int Side = 4;
    internal const int Rounds = 3;
    internal readonly record struct Region(int Left, int Top, int Right, int Bottom)
    {
        internal bool Valid => Left >= 0 && Top >= 0 && Right <= 1000 && Bottom <= 1000 && Right > Left && Bottom > Top;
    }
    internal static Region Whole => new(0, 0, 1000, 1000);
    internal static Region Cell(Region region, int item)
    {
        if (!region.Valid || item is < 0 or >= Side * Side || region.Right - region.Left < Side || region.Bottom - region.Top < Side)
            throw new ArgumentOutOfRangeException(nameof(item));
        int col = item % Side, row = item / Side;
        int width = region.Right - region.Left, height = region.Bottom - region.Top;
        return new(region.Left + width * col / Side, region.Top + height * row / Side,
            region.Left + width * (col + 1) / Side, region.Top + height * (row + 1) / Side);
    }
    internal static (int X, int Y) Center(Region region)
    {
        if (!region.Valid) throw new ArgumentOutOfRangeException(nameof(region));
        return ((region.Left + region.Right - 1) / 2, (region.Top + region.Bottom - 1) / 2);
    }
}
