namespace Radiance.Features.Lighting;

/// <summary>
/// The light grid starts at 64 and doubles up to 2048.
/// Ctrl+R sets it to half the window, which is 344 cells on the 1280 by 720 hosts.
/// The texture stays on its own grid. The light result is stretched over that same field.
/// A wall fills every light cell of the texture pixel it sits on, so it gets thicker as the light grid grows.
/// </summary>
public static class LightResolution
{
    public static readonly int[] Steps = [64, 128, 256, 512, 1024, 2048];

    static int _cells = Steps[0];

    public static int Cells => _cells;

    public static void Cycle(int direction = 1)
    {
        int count = Steps.Length;
        int step = direction < 0 ? -1 : 1;
        int index = System.Array.IndexOf(Steps, _cells);
        if (index >= 0)
        {
            _cells = Steps[(index + step + count) % count];
            return;
        }

        if (step > 0)
        {
            foreach (int size in Steps)
            {
                if (size > _cells)
                {
                    _cells = size;
                    return;
                }
            }

            _cells = Steps[0];
            return;
        }

        for (int i = count - 1; i >= 0; i--)
        {
            if (Steps[i] < _cells)
            {
                _cells = Steps[i];
                return;
            }
        }

        _cells = Steps[^1];
    }

    /// <summary>
    /// Set the light grid directly. The game uses this for half the window: one light cell per 2 by 2 framebuffer pixels.
    /// </summary>
    public static void Set(int cells)
    {
        if (cells > GpuRayMarch.MaxCells)
        {
            cells = GpuRayMarch.MaxCells;
        }

        _cells = Math.Max(1, cells);
    }

    public static void Reset() => _cells = Steps[0];

    /// <summary>
    /// Copy the texture grid onto the light grid. A finer light grid repeats each texture cell
    /// across its block. A coarser one marks a light cell as a wall when any texture cell in it is a wall,
    /// and keeps the brightest emission. A wall block does not emit.
    /// </summary>
    public static void Resample(
        ReadOnlySpan<Rgb> emission,
        ReadOnlySpan<byte> opaque,
        int gameCells,
        Span<Rgb> lightEmission,
        Span<byte> lightOpaque,
        int lightCells)
    {
        if (lightCells == gameCells)
        {
            emission.CopyTo(lightEmission);
            opaque.CopyTo(lightOpaque);
            return;
        }

        if (lightCells < gameCells)
        {
            Fold(emission, opaque, gameCells, lightEmission, lightOpaque, lightCells);
            return;
        }

        for (int y = 0; y < lightCells; y++)
        {
            int gy = y * gameCells / lightCells;
            for (int x = 0; x < lightCells; x++)
            {
                int gx = x * gameCells / lightCells;
                int source = gx * gameCells + gy;
                int dest = x * lightCells + y;
                bool wall = opaque[source] != 0;
                lightOpaque[dest] = wall ? (byte)1 : (byte)0;
                lightEmission[dest] = wall ? default : emission[source];
            }
        }
    }

    static void Fold(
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
