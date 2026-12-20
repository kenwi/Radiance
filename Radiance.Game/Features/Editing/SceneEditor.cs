using System.Numerics;
using Radiance.Features.Lighting;

namespace Radiance.Features.Editing;

public enum PaintKind
{
    Wall,
    Light,
    Erase,
}

/// <summary>
/// Strokes of walls, lights and erasures. Replayed in order onto the cascade grid.
/// A light is an opaque emitter. A wall is opaque and dark. Either blocks the rays.
/// </summary>
public sealed class SceneEditor
{
    public const int Cells = 64;

    readonly record struct Dab(int X, int Y, PaintKind Kind, Rgb Color);

    readonly record struct Stroke(Dab[] Dabs);

    readonly List<Stroke> _history = [];
    readonly List<Dab> _active = [];
    readonly HashSet<int> _covered = [];

    Vector2 _last;
    PaintKind _activeKind;
    bool _drawing;

    public PaintKind Tool { get; set; } = PaintKind.Wall;

    public int Radius { get; set; }

    public Rgb LightColor { get; set; } = new(1f, 0.86f, 0.55f);

    public bool Drawing => _drawing;

    public bool Dirty { get; private set; } = true;

    public void Touch() => Dirty = true;

    public int StrokeCount => _history.Count;

    public readonly record struct Ink(int X, int Y, PaintKind Kind, Rgb Color);

    public void CopyActive(List<Ink> sink)
    {
        sink.Clear();
        foreach (Dab dab in _active)
        {
            sink.Add(new Ink(dab.X, dab.Y, dab.Kind, dab.Color));
        }
    }

    public void BeginStroke(Vector2 world, PaintKind kind)
    {
        EndStroke();
        _drawing = true;
        _activeKind = kind;
        _last = world;
        _covered.Clear();
        Stamp(world, kind);
        Dirty = true;
    }

    public void ContinueStroke(Vector2 world)
    {
        if (!_drawing)
        {
            return;
        }

        float dx = world.X - _last.X;
        float dy = world.Y - _last.Y;
        float distance = MathF.Sqrt(dx * dx + dy * dy);
        int steps = Math.Max(1, (int)MathF.Ceiling(distance * 2f));
        for (int step = 1; step <= steps; step++)
        {
            float t = step / (float)steps;
            Stamp(new Vector2(_last.X + dx * t, _last.Y + dy * t), _activeKind);
        }

        _last = world;
        Dirty = true;
    }

    public void EndStroke()
    {
        if (!_drawing)
        {
            return;
        }

        _drawing = false;
        if (_active.Count > 0)
        {
            _history.Add(new Stroke(_active.ToArray()));
        }

        _active.Clear();
        _covered.Clear();
        Dirty = true;
    }

    public void Undo()
    {
        if (_drawing)
        {
            _drawing = false;
            _active.Clear();
            _covered.Clear();
            Dirty = true;
            return;
        }

        if (_history.Count == 0)
        {
            return;
        }

        _history.RemoveAt(_history.Count - 1);
        Dirty = true;
    }

    public void Clear()
    {
        _drawing = false;
        _active.Clear();
        _covered.Clear();
        _history.Clear();
        Dirty = true;
    }

    public void Rasterize(Span<Rgb> emission, Span<byte> opaque)
    {
        emission.Clear();
        opaque.Clear();
        foreach (Stroke stroke in _history)
        {
            Apply(stroke.Dabs, emission, opaque);
        }

        Apply(_active, emission, opaque);
        Dirty = false;
    }

    static void Apply(IReadOnlyList<Dab> dabs, Span<Rgb> emission, Span<byte> opaque)
    {
        foreach (Dab dab in dabs)
        {
            int index = dab.X * Cells + dab.Y;
            if (dab.Kind == PaintKind.Erase)
            {
                opaque[index] = 0;
                emission[index] = default;
                continue;
            }

            opaque[index] = 1;
            emission[index] = dab.Kind == PaintKind.Light ? dab.Color : default;
        }
    }

    void Stamp(Vector2 world, PaintKind kind)
    {
        int x = (int)MathF.Floor(world.X);
        int y = (int)MathF.Floor(world.Y);
        int radius = Radius;
        for (int dy = -radius; dy <= radius; dy++)
        {
            for (int dx = -radius; dx <= radius; dx++)
            {
                if (dx * dx + dy * dy > radius * radius)
                {
                    continue;
                }

                Put(x + dx, y + dy, kind);
            }
        }
    }

    void Put(int x, int y, PaintKind kind)
    {
        if ((uint)x >= Cells || (uint)y >= Cells)
        {
            return;
        }

        if (!_covered.Add(y * Cells + x))
        {
            return;
        }

        Rgb color = kind == PaintKind.Light ? LightColor : default;
        _active.Add(new Dab(x, y, kind, color));
    }
}
