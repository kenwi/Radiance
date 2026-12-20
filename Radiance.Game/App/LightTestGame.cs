using System.Numerics;
using Radiance.Features.Dungeon;
using Radiance.Features.Editing;
using Radiance.Features.Input;
using Radiance.Features.Lighting;
using Radiance.Features.Rendering;
using Radiance.Features.Scenes;
using Radiance.Features.TileLab;
using Rayforge;
using Raylib_cs;

namespace Radiance.App;

/// <summary>
/// Draw walls and lights. Each light contributes the angle of its cell, and a wall
/// on the way blocks it. Lights do not block. Page Up and Page Down switch scenes.
/// The brush intensity is chosen before the stroke and stored in the cell both solvers read.
/// M hangs a light on the pointer. Solve time and frame time stay on the HUD for every scene.
/// The dungeon scene draws Dungeon1 under that same field. The floor scene draws only floor tiles.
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

    readonly SceneEditor[] _editors = SceneList.CreateEditors(FieldFrame.HalfCells(1280, 720, Margin));
    readonly GpuRayMarch _gpu = new();
    readonly FieldView _view = new();
    readonly List<SceneEditor.Ink> _preview = [];

    Rgb[] _emission = [];
    byte[] _opaque = [];
    Rgb[] _lightEmission = [];
    byte[] _lightOpaque = [];
    Rgb[] _fluence = [];
    LightSolver _solver = LightSolver.Gpu;
    int _scene;
    int _palette;
    int _intensityStep = IntensitySteps;
    PaintKind _tool = PaintKind.Wall;
    int _radius;
    double _solveMs;
    double _frameMs;
    bool _pointerLight;
    bool _gpuPending;

    SceneEditor Editor => _editors[_scene];

    protected override void OnInitialize()
    {
        SyncStressGrid();
        _gpu.Load(Context.IsBrowser);
        Solve(new Vector2(-1f, -1f));
        Context.Log.Info(
            $"Radiance ready (browser={Context.IsBrowser}, cells={Editor.Cells}, " +
            $"stress={_editors[SceneList.Stress].Cells}, solver={SolverName()}, gpu={_gpu.IsReady} {_gpu.Failure})");
    }

    public override void Update(float deltaTime)
    {
        SyncStressGrid();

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

        if (Raylib.IsKeyPressed(KeyboardKey.M))
        {
            _pointerLight = !_pointerLight;
            Editor.Touch();
        }

        if (Raylib.IsKeyPressed(KeyboardKey.Z))
        {
            Editor.Undo();
        }

        if (Raylib.IsKeyPressed(KeyboardKey.C))
        {
            Editor.Clear();
            if (SceneList.All[_scene] is ITileLabScene tileLab)
            {
                tileLab.ClearPlacements();
            }

            SceneList.All[_scene].Seed(Editor);
        }

        ITileLabScene? activeTileLab = SceneList.All[_scene] as ITileLabScene;
        if (Raylib.IsKeyPressed(KeyboardKey.L) && activeTileLab != null)
        {
            activeTileLab.SetLighting(!activeTileLab.LightingEnabled);
            Editor.Touch();
        }

        bool shift = Raylib.IsKeyDown(KeyboardKey.LeftShift) || Raylib.IsKeyDown(KeyboardKey.RightShift);
        if (activeTileLab != null && shift && Raylib.IsKeyPressed(KeyboardKey.Up))
        {
            activeTileLab.Zoom = Math.Min(8f, activeTileLab.Zoom * 2f);
        }

        if (activeTileLab != null && shift && Raylib.IsKeyPressed(KeyboardKey.Down))
        {
            activeTileLab.Zoom = Math.Max(1f, activeTileLab.Zoom * 0.5f);
        }

        if (Raylib.IsKeyPressed(KeyboardKey.G))
        {
            _solver = _solver == LightSolver.Gpu ? LightSolver.Cpu : LightSolver.Gpu;
            Editor.Touch();
        }

        if (Raylib.IsKeyPressed(KeyboardKey.R))
        {
            bool control = Raylib.IsKeyDown(KeyboardKey.LeftControl) || Raylib.IsKeyDown(KeyboardKey.RightControl);
            if (control)
            {
                int half = FieldFrame.HalfCells(Raylib.GetScreenWidth(), Raylib.GetScreenHeight(), Margin);
                LightResolution.Set(half);
            }
            else
            {
                bool reverse = Raylib.IsKeyDown(KeyboardKey.LeftShift) || Raylib.IsKeyDown(KeyboardKey.RightShift);
                LightResolution.Cycle(reverse ? -1 : 1);
            }

            Editor.Touch();
        }

        SceneEditor editor = Editor;
        editor.Tool = _tool;
        editor.Radius = _radius;
        editor.LightColor = Palette[_palette];
        editor.Intensity = _intensityStep / (float)IntensitySteps;

        PointerMetrics metrics = PointerMetricsForFrame();
        Vector2 backing = metrics.ToBacking(Raylib.GetMousePosition());
        int screenHeight = Raylib.GetScreenHeight();
        FieldFrame frame = Field();
        Vector2 world = frame.ToWorld(backing);
        bool inside = frame.Contains(world);

        bool leftDown = Raylib.IsMouseButtonDown(MouseButton.Left);
        bool rightDown = Raylib.IsMouseButtonDown(MouseButton.Right);
        bool leftPressed = Raylib.IsMouseButtonPressed(MouseButton.Left);
        bool rightPressed = Raylib.IsMouseButtonPressed(MouseButton.Right);

        if (activeTileLab != null)
        {
            activeTileLab.ScrollPalette(Raylib.GetMouseWheelMove());
            int screenWidth = Raylib.GetScreenWidth();
            bool onPalette = backing.X >= screenWidth - ITileLabScene.PanelWidth;
            if (leftPressed && onPalette)
            {
                activeTileLab.TryPaletteClick(backing, screenHeight);
            }
            else if (rightPressed && inside && !onPalette)
            {
                activeTileLab.CopyAt(world);
            }
            else if (leftPressed && inside && !onPalette)
            {
                if (activeTileLab.PlaceAt(world))
                {
                    Editor.Touch();
                }
            }
        }
        else
        {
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
        }

        bool wantsLighting = activeTileLab == null || activeTileLab.LightingEnabled;
        if (wantsLighting && (editor.Dirty || _pointerLight))
        {
            Solve(world);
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
        Editor.ResetToSeed();
        SceneList.All[_scene].Seed(Editor);
        Editor.Touch();
        Context.Log.Info($"scene {SceneList.All[_scene].Name} {Editor.Cells}");
    }

    public override void Draw()
    {
        _frameMs = Raylib.GetFrameTime() * 1000.0;
        int width = Raylib.GetScreenWidth();
        FieldFrame frame = Field();
        PointerMetrics metrics = PointerMetricsForFrame();
        Vector2 backing = metrics.ToBacking(Raylib.GetMousePosition());
        Vector2 world = frame.ToWorld(backing);

        Raylib.BeginDrawing();
        Raylib.ClearBackground(new Color(10, 12, 20, 255));

        // Dungeon and floor draw their tiles under the same field the brush and both solvers use.
        ITileLabScene? tileLab = SceneList.All[_scene] as ITileLabScene;
        ITileGround? ground = tileLab ?? SceneList.All[_scene] as ITileGround;
        bool unlitTiles = tileLab != null && !tileLab.LightingEnabled;
        bool modulate = ground?.DrawGround(frame) == true && !unlitTiles;

        if (!unlitTiles)
        {
            if (UseGpu)
            {
                if (_gpuPending)
                {
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    _gpu.Render();
                    _solveMs = watch.Elapsed.TotalMilliseconds;
                    _gpuPending = false;
                }

                _gpu.Blit(frame, modulate);
            }
            else
            {
                _view.Draw(frame, modulate);
            }
        }

        ground?.DrawDetail(frame);
        tileLab?.DrawPalette(width, Raylib.GetScreenHeight());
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

    void SyncStressGrid()
    {
        int screenWidth = Raylib.GetScreenWidth();
        int screenHeight = Raylib.GetScreenHeight();
        if (screenWidth <= 0 || screenHeight <= 0)
        {
            return;
        }

        int cells = FieldFrame.HalfCells(screenWidth, screenHeight, Margin);
        if (cells > GpuRayMarch.MaxCells)
        {
            cells = GpuRayMarch.MaxCells;
        }

        _editors[SceneList.Stress].Resize(cells);
    }

    void Solve(Vector2 world)
    {
        int gameCells = Editor.Cells;
        EnsureGame(gameCells);
        Editor.Rasterize(_emission, _opaque);
        if (_pointerLight)
        {
            float scale = Math.Clamp(Editor.Intensity, 0f, 1f);
            PointerLight.Apply(
                _emission,
                _opaque,
                gameCells,
                (int)MathF.Floor(world.X),
                (int)MathF.Floor(world.Y),
                Editor.LightColor * scale);
        }

        int lightCells = LightResolution.Cells;
        EnsureLight(lightCells);
        LightResolution.Resample(_emission, _opaque, gameCells, _lightEmission, _lightOpaque, lightCells);
        if (UseGpu)
        {
            _gpu.Upload(_lightEmission, _lightOpaque);
            _gpuPending = true;
        }
        else
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            SolidAngle.Solve(_lightEmission, _lightOpaque, _fluence);
            _solveMs = watch.Elapsed.TotalMilliseconds;
            _view.Upload(_fluence, _lightOpaque, _lightEmission);
            _gpuPending = false;
        }
    }

    void EnsureGame(int cells)
    {
        int count = cells * cells;
        if (_emission.Length == count)
        {
            return;
        }

        _emission = new Rgb[count];
        _opaque = new byte[count];
    }

    void EnsureLight(int cells)
    {
        int count = cells * cells;
        if (_fluence.Length == count)
        {
            return;
        }

        _lightEmission = new Rgb[count];
        _lightOpaque = new byte[count];
        _fluence = new Rgb[count];
    }

    string SolverName()
    {
        if (_solver == LightSolver.Cpu)
        {
            return "cpu angle";
        }

        return _gpu.IsReady ? "gpu angle" : "gpu angle failed";
    }

    FieldFrame Field()
    {
        int width = Raylib.GetScreenWidth();
        int height = Raylib.GetScreenHeight();
        if (SceneList.All[_scene] is ITileLabScene lab)
        {
            return FieldFrame.Fit(
                width,
                height,
                Editor.Cells,
                Margin,
                ITileLabScene.PanelWidth,
                lab.Zoom,
                lab.PanX,
                lab.PanY);
        }

        return FieldFrame.Fit(width, height, Editor.Cells, Margin);
    }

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
        int step = frame.Cells > 128 ? 16 : 8;
        for (int i = 0; i <= frame.Cells; i += step)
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
        string pointer = _pointerLight ? "on" : "off";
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
        Raylib.DrawText($"M pointer light  {pointer}", x, y + 222, 16, body);
        Raylib.DrawText($"solve {_solveMs:0.00} ms", x, y + 248, 18, body);
        Raylib.DrawText($"frame {_frameMs:0.00} ms", x, y + 272, 18, body);
        if (SceneList.All[_scene] is ITileLabScene lab)
        {
            string lit = lab.LightingEnabled ? "on" : "off";
            Raylib.DrawText($"L lighting {lit}   Shift+Up Down zoom {lab.Zoom:0}   right-click copy", x, y + 296, 16, dim);
        }
        else
        {
            Raylib.DrawText($"R light {LightResolution.Cells}   Shift+R back   Ctrl+R half   {Editor.Cells} texture", x, y + 296, 16, dim);
        }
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
