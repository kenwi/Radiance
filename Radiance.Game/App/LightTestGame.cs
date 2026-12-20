using System.Numerics;
using Radiance.Features.Dungeon;
using Radiance.Features.Editing;
using Radiance.Features.Input;
using Radiance.Features.Lighting;
using Radiance.Features.Rendering;
using Radiance.Features.Scenes;
using Rayforge;
using Raylib_cs;

namespace Radiance.App;

/// <summary>
/// Draw walls and lights. Each light contributes the angle of its cell, and a wall
/// on the way blocks it. Page Up and Page Down switch scenes. The brush intensity
/// is chosen before the stroke and stored in the cell both solvers read.
/// </summary>
public sealed class LightTestGame : GameBase
{
    const float Margin = 16f;
    const int IntensitySteps = 10;

    static readonly Rgb[] Palette =
    [
        new(1f, 0.86f, 0.55f),
        new(1f, 0.35f, 0.28f),
        new(0.35f, 0.85f, 0.45f),
        new(0.4f, 0.62f, 1f),
        new(0.92f, 0.92f, 0.95f),
    ];

    readonly SceneEditor[] _editors = SceneList.CreateEditors();
    readonly GpuRayMarch _gpu = new();
    readonly FieldView _view = new();
    readonly Rgb[] _emission = new Rgb[SceneEditor.Cells * SceneEditor.Cells];
    readonly byte[] _opaque = new byte[SceneEditor.Cells * SceneEditor.Cells];
    readonly Rgb[] _fluence = new Rgb[SceneEditor.Cells * SceneEditor.Cells];
    readonly List<SceneEditor.Ink> _preview = [];

    LightSolver _solver = LightSolver.Gpu;
    int _scene;
    int _palette;
    int _intensityStep = IntensitySteps;
    PaintKind _tool = PaintKind.Wall;
    int _radius;
    double _solveMs;
    bool _solved;

    SceneEditor Editor => _editors[_scene];

    protected override void OnInitialize()
    {
        _gpu.Load(Context.IsBrowser);
        Solve();
        Context.Log.Info(
            $"Radiance ready (browser={Context.IsBrowser}, cells={SceneEditor.Cells}, " +
            $"solver={SolverName()}, gpu={_gpu.IsReady})");
    }

    public override void Update(float deltaTime)
    {
        if (Raylib.IsKeyPressed(KeyboardKey.Escape))
        {
            Context.Runtime.RequestQuit();
            return;
        }

        if (Raylib.IsKeyPressed(KeyboardKey.F))
        {
            Context.Runtime.ToggleFullscreen();
        }

        if (Raylib.IsKeyPressed(KeyboardKey.One))
        {
            _tool = PaintKind.Wall;
        }

        if (Raylib.IsKeyPressed(KeyboardKey.Two))
        {
            _tool = PaintKind.Light;
        }

        if (Raylib.IsKeyPressed(KeyboardKey.Three))
        {
            _tool = PaintKind.Erase;
        }

        if (Raylib.IsKeyPressed(KeyboardKey.Tab))
        {
            _tool = _tool == PaintKind.Wall ? PaintKind.Light : PaintKind.Wall;
        }

        if (Raylib.IsKeyPressed(KeyboardKey.Q))
        {
            _palette = (_palette + 1) % Palette.Length;
        }

        if (Raylib.IsKeyPressed(KeyboardKey.Minus) || Raylib.IsKeyPressed(KeyboardKey.KpSubtract))
        {
            _intensityStep = Math.Max(1, _intensityStep - 1);
        }

        if (Raylib.IsKeyPressed(KeyboardKey.Equal) || Raylib.IsKeyPressed(KeyboardKey.KpAdd))
        {
            _intensityStep = Math.Min(IntensitySteps, _intensityStep + 1);
        }

        if (Raylib.IsKeyPressed(KeyboardKey.LeftBracket))
        {
            _radius = Math.Max(0, _radius - 1);
        }

        if (Raylib.IsKeyPressed(KeyboardKey.RightBracket))
        {
            _radius = Math.Min(4, _radius + 1);
        }

        if (Raylib.IsKeyPressed(KeyboardKey.PageDown))
        {
            Cycle(1);
        }

        if (Raylib.IsKeyPressed(KeyboardKey.PageUp))
        {
            Cycle(-1);
        }

        if (Raylib.IsKeyPressed(KeyboardKey.Z))
        {
            Editor.Undo();
        }

        if (Raylib.IsKeyPressed(KeyboardKey.C))
        {
            Editor.Clear();
        }

        if (Raylib.IsKeyPressed(KeyboardKey.G))
        {
            _solver = _solver == LightSolver.Gpu ? LightSolver.Cpu : LightSolver.Gpu;
            Editor.Touch();
        }

        SceneEditor editor = Editor;
        editor.Tool = _tool;
        editor.Radius = _radius;
        editor.LightColor = Palette[_palette];
        editor.Intensity = _intensityStep / (float)IntensitySteps;

        PointerMetrics metrics = PointerMetricsForFrame();
        Vector2 backing = metrics.ToBacking(Raylib.GetMousePosition());
        FieldFrame frame = Field();
        Vector2 world = frame.ToWorld(backing);
        bool inside = frame.Contains(world);

        bool leftDown = Raylib.IsMouseButtonDown(MouseButton.Left);
        bool rightDown = Raylib.IsMouseButtonDown(MouseButton.Right);
        bool leftPressed = Raylib.IsMouseButtonPressed(MouseButton.Left);
        bool rightPressed = Raylib.IsMouseButtonPressed(MouseButton.Right);

        if (rightPressed && inside)
        {
            editor.BeginStroke(world, PaintKind.Erase);
        }
        else if (leftPressed && inside)
        {
            editor.BeginStroke(world, editor.Tool);
        }

        if (editor.Drawing && (leftDown || rightDown))
        {
            editor.ContinueStroke(world);
        }
        else if (editor.Drawing)
        {
            editor.EndStroke();
        }

        if (editor.Dirty)
        {
            Solve();
        }
    }

