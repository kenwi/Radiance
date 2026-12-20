using System.Buffers;

namespace Radiance.Features.Lighting;

/// <summary>
/// Exact fluence of the grid: the angle of each light square, or zero when a wall
/// sits on the segment to that light. This is the radiance reference integral, so a
/// small light falls off smoothly instead of travelling down a handful of rays.
/// A light is not a wall. Its own cell is included, so the center is the brightest
/// point instead of a hole, and a ray may pass through it.
/// </summary>
public static class SolidAngle
{
    public static void Solve(ReadOnlySpan<Rgb> emission, ReadOnlySpan<byte> opaque, Span<Rgb> fluence)
    {
        int n = (int)MathF.Sqrt(emission.Length);
        if (n < 1 || n * n != emission.Length || opaque.Length != emission.Length || fluence.Length != emission.Length)
        {
            return;
        }

        int[] lights = ArrayPool<int>.Shared.Rent(emission.Length);
        try
        {
            Solve(emission, opaque, fluence, n, lights);
        }
        finally
        {
            ArrayPool<int>.Shared.Return(lights);
        }
    }

    static void Solve(ReadOnlySpan<Rgb> emission, ReadOnlySpan<byte> opaque, Span<Rgb> fluence, int n, int[] lights)
    {
        int count = 0;
        for (int i = 0; i < emission.Length; i++)
        {
            Rgb emitted = emission[i];
            if (emitted.R + emitted.G + emitted.B <= 0f)
            {
                continue;
            }

            lights[count++] = i;
        }

        for (int x = 0; x < n; x++)
        {
            for (int y = 0; y < n; y++)
            {
                int self = x * n + y;
                if (opaque[self] != 0)
                {
                    fluence[self] = default;
                    continue;
                }

                float px = x + 0.5f;
                float py = y + 0.5f;
                var sum = new Rgb(0f, 0f, 0f);
                for (int k = 0; k < count; k++)
                {
                    int index = lights[k];
                    int lx = index / n;
                    int ly = index - lx * n;
                    if (!Sees(x, y, lx, ly, opaque, n))
                    {
                        continue;
                    }

                    sum += emission[index] * Cover(px, py, lx, ly);
                }

                fluence[self] = sum;
            }
        }
    }

    /// <summary>Angle subtended by the unit square that starts at the light cell.</summary>
    public static float Cover(float px, float py, int lx, int ly)
    {
        float baseAngle = MathF.Atan2(ly + 0.5f - py, lx + 0.5f - px);
        float lo = float.PositiveInfinity;
        float hi = float.NegativeInfinity;
        for (int corner = 0; corner < 4; corner++)
        {
            float cx = lx + (corner & 1);
            float cy = ly + (corner >> 1);
            float angle = MathF.Atan2(cy - py, cx - px) - baseAngle;
            angle -= MathF.Tau * MathF.Round(angle / MathF.Tau);
            lo = MathF.Min(lo, angle);
            hi = MathF.Max(hi, angle);
        }

        return MathF.Max(0f, hi - lo);
    }

    static bool Sees(int x0, int y0, int x1, int y1, ReadOnlySpan<byte> opaque, int n)
    {
        float dx = x1 - x0;
        float dy = y1 - y0;
        float ax = MathF.Abs(dx);
        float ay = MathF.Abs(dy);
        if (ax < 1e-6f && ay < 1e-6f)
        {
            return true;
        }

        int stepX = dx > 0f ? 1 : -1;
        int stepY = dy > 0f ? 1 : -1;
        float tMaxX = ax > 1e-6f ? 0.5f / ax : 1e20f;
        float tMaxY = ay > 1e-6f ? 0.5f / ay : 1e20f;
        float tDeltaX = ax > 1e-6f ? 1f / ax : 1e20f;
        float tDeltaY = ay > 1e-6f ? 1f / ay : 1e20f;
        int x = x0;
        int y = y0;
        for (int i = 0; i < n * 2; i++)
        {
            if (tMaxX < tMaxY)
            {
                x += stepX;
                tMaxX += tDeltaX;
            }
            else
            {
                y += stepY;
                tMaxY += tDeltaY;
            }

            if ((uint)x >= (uint)n || (uint)y >= (uint)n)
            {
                return false;
            }

            if (x == x1 && y == y1)
            {
                return true;
            }

            if (opaque[x * n + y] != 0)
            {
                return false;
            }
        }

        return false;
    }
}
