namespace Radiance.Features.Lighting;

/// <summary>
/// Plain reciprocal hierarchical radiance cascades.
/// </summary>
/// <remarks>
/// Port of the CPU solver in Orion Reed's radiance line-field
/// (<c>site/line-field/lines.ts</c>, the plain rule: no linear merge, no tile phase).
/// A pixel is either free or solid. A solid with emission is a light; a solid without
/// emission is a wall. Four frustums, aimed along +x, -x, +y and -y, each carry light
/// across a quarter turn. Level 1 rays read the two pixels they touch. Longer rays are
/// the transmittance product of their halves and the radiance of the far half plus the
/// near half seen through that transmittance. Merging from the longest ray down stores,
/// on each ray, the light arriving at its start, weighted by the cone
/// <c>atan</c> measure. The pixel value is the mean of the length-1 rays whose cones
/// bracket its centre, times the pixel's transmittance, so a wall or a light reads as
/// zero here and is drawn from the scene instead.
/// </remarks>
public sealed class ReciprocalCascade
{
    readonly record struct Pair(int SecondRow, int NearOffset, int FarRow, int FarOffset, float Weight);

    readonly int _n;
    readonly int _rows;
    readonly int _pad;
    readonly Rgb[] _emission;
    readonly float[] _free;
    readonly Rgb[] _out;
    readonly Level[] _levels;
    readonly Pair[][][] _pairs;

    public ReciprocalCascade(int n)
    {
        if (n < 2 || (n & (n - 1)) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(n), "Cascade size must be a power of two.");
        }