    void Cycle(int direction)
    {
        SceneEditor current = Editor;
        if (current.Drawing)
        {
            current.EndStroke();
        }

        _scene = (_scene + direction + _editors.Length) % _editors.Length;
        Editor.Touch();
        Context.Log.Info($"scene {SceneList.All[_scene].Name}");
    }

    public override void Draw()
    {
        int width = Raylib.GetScreenWidth();
        int height = Raylib.GetScreenHeight();
        FieldFrame frame = Field();
        PointerMetrics metrics = PointerMetricsForFrame();
        Vector2 backing = metrics.ToBacking(Raylib.GetMousePosition());
        Vector2 world = frame.ToWorld(backing);

        Raylib.BeginDrawing();
        Raylib.ClearBackground(new Color(10, 12, 20, 255));

        // The floor scene draws its tiles under the same field the brush and both solvers use.
        FloorScene? floor = SceneList.All[_scene] as FloorScene;
        bool modulate = floor?.DrawGround(frame) == true;
        if (UseGpu)
        {
            _gpu.Draw(frame, modulate);
        }
        else
        {
            _view.Draw(frame, modulate);
        }

        floor?.DrawDetail(frame);
        DrawGrid(frame);
        DrawPreview(frame);
        DrawHover(frame, world);
        DrawHud(width, frame, backing, world);
        DrawCrosshair(backing);

        Raylib.EndDrawing();
    }

    public override void Dispose()
    {
        foreach (IScene scene in SceneList.All)
        {
            if (scene is IDisposable disposable)
            {
                disposable.Dispose();
            }
        }

        _gpu.Dispose();
        _view.Dispose();
        base.Dispose();
    }

    bool UseGpu => _solver == LightSolver.Gpu && _gpu.IsReady;

    void Solve()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Editor.Rasterize(_emission, _opaque);
        if (UseGpu)
        {
            _gpu.Upload(_emission, _opaque);
        }
        else
        {
            SolidAngle.Solve(_emission, _opaque, _fluence);
            _view.Upload(_fluence, _opaque, _emission);
        }

