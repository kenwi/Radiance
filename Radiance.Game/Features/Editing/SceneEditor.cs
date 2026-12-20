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
/// Strokes of walls, lights and erasures. Replayed in order onto the grid.
/// A light writes emission and stays open, so it does not block other rays.
/// A wall is opaque and dark.
/// </summary>
public sealed class SceneEditor
{
    public const int DefaultCells = 64;

    public int Cells { get; private set; }

    readonly record struct Dab(int X, int Y, PaintKind Kind, Rgb Color);

    readonly record struct Stroke(Dab[] Dabs);

    readonly List<Stroke> _base = [];
    readonly List<Stroke> _history = [];
    readonly List<Dab> _active = [];
    readonly HashSet<int> _covered = [];

    public SceneEditor(int cells = DefaultCells)
    {
        Cells = Math.Max(1, cells);
    }

    Vector2 _last;
    PaintKind _activeKind;
    bool _drawing;

    public PaintKind Tool { get; set; } = PaintKind.Wall;

    public int Radius { get; set; }

    public Rgb LightColor { get; set; } = new(1f, 0.86f, 0.55f);

    /// <summary>Scale applied to <see cref="LightColor"/> when a light cell is painted. 1 is full.</summary>
    public float Intensity { get; set; } = 1f;

    public bool Drawing => _drawing;

    public bool Dirty { get; private set; } = true;

    public void Touch() => Dirty = true;

    public void Resize(int cells)
    {
        if (cells < 1 || cells == Cells)
        {
            return;
        }

        Cells = cells;
        Dirty = true;
    }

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
        bool added = false;
        for (int step = 1; step <= steps; step++)
        {
            float t = step / (float)steps;
            added |= Stamp(new Vector2(_last.X + dx * t, _last.Y + dy * t), _activeKind);
        }

        _last = world;
        if (added)
        {
            Dirty = true;
        }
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

    /// <summary>
    /// Drop painted strokes on a scene that has a seed, so the next <see cref="SetBase"/> is the field again.
    /// A scene with no seed keeps what was painted.
    /// </summary>
    public void ResetToSeed()
    {
        if (_base.Count == 0)
        {
            return;
        }

        Clear();
    }

    /// <summary>Replace the scene seed. Painted strokes stay on top until <see cref="Clear"/>.</summary>
    public void SetBase(params IReadOnlyList<(int X, int Y, PaintKind Kind, Rgb Color)>[] strokes)
    {
        _base.Clear();
        foreach (IReadOnlyList<(int X, int Y, PaintKind Kind, Rgb Color)> stroke in strokes)
        {
            Dab[] dabs = ToDabs(stroke, scaleLights: false);
            if (dabs.Length > 0)
            {
                _base.Add(new Stroke(dabs));
            }
        }

        Dirty = true;
    }

    /// <summary>One finished stroke, already in grid cells. Used to seed a scene before anyone paints.</summary>
    public void AddStroke(IReadOnlyList<(int X, int Y, PaintKind Kind, Rgb Color)> cells)
    {
        if (cells.Count == 0)
        {
            return;
        }

        Dab[] dabs = ToDabs(cells, scaleLights: true);
        if (dabs.Length == 0)
        {
            return;
        }

        _history.Add(new Stroke(dabs));
        Dirty = true;
    }

    Dab[] ToDabs(IReadOnlyList<(int X, int Y, PaintKind Kind, Rgb Color)> cells, bool scaleLights)
    {
        var dabs = new List<Dab>(cells.Count);
        float scale = scaleLights ? Math.Clamp(Intensity, 0f, 1f) : 1f;
        foreach ((int x, int y, PaintKind kind, Rgb color) in cells)
        {
            if ((uint)x >= Cells || (uint)y >= Cells)
            {
                continue;
            }

            Rgb stored = kind == PaintKind.Light ? color * scale : default;
            dabs.Add(new Dab(x, y, kind, stored));
        }

        return dabs.ToArray();
    }

    public void Rasterize(Span<Rgb> emission, Span<byte> opaque)
    {
        emission.Clear();
        opaque.Clear();
        foreach (Stroke stroke in _base)
        {
            Apply(stroke.Dabs, emission, opaque);
        }

        foreach (Stroke stroke in _history)
        {
            Apply(stroke.Dabs, emission, opaque);
        }

        Apply(_active, emission, opaque);
        Dirty = false;
    }

    void Apply(IReadOnlyList<Dab> dabs, Span<Rgb> emission, Span<byte> opaque)
    {
        foreach (Dab dab in dabs)
        {
            if ((uint)dab.X >= (uint)Cells || (uint)dab.Y >= (uint)Cells)
            {
                continue;
            }

            int index = dab.X * Cells + dab.Y;
            if (dab.Kind == PaintKind.Erase)
            {
                opaque[index] = 0;
                emission[index] = default;
                continue;
            }

            if (dab.Kind == PaintKind.Light)
            {
                opaque[index] = 0;
                emission[index] = dab.Color;
                continue;
            }

            opaque[index] = 1;
            emission[index] = default;
        }
    }

    bool Stamp(Vector2 world, PaintKind kind)
    {
        int x = (int)MathF.Floor(world.X);
        int y = (int)MathF.Floor(world.Y);
        int radius = Radius;
        bool added = false;
        for (int dy = -radius; dy <= radius; dy++)
        {
            for (int dx = -radius; dx <= radius; dx++)
            {
                if (dx * dx + dy * dy > radius * radius)
                {
                    continue;
                }

                added |= Put(x + dx, y + dy, kind);
            }
        }

        return added;
    }

    bool Put(int x, int y, PaintKind kind)
    {
        if ((uint)x >= Cells || (uint)y >= Cells)
        {
            return false;
        }

        if (!_covered.Add(y * Cells + x))
        {
            return false;
        }

        float scale = Math.Clamp(Intensity, 0f, 1f);
        Rgb color = kind == PaintKind.Light ? LightColor * scale : default;
        _active.Add(new Dab(x, y, kind, color));
        return true;
    }
}