        _n = n;
        _pad = n;
        _rows = n + 2 * _pad;
        _emission = new Rgb[n * n];
        _free = new float[n * n];
        _out = new Rgb[n * n];
        int levels = Log2(n) + 1;
        _levels = new Level[levels];
        _pairs = new Pair[levels][][];
        for (int log = 0; log < levels; log++)
        {
            int length = 1 << log;
            int planes = n / length;
            int directions = 2 * length + 1;
            int rays = planes * _rows * directions;
            _levels[log] = new Level
            {
                Length = length,
                T = new float[rays],
                R = new float[rays * 3],
                M = new float[rays * 3],
            };
            if (length >= 2)
            {
                var table = new Pair[directions][];
                for (int d = -length; d <= length; d++)
                {
                    table[d + length] = PairsOf(d);
                }

                _pairs[log] = table;
            }
            else
            {
                _pairs[log] = [];
            }
        }
    }

    public int Size => _n;

    /// <summary>
    /// Solves the grid. <paramref name="emission"/> and <paramref name="opaque"/> are indexed
    /// <c>x * Size + y</c>. Any non-zero opaque pixel blocks light. Fluence uses the same index.
    /// </summary>
    public void Solve(ReadOnlySpan<Rgb> emission, ReadOnlySpan<byte> opaque, Span<Rgb> fluence)
    {
        if (emission.Length != _n * _n || opaque.Length != _n * _n || fluence.Length != _n * _n)
        {
            throw new ArgumentException("Scene buffers must cover the cascade.");
        }

        fluence.Clear();
        for (int view = 0; view < 4; view++)
        {
            LoadView(view, emission, opaque);
            SolveFrustum();
            for (int x = 0; x < _n; x++)
            {
                for (int y = 0; y < _n; y++)
                {
                    int source = SourceIndex(view, x, y);
                    fluence[source] += _out[x * _n + y];
                }
            }
        }
    }

    void LoadView(int view, ReadOnlySpan<Rgb> emission, ReadOnlySpan<byte> opaque)
    {
        for (int x = 0; x < _n; x++)
        {
            for (int y = 0; y < _n; y++)
            {
                int source = SourceIndex(view, x, y);
                int local = x * _n + y;
                _emission[local] = emission[source];
                _free[local] = opaque[source] == 0 ? 1f : 0f;
            }
        }
    }

    int SourceIndex(int view, int x, int y) => view switch
    {
        0 => x * _n + y,
        1 => (_n - 1 - x) * _n + y,
        2 => y * _n + x,
        _ => y * _n + (_n - 1 - x),
    };

    void SolveFrustum()
    {
        foreach (Level level in _levels)
        {
            Array.Clear(level.T);
            Array.Clear(level.R);
            Array.Clear(level.M);
        }

        Array.Clear(_out);
        int upTo = Log2(_n) - 1;
        Level fine = _levels[0];
        for (int x = 0; x < _n; x++)
        {
            for (int y = 0; y < _rows; y++)
            {
                for (int d = -1; d <= 1; d++)
                {
                    int ray = Ray(1, x, y, d);
                    float passed = Free(x, y + d);
                    fine.T[ray] = Free(x, y) * passed;
                    Rgb near = Emit(x, y);
                    Rgb far = Emit(x, y + d);
                    Write(fine.R, ray, new Rgb(
                        far.R + passed * near.R,
                        far.G + passed * near.G,
                        far.B + passed * near.B));
                }
            }
        }

        for (int length = 2; length <= _n / 2; length *= 2)
        {
            int half = length / 2;
            bool extend = Log2(length) <= upTo;
            Level parent = _levels[Log2(length)];
            Level child = _levels[Log2(half)];
            Pair[][] table = _pairs[Log2(length)];
            int planes = _n / length;
            for (int d = -length; d <= length; d++)
            {
                foreach (Pair pair in table[d + length])
                {
                    for (int plane = 0; plane < planes; plane++)
                    {
                        for (int y = 0; y < _rows; y++)
                        {
                            int nearRow = y + pair.SecondRow;
                            int farRow = y + pair.FarRow;
                            if ((uint)nearRow >= (uint)_rows || (uint)farRow >= (uint)_rows)
                            {
                                continue;
                            }

                            int nearRay = Ray(half, 2 * plane, nearRow, pair.NearOffset);
                            int farRay = Ray(half, 2 * plane + 1, farRow, pair.FarOffset);
                            int dest = Ray(length, plane, y, d);
                            parent.T[dest] += pair.Weight * child.T[nearRay] * child.T[farRay];
                            if (!extend)
                            {
                                continue;
                            }

                            float through = child.T[farRay];
                            int nearRgb = nearRay * 3;
                            int farRgb = farRay * 3;
                            int destRgb = dest * 3;
                            for (int channel = 0; channel < 3; channel++)
                            {
                                parent.R[destRgb + channel] += pair.Weight * (
                                    child.R[farRgb + channel] + through * child.R[nearRgb + channel]);
                            }
                        }
                    }
                }
            }
        }

        int top = _n;
        for (int length = _n / 2; length >= 1; length /= 2)
        {
            if (length >= top)
            {
                continue;
            }

            int parentLength = length * 2;
            Level child = _levels[Log2(length)];
            Level parent = _levels[Log2(parentLength)];
            Pair[][] table = _pairs[Log2(parentLength)];
            int planes = _n / parentLength;
            for (int d = -parentLength; d <= parentLength; d++)
            {
                float cone = ConeWeight(parentLength, d);
                foreach (Pair pair in table[d + parentLength])
                {
                    for (int plane = 0; plane < planes; plane++)
                    {
                        for (int y = 0; y < _rows; y++)
                        {
                            int far = Ray(parentLength, plane, y, d);
                            int nearRow = y + pair.SecondRow;
                            if ((uint)nearRow >= (uint)_rows)
                            {
                                continue;
                            }

                            int nearRay = Ray(length, 2 * plane, nearRow, pair.NearOffset);
                            Add(child.M, nearRay, parent.M, far, pair.Weight);
                            int farRow = y + pair.FarRow;
                            if ((uint)farRow >= (uint)_rows)
                            {
                                continue;
                            }

                            int dest = Ray(length, 2 * plane + 1, farRow, pair.FarOffset);
                            float through = child.T[nearRay];
                            int nearRgb = nearRay * 3;
                            int farRgb = far * 3;
                            int destRgb = dest * 3;
                            for (int channel = 0; channel < 3; channel++)
                            {
                                child.M[destRgb + channel] +=
                                    pair.Weight * through * parent.M[farRgb + channel]
                                    + pair.Weight * cone * child.R[nearRgb + channel];
                            }
                        }
                    }
                }
            }
        }

        Level roots = _levels[0];
        for (int x = 0; x < _n; x++)
        {
            for (int y = _pad; y < _pad + _n; y++)
            {
                var sum = new Rgb(0f, 0f, 0f);
                for (int d = -1; d <= 1; d++)
                {
                    sum += Read(roots.M, Ray(1, x, y, d)) * 0.5f;
                    int other = y - d;
                    if ((uint)other < (uint)_rows)
                    {
                        sum += Read(roots.M, Ray(1, x, other, d)) * (0.5f * Free(x, other));
                    }
                }

                _out[x * _n + (y - _pad)] = sum * Free(x, y);
            }
        }
    }

    int Ray(int length, int plane, int row, int offset)
        => (plane * _rows + row) * (2 * length + 1) + offset + length;

    float Free(int x, int y)
    {
        if ((uint)x >= (uint)_n || y < _pad || y >= _pad + _n)
        {
            return 0f;
        }

        return _free[x * _n + (y - _pad)];
    }

    Rgb Emit(int x, int y)
    {
        if ((uint)x >= (uint)_n || y < _pad || y >= _pad + _n)
        {
            return default;
        }

        return _emission[x * _n + (y - _pad)];
    }

    static void Write(float[] buffer, int ray, Rgb color)
    {
        int index = ray * 3;
        buffer[index] = color.R;
        buffer[index + 1] = color.G;
        buffer[index + 2] = color.B;
    }

    static Rgb Read(float[] buffer, int ray)
    {
        int index = ray * 3;
        return new Rgb(buffer[index], buffer[index + 1], buffer[index + 2]);
    }

    static void Add(float[] dest, int destRay, float[] source, int sourceRay, float scale)
    {
        int to = destRay * 3;
        int from = sourceRay * 3;
        dest[to] += source[from] * scale;
        dest[to + 1] += source[from + 1] * scale;
        dest[to + 2] += source[from + 2] * scale;
    }

    /// <summary>Share of the circle in the offset bin, clipped to a quarter turn either way.</summary>
    public static float ConeWeight(int length, int offset)
    {
        float span = length;
        return MathF.Atan(Math.Clamp((offset + 0.5f) / span, -1f, 1f))
            - MathF.Atan(Math.Clamp((offset - 0.5f) / span, -1f, 1f));
    }

    static Pair[] PairsOf(int offset)
    {
        int half = FloorHalf(offset);
        if ((offset & 1) == 0)
        {
            return [new Pair(0, half, half, half, 1f)];
        }

        return
        [
            new Pair(0, half, half, half + 1, 0.5f),
            new Pair(0, half + 1, half + 1, half, 0.5f),
        ];
    }

    /// <summary>Matches <c>Math.floor(offset / 2)</c>, including negative offsets.</summary>
    public static int FloorHalf(int offset) => offset >= 0 ? offset / 2 : (offset - 1) / 2;

    static int Log2(int value)
    {
        int log = 0;
        while ((1 << log) < value)
        {
            log++;
        }

        return log;
    }

    sealed class Level
    {
        public int Length;
        public float[] T = [];
        public float[] R = [];
        public float[] M = [];
    }
}
