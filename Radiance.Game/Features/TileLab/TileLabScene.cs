using System.Numerics;
using Radiance.Features.Dungeon;
using Radiance.Features.Editing;
using Radiance.Features.Input;
using Radiance.Features.Scenes;
using Raylib_cs;

namespace Radiance.Features.TileLab;

/// <summary>
/// Paint tiles from the floor sheet. Lighting is off until the player toggles it with L.
/// </summary>
public interface ITileLabScene : IScene, ITileGround
{
    TileCatalog Catalog { get; }

    bool LightingEnabled { get; }

    void SetLighting(bool enabled);

    float Zoom { get; set; }

    float PanX { get; set; }

    float PanY { get; set; }

    int SelectedIndex { get; set; }

    const int PanelWidth = 228;

    const int CellsPerTile = 16;

    bool TryPaletteClick(Vector2 backing, int screenHeight);

    void ScrollPalette(float wheel);

    bool PlaceAt(Vector2 world);

    bool CopyAt(Vector2 world);

    void ClearPlacements();

    void DrawPalette(int screenWidth, int screenHeight);
}

public sealed class TileLabScene : ITileLabScene, IDisposable
{
    const int PaletteColumns = 5;
    const float PreviewScale = 2f;
    const int Pad = 8;
    const int Header = 36;

    readonly TileCatalog _catalog = new();
    readonly Dictionary<(int X, int Y), int> _placements = new();

    float _paletteScroll;
    int _selected;

    public string Name => "tiles";

    public TileCatalog Catalog => _catalog;

    public bool LightingEnabled { get; private set; }

    public float Zoom { get; set; } = 1f;

    public float PanX { get; set; }

    public float PanY { get; set; }

    public int SelectedIndex
    {
        get => _selected;
        set => _selected = Tiles.Length == 0 ? 0 : Math.Clamp(value, 0, Tiles.Length - 1);
    }

    TileSlice[] Tiles => _catalog.Tiles;

    public static void Install()
    {
        var scene = new TileLabScene();
        scene._catalog.Load();
        SceneList.FillTileLab(scene);
        Console.WriteLine($"tiles {scene._catalog.SheetWidth}x{scene._catalog.SheetHeight} cuts {scene.Tiles.Length}");
    }

    public void SetLighting(bool enabled) => LightingEnabled = enabled;

    public void Seed(SceneEditor editor)
    {
    }

    public bool DrawGround(FieldFrame frame)
    {
        if (!_catalog.IsReady)
        {
            return false;
        }

        float cell = frame.CellSize;
        foreach (((int x, int y), int index) in _placements)
        {
            if ((uint)index >= (uint)Tiles.Length)
            {
                continue;
            }

            TileSlice tile = Tiles[index];
            var dest = new Rectangle(
                frame.OriginX + x * ITileLabScene.CellsPerTile * cell,
                frame.OriginY + y * ITileLabScene.CellsPerTile * cell,
                ITileLabScene.CellsPerTile * cell,
                ITileLabScene.CellsPerTile * cell);
            _catalog.DrawTile(tile.SheetX, tile.SheetY, dest);
        }

        return true;
    }

    public void DrawDetail(FieldFrame frame)
    {
        if (!LightingEnabled || !_catalog.IsReady)
        {
            return;
        }

        float cell = frame.CellSize;
        foreach (((int x, int y), int index) in _placements)
        {
            if ((uint)index >= (uint)Tiles.Length)
            {
                continue;
            }

            var outline = new Rectangle(
                frame.OriginX + x * ITileLabScene.CellsPerTile * cell,
                frame.OriginY + y * ITileLabScene.CellsPerTile * cell,
                ITileLabScene.CellsPerTile * cell,
                ITileLabScene.CellsPerTile * cell);
            Raylib.DrawRectangleLinesEx(outline, 1f, new Color(255, 255, 255, 30));
        }
    }

