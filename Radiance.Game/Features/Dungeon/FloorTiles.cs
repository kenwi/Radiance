using Radiance.Features.Lighting;

namespace Radiance.Features.Dungeon;

/// <summary>
/// One tile on the floor sheet. Edge luma is the darkest and lightest pixel on its border.
/// </summary>
public readonly record struct FloorTile(int Gid, float MeanLuma, float StdDev, float EdgeMin, float EdgeMax);

/// <summary>
/// Plain floor fills from the tileset. A wall edge, water, or a prop leaves the luma band of the
/// plain floor, or breaks the border, and is left out. The kept tiles alternate across the field.
/// </summary>
public static class FloorTiles
{
    public static int[] Fills(ReadOnlySpan<FloorTile> tiles, float primaryLuma)
    {
        var kept = new List<int>();
        for (int i = 0; i < tiles.Length; i++)
        {
            FloorTile tile = tiles[i];
            if (tile.StdDev >= FloorVariation.MaxStdDev)
            {
                continue;
            }

            if (MathF.Abs(tile.MeanLuma - primaryLuma) > FloorVariation.LumaWindow)
            {
                continue;
            }

            if (MathF.Abs(tile.EdgeMin - primaryLuma) > FloorVariation.LumaWindow
                || MathF.Abs(tile.EdgeMax - primaryLuma) > FloorVariation.LumaWindow)
            {
                continue;
            }

            kept.Add(tile.Gid);
        }

        kept.Sort();
        return kept.ToArray();
    }

    /// <summary>Lighting-cell coordinate of the tile that covers that cell.</summary>
    public static int Block(int cell, int cellsPerTile)
        => cellsPerTile <= 1 ? cell : cell / cellsPerTile;

    /// <summary>
    /// A pixel darker than the plain floor, outside the floor's luma window, is a crack.
    /// Those cells become walls after the tiles are placed.
    /// </summary>
    public static bool IsDark(float luma, float floorLuma)
        => floorLuma - luma > FloorVariation.LumaWindow;

    /// <summary>
    /// Cells whose placed tile pixel is dark. One tile pixel is one cell.
    /// <paramref name="lumaByGid"/> is row-major, <c>tileWidth</c> by <c>tileHeight</c>.
    /// </summary>
    public static void CollectWalls(
        int cells,
        int tileWidth,
        int tileHeight,
        ReadOnlySpan<int> fills,
        IReadOnlyDictionary<int, float[]> lumaByGid,
        float floorLuma,
        List<(int X, int Y)> walls,
        int lightScale = 1)
    {
        if (tileWidth <= 0 || tileHeight <= 0 || fills.Length == 0 || cells <= 0)
        {
            return;
        }

        var seen = new HashSet<(int X, int Y)>();

        int tilesX = Math.Max(1, cells / tileWidth);
        int tilesY = Math.Max(1, cells / tileHeight);
        int width = Math.Min(cells, tilesX * tileWidth);
        int height = Math.Min(cells, tilesY * tileHeight);
        for (int y = 0; y < height; y++)
        {
            int tileY = y / tileHeight;
            int pixelY = y % tileHeight;
            for (int x = 0; x < width; x++)
            {
                int tileX = x / tileWidth;
                int pixelX = x % tileWidth;
                int gid = At(tileX, tileY, fills);
                if (!lumaByGid.TryGetValue(gid, out float[]? luma))
                {
                    continue;
                }

                int index = pixelY * tileWidth + pixelX;
                if ((uint)index >= (uint)luma.Length)
                {
                    continue;
                }

                if (IsDark(luma[index], floorLuma))
                {
                    LightResolution.Cover(x, y, cells, lightScale, seen, walls);
                }
            }
        }
    }

    /// <summary>Diagonal cycle, so neighbors differ whenever more than one fill is kept.</summary>
    public static int At(int x, int y, ReadOnlySpan<int> fills)
    {
        if (fills.Length == 0)
        {
            return 0;
        }

        int index = (int)((uint)(x + y) % (uint)fills.Length);
        return fills[index];
    }
}