        _solved = true;
        _solveMs = watch.Elapsed.TotalMilliseconds;
    }

    string SolverName()
    {
        if (_solver == LightSolver.Cpu)
        {
            return "cpu angle";
        }

        return _gpu.IsReady ? "gpu angle" : "gpu angle failed";
    }

    FieldFrame Field() => FieldFrame.Fit(Raylib.GetScreenWidth(), Raylib.GetScreenHeight(), SceneEditor.Cells, Margin);

    PointerMetrics PointerMetricsForFrame()
    {
        if (!Context.IsBrowser)
        {
            return PointerMetrics.Identity;
        }

        GameDiagnostics diagnostics = Context.Diagnostics;
        return PointerMetrics.ForWeb(
            Raylib.GetScreenWidth(),
            Raylib.GetScreenHeight(),
            diagnostics.CssWidth,
            diagnostics.CssHeight,
            diagnostics.MouseScaleX,
            diagnostics.MouseScaleY);
    }

    static void DrawGrid(FieldFrame frame)
    {
        var line = new Color(255, 255, 255, 18);
        float cell = frame.CellSize;
        for (int i = 0; i <= frame.Cells; i += 8)
        {
            float p = i * cell;
            Raylib.DrawLineEx(
                new Vector2(frame.OriginX + p, frame.OriginY),
                new Vector2(frame.OriginX + p, frame.OriginY + frame.Size),
                1f,
                line);
            Raylib.DrawLineEx(
                new Vector2(frame.OriginX, frame.OriginY + p),
                new Vector2(frame.OriginX + frame.Size, frame.OriginY + p),
                1f,
                line);
        }

        Raylib.DrawRectangleLinesEx(
            new Rectangle(frame.OriginX, frame.OriginY, frame.Size, frame.Size),
            1f,
            new Color(70, 76, 96, 255));
    }

    void DrawPreview(FieldFrame frame)
    {
        if (!Editor.Drawing)
        {
            return;
        }

        Editor.CopyActive(_preview);
        float cell = frame.CellSize;
        foreach (SceneEditor.Ink ink in _preview)
        {
            Color color = ink.Kind switch
            {
                PaintKind.Light => new Color
                {
                    R = (byte)(255f * ink.Color.R),
                    G = (byte)(255f * ink.Color.G),
                    B = (byte)(255f * ink.Color.B),
                    A = 255,
                },
                PaintKind.Erase => new Color(20, 22, 32, 255),
                _ => new Color(36, 40, 52, 255),
            };
            Raylib.DrawRectangle(
                (int)(frame.OriginX + ink.X * cell),
                (int)(frame.OriginY + ink.Y * cell),
                Math.Max(1, (int)cell),
                Math.Max(1, (int)cell),
                color);
        }
    }

    static void DrawHover(FieldFrame frame, Vector2 world)
    {
        if (!frame.Contains(world))
        {
            return;
        }

        int x = (int)MathF.Floor(world.X);
        int y = (int)MathF.Floor(world.Y);
        float cell = frame.CellSize;
        Raylib.DrawRectangleLinesEx(
            new Rectangle(frame.OriginX + x * cell, frame.OriginY + y * cell, cell, cell),
            1f,
            new Color(255, 255, 255, 160));
    }

    void DrawHud(int screenWidth, FieldFrame frame, Vector2 backing, Vector2 world)
    {
        int x = 20;
        int y = 20;
        if (frame.OriginX > 180f)
        {
            x = 20;
        }

        string tool = _tool switch
        {
            PaintKind.Light => "light",
            PaintKind.Erase => "erase",
            _ => "wall",
        };
        var title = new Color(238, 239, 246, 255);
        var body = new Color(168, 172, 190, 255);
        var dim = new Color(110, 114, 134, 255);
        float intensity = _intensityStep / (float)IntensitySteps;
        Raylib.DrawText("Radiance", x, y, 28, title);
        Raylib.DrawText($"Tool  {tool}    radius {_radius}", x, y + 40, 18, body);
        Raylib.DrawText("1 wall   2 light   3 erase", x, y + 68, 16, dim);
        Raylib.DrawText($"- + intensity {intensity:0.0}", x, y + 90, 16, body);
        Raylib.DrawText($"PgUp PgDn   {SceneList.All[_scene].Name}", x, y + 112, 16, dim);
        Raylib.DrawText("Tab tool   Q color   [ ] size", x, y + 134, 16, dim);
        Raylib.DrawText("Z undo   C clear   F fullscreen", x, y + 156, 16, dim);
        Raylib.DrawText($"G solver   {SolverName()}", x, y + 178, 16, body);
        string cell = frame.Contains(world)
            ? $"{(int)MathF.Floor(world.X)},{(int)MathF.Floor(world.Y)}"
            : "out";
        Raylib.DrawText($"pointer {backing.X:0},{backing.Y:0}   cell {cell}", x, y + 200, 16, dim);
        if (_solved)
        {
            string timing = UseGpu ? "upload" : "solve";
            Raylib.DrawText($"{timing} {_solveMs:0.0} ms", x, y + 222, 16, dim);
        }

        // Keep the help off the field when the window is too narrow for a side column.
        _ = screenWidth;
    }

    static void DrawCrosshair(Vector2 backing)
    {
        int x = (int)MathF.Round(backing.X);
        int y = (int)MathF.Round(backing.Y);
        var mark = new Color(255, 0, 255, 255);
        Raylib.DrawRectangle(x - 1, y - 1, 3, 3, mark);
        Raylib.DrawLine(x - 7, y, x - 3, y, mark);
        Raylib.DrawLine(x + 3, y, x + 7, y, mark);
        Raylib.DrawLine(x, y - 7, x, y - 3, mark);
        Raylib.DrawLine(x, y + 3, x, y + 7, mark);
    }
}