    public bool TryPaletteClick(Vector2 backing, int screenHeight)
    {
        int screenWidth = Raylib.GetScreenWidth();
        if (backing.X < PaletteBounds(screenWidth, screenHeight).X)
        {
            return false;
        }

        Rectangle panel = PaletteBounds(screenWidth, screenHeight);
        if (!Raylib.CheckCollisionPointRec(backing, panel))
        {
            return true;
        }

        float preview = TileSheet.TileSize * PreviewScale;
        float innerX = panel.X + Pad;
        float innerY = panel.Y + Header - _paletteScroll;
        int col = (int)((backing.X - innerX) / (preview + Pad));
        int row = (int)((backing.Y - innerY) / (preview + Pad));
        if (col < 0 || row < 0 || col >= PaletteColumns)
        {
            return true;
        }

        int index = row * PaletteColumns + col;
        if ((uint)index < (uint)Tiles.Length)
        {
            SelectedIndex = index;
        }

        return true;
    }

    public void ScrollPalette(float wheel)
    {
        if (MathF.Abs(wheel) < 0.01f)
        {
            return;
        }

        _paletteScroll = Math.Max(0f, _paletteScroll - wheel * 24f);
    }

    public bool PlaceAt(Vector2 world)
    {
        if (!TryTileCoord(world, out int tx, out int ty) || Tiles.Length == 0)
        {
            return false;
        }

        _placements[(tx, ty)] = SelectedIndex;
        return true;
    }

    public bool CopyAt(Vector2 world)
    {
        if (!TryTileCoord(world, out int tx, out int ty))
        {
            return false;
        }

        if (_placements.TryGetValue((tx, ty), out int index))
        {
            SelectedIndex = index;
            return true;
        }

        return false;
    }

    public void ClearPlacements() => _placements.Clear();

    public void DrawPalette(int screenWidth, int screenHeight)
    {
        Rectangle panel = PaletteBounds(screenWidth, screenHeight);
        Raylib.DrawRectangleRec(panel, new Color(18, 20, 30, 245));
        Raylib.DrawRectangleLinesEx(panel, 1f, new Color(70, 76, 96, 255));
        Raylib.DrawText("tiles", (int)panel.X + Pad, (int)panel.Y + 10, 20, new Color(238, 239, 246, 255));
        string hint = LightingEnabled ? "L lighting on" : "L lighting off";
        Raylib.DrawText(hint, (int)panel.X + Pad, (int)panel.Y + 32, 14, new Color(110, 114, 134, 255));

        if (!_catalog.IsReady)
        {
            return;
        }

        float preview = TileSheet.TileSize * PreviewScale;
        float x0 = panel.X + Pad;
        float y0 = panel.Y + Header - _paletteScroll;
        for (int i = 0; i < Tiles.Length; i++)
        {
            int col = i % PaletteColumns;
            int row = i / PaletteColumns;
            float x = x0 + col * (preview + Pad);
            float y = y0 + row * (preview + Pad);
            if (y + preview < panel.Y + Header || y > panel.Y + panel.Height)
            {
                continue;
            }

            TileSlice tile = Tiles[i];
            var slot = new Rectangle(x, y, preview, preview);
            var fill = tile.HasAlpha ? new Color(32, 34, 46, 255) : new Color(24, 24, 28, 255);
            Raylib.DrawRectangleRec(slot, fill);
            if (tile.HasAlpha)
            {
                _catalog.DrawTile(tile.SheetX, tile.SheetY, slot);
            }

            if (i == SelectedIndex)
            {
                Raylib.DrawRectangleLinesEx(slot, 2f, new Color(255, 220, 120, 255));
            }
            else
            {
                Raylib.DrawRectangleLinesEx(slot, 1f, new Color(70, 76, 96, 255));
            }
        }
    }

    static Rectangle PaletteBounds(int screenWidth, int screenHeight) =>
        new(screenWidth - ITileLabScene.PanelWidth, 0f, ITileLabScene.PanelWidth, screenHeight);

    bool TryTileCoord(Vector2 world, out int tileX, out int tileY)
    {
        int cx = (int)MathF.Floor(world.X);
        int cy = (int)MathF.Floor(world.Y);
        if (cx < 0 || cy < 0 || cx >= SceneEditor.DefaultCells || cy >= SceneEditor.DefaultCells)
        {
            tileX = 0;
            tileY = 0;
            return false;
        }

        tileX = cx / ITileLabScene.CellsPerTile;
        tileY = cy / ITileLabScene.CellsPerTile;
        return true;
    }

    public void Dispose() => _catalog.Dispose();
}