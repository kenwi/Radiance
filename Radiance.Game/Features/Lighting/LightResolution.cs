using Radiance.Features.Editing;

namespace Radiance.Features.Lighting;

/// <summary>
/// The light grid is the game grid, or half of it, or a quarter of it.
/// The floor texture stays on the game grid. A wall covers the whole light cell it touches.
/// </summary>
public static class LightResolution
{
    static readonly int[] Scales = [1, 2, 4];

    public static int Index { get; private set; }

    public static int Scale => Scales[Index];

    public static string Label => Scale switch
    {
        2 => "1/2",
        4 => "1/4",
        _ => "1/1",
    };

    public static void Cycle() => Index = (Index + 1) % Scales.Length;

    public static void Reset() => Index = 0;

    public static int Cells(int gameCells)
    {
        int scale = Math.Max(1, Scale);
        return Math.Max(1, Math.Max(1, gameCells) / scale);
    }

    /// <summary>
    /// A dark pixel fills every game cell of its light cell, so the wall is as thick as the light sample.
    /// </summary>
    public static void Cover(int x, int y, int cells, int scale, HashSet<(int X, int Y)> seen, List<(int X, int Y)> walls)
    {
        int span = Math.Max(1, scale);
        int x0 = x / span * span;
        int y0 = y / span * span;
        for (int dy = 0; dy < span; dy++)
        {
            int wy = y0 + dy;
            if ((uint)wy >= (uint)cells)
            {
                continue;
            }

            for (int dx = 0; dx < span; dx++)
            {
                int wx = x0 + dx;
                if ((uint)wx >= (uint)cells)
                {
                    continue;
                }

                if (seen.Add((wx, wy)))
                {
                    walls.Add((wx, wy));
                }
            }
        }
    }

    public static void Thicken(List<(int X, int Y, PaintKind Kind, Rgb Color)> cells, int grid, int scale)
    {
        if (scale <= 1 || cells.Count == 0)
        {
            return;
        }

        var seen = new HashSet<(int X, int Y)>();
        var extra = new List<(int X, int Y, PaintKind Kind, Rgb Color)>();
        foreach ((int x, int y, PaintKind kind, Rgb color) in cells)
        {
            if (kind != PaintKind.Wall)
            {
                continue;
            }

            int span = scale;
            int x0 = x / span * span;
            int y0 = y / span * span;
            for (int dy = 0; dy < span; dy++)
            {
                int wy = y0 + dy;
                if ((uint)wy >= (uint)grid)
                {
                    continue;
                }

                for (int dx = 0; dx < span; dx++)
                {
                    int wx = x0 + dx;
                    if ((uint)wx >= (uint)grid || !seen.Add((wx, wy)) || (wx == x && wy == y))
                    {
                        continue;
                    }

                    extra.Add((wx, wy, PaintKind.Wall, default));
                }
            }
        }

        cells.AddRange(extra);
    }

    /// <summary>
    /// Fold the game grid into the light grid. A light cell is a wall when any game cell in it is a wall.
    /// Emission is the brightest game cell in the block, and a wall block does not emit.
    /// </summary>
    public static void Downsample(
        ReadOnlySpan<Rgb> emission,
        ReadOnlySpan<byte> opaque,
        int gameCells,
        Span<Rgb> lightEmission,
        Span<byte> lightOpaque,
        int lightCells)
    {
        for (int y = 0; y < lightCells; y++)
        {
            int y0 = y * gameCells / lightCells;
            int y1 = Math.Max(y0 + 1, (y + 1) * gameCells / lightCells);
            for (int x = 0; x < lightCells; x++)
            {
                int x0 = x * gameCells / lightCells;
                int x1 = Math.Max(x0 + 1, (x + 1) * gameCells / lightCells);
                bool wall = false;
                Rgb brightest = default;
                float brightestSum = -1f;
                for (int gy = y0; gy < y1 && gy < gameCells; gy++)
                {
                    for (int gx = x0; gx < x1 && gx < gameCells; gx++)
                    {
                        int index = gx * gameCells + gy;
                        if (opaque[index] != 0)
                        {
                            wall = true;
                        }

                        Rgb emitted = emission[index];
                        float sum = emitted.R + emitted.G + emitted.B;
                        if (sum > brightestSum)
                        {
                            brightestSum = sum;
                            brightest = emitted;
                        }
                    }
                }

                int dest = x * lightCells + y;
                lightOpaque[dest] = wall ? (byte)1 : (byte)0;
                lightEmission[dest] = wall ? default : brightest;
            }
        }
    }
}
