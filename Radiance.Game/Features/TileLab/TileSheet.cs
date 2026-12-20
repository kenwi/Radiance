namespace Radiance.Features.TileLab;

/// <summary>
/// One 16 by 16 cut from a sprite sheet. <see cref="Index"/> is row-major in the sheet grid.
/// </summary>
public readonly record struct TileSlice(int Index, int SheetX, int SheetY, bool HasAlpha);

public static class TileSheet
{
    public const int TileSize = 16;

    public const string FileName = "walls_floor.png";

    public static int Columns(int sheetWidth) => Math.Max(0, sheetWidth / TileSize);

    public static int Rows(int sheetHeight) => Math.Max(0, sheetHeight / TileSize);

    public static int Count(int sheetWidth, int sheetHeight) => Columns(sheetWidth) * Rows(sheetHeight);

    /// <summary>Keep tiles that have at least one pixel with alpha above the threshold.</summary>
    public static TileSlice[] CatalogFromRgba(int sheetWidth, int sheetHeight, ReadOnlySpan<byte> rgba, int alphaThreshold = 8)
    {
        int columns = Columns(sheetWidth);
        int rows = Rows(sheetHeight);
        if (columns == 0 || rows == 0 || rgba.Length < sheetWidth * sheetHeight * 4)
        {
            return [];
        }

        var kept = new List<TileSlice>(columns * rows);
        int index = 0;
        for (int row = 0; row < rows; row++)
        {
            for (int col = 0; col < columns; col++)
            {
                int sx = col * TileSize;
                int sy = row * TileSize;
                bool visible = HasVisiblePixel(sheetWidth, sx, sy, rgba, alphaThreshold);
                kept.Add(new TileSlice(index, sx, sy, visible));
                index++;
            }
        }

        return kept.ToArray();
    }

    static bool HasVisiblePixel(int sheetWidth, int sx, int sy, ReadOnlySpan<byte> rgba, int alphaThreshold)
    {
        for (int y = 0; y < TileSize; y++)
        {
            int row = (sy + y) * sheetWidth * 4;
            for (int x = 0; x < TileSize; x++)
            {
                int i = row + (sx + x) * 4 + 3;
                if ((uint)i < (uint)rgba.Length && rgba[i] > alphaThreshold)
                {
                    return true;
                }
            }
        }

        return false;
    }
}