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
