namespace Radiance.Features.Dungeon;

/// <summary>
/// One measured floor tile. Mean luma and deviation come from its pixels.
/// </summary>
public readonly record struct TileSample(int Gid, int Count, float MeanLuma, float StdDev);

/// <summary>
/// Picks among the plain floor tiles so a field of one repeating tile gains a little variation.
/// Edge and rock tiles stay where the map placed them.
/// </summary>
public static class FloorVariation
{
    public const float LumaWindow = 12f;

    public const float MaxStdDev = 22f;

    public static int[] Cycle(ReadOnlySpan<TileSample> samples)
    {
        if (samples.Length == 0)
        {
            return [];
        }

        int primaryIndex = 0;
        for (int i = 1; i < samples.Length; i++)
        {
            if (samples[i].Count > samples[primaryIndex].Count)
            {
                primaryIndex = i;
            }
        }

        TileSample primary = samples[primaryIndex];
        var kept = new List<int>();
        for (int i = 0; i < samples.Length; i++)
        {
            TileSample sample = samples[i];
            bool same = sample.Gid == primary.Gid;
            bool subtle = MathF.Abs(sample.MeanLuma - primary.MeanLuma) <= LumaWindow
                          && sample.StdDev < MaxStdDev;
            if (same || subtle)
            {
                kept.Add(sample.Gid);
            }
        }

        kept.Sort();
        return kept.ToArray();
    }

    public static int Pick(int x, int y, int authored, int primary, ReadOnlySpan<int> cycle)
    {
        if (authored != primary || cycle.Length <= 1)
        {
            return authored;
        }

        int index = (int)((uint)(x + y) % (uint)cycle.Length);
        return cycle[index];
    }

    /// <summary>Only the Floor layer alternates. Other layers keep the tile the map authored.</summary>
    public static int ForLayer(string layer, int x, int y, int authored, int primary, ReadOnlySpan<int> cycle)
    {
        if (!string.Equals(layer, "Floor", StringComparison.Ordinal))
        {
            return authored;
        }

        return Pick(x, y, authored, primary, cycle);
    }
}

/// <summary>
/// Maps a destination pixel back to the tileset. Matches Tiled's orthogonal flip:
/// scale, then a clockwise quarter-turn when the diagonal flag is set.
/// </summary>
public static class TileFlip
{
    public static (int X, int Y) Source(int x, int y, int size, bool flipH, bool flipV, bool flipD)
    {
        float center = (size - 1) * 0.5f;
        float dx = x - center;
        float dy = y - center;
        if (flipD)
        {
            float turnedX = dy;
            float turnedY = -dx;
            dx = turnedX;
            dy = turnedY;
        }

        bool mirrorX = flipD ? flipV : flipH;
        bool mirrorY = flipD ? !flipH : flipV;
        if (mirrorX)
        {
            dx = -dx;
        }

        if (mirrorY)
        {
            dy = -dy;
        }

        int sx = (int)MathF.Round(dx + center);
        int sy = (int)MathF.Round(dy + center);
        return (sx, sy);
    }
}
