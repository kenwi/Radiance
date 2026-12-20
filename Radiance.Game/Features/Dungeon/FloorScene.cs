using System.Numerics;
using Radiance.Features.Editing;
using Radiance.Features.Input;
using Radiance.Features.Scenes;
using Raylib_cs;

namespace Radiance.Features.Dungeon;

/// <summary>
/// A field of floor tiles only. Each pixel of a 16 by 16 tile is one lighting cell.
/// Walls, water and props stay on <see cref="DungeonScene"/>.
/// The brush, the intensity, both solvers, the metrics and the pointer light stay on the game.
/// </summary>
public sealed class FloorScene : IScene, ITileGround, IDisposable
{
    /// <summary>
    /// One source pixel is one lighting cell, and the floor tiles are 16 by 16,
    /// so one tile covers 16 cells. The light grid stays at <see cref="SceneEditor.DefaultCells"/>.
    /// </summary>
    public const int CellsPerTile = 16;

    readonly DungeonMap _map;
    Texture2D _ground;
    int _sheetWidth;
    int _sheetHeight;
    bool _groundReady;
    bool _baked;

    FloorScene(DungeonMap map)
    {
        _map = map;
    }

    public string Name => "floor";

    public static FloorScene Parse(string xml) => new(DungeonMap.Parse(xml));

    /// <summary>Call before the game is constructed. The game seeds every editor in its constructor.</summary>
    public static void Install()
    {
        FloorScene scene = Parse(DungeonScene.ReadMap());
        SceneList.FillFloor(scene);
        Console.WriteLine($"floor {SceneEditor.DefaultCells}x{SceneEditor.DefaultCells} plain tiles");
    }

    public void Seed(SceneEditor editor)
    {
    }

    public bool DrawGround(FieldFrame frame)
    {
        EnsureBaked();
        if (!_groundReady)
        {
            return false;
        }

        var source = new Rectangle(0f, 0f, _sheetWidth, _sheetHeight);
        var dest = new Rectangle(frame.OriginX, frame.OriginY, frame.Size, frame.Size);
        Raylib.DrawTexturePro(_ground, source, dest, Vector2.Zero, 0f, Color.White);
        return true;
    }

    public void DrawDetail(FieldFrame frame)
    {
    }

    public void Dispose()
    {
        if (_groundReady)
        {
            Raylib.UnloadTexture(_ground);
            _groundReady = false;
        }
    }

    void EnsureBaked()
    {
        if (_baked)
        {
            return;
        }

        if (!_map.TrySheet(_map.PrimaryFloorGid, out DungeonMap.Sheet sheet))
        {
            _baked = true;
            return;
        }

        Image image = Raylib.LoadImage($"{DungeonScene.ImageDirectory}/{sheet.Image}");
        try
        {
            if (!Raylib.IsImageValid(image))
            {
                return;
            }

            var samples = new List<FloorTile>(sheet.TileCount);
            float primaryLuma = 0f;
            bool foundPrimary = false;
            for (int local = 0; local < sheet.TileCount; local++)
            {
                int gid = sheet.FirstGid + local;
                int sx = local % sheet.Columns * sheet.TileWidth;
                int sy = local / sheet.Columns * sheet.TileHeight;
                if (!TryMeasure(image, sx, sy, sheet.TileWidth, sheet.TileHeight, gid, out FloorTile tile))
                {
                    continue;
                }

                samples.Add(tile);
                if (gid == _map.PrimaryFloorGid)
                {
                    primaryLuma = tile.MeanLuma;
                    foundPrimary = true;
                }
            }

            if (!foundPrimary)
            {
                return;
            }

            int[] fills = FloorTiles.Fills(samples.ToArray(), primaryLuma);
            if (fills.Length == 0)
            {
                return;
            }

            int cells = SceneEditor.DefaultCells;
            int tileWidth = Math.Max(1, sheet.TileWidth);
            int tileHeight = Math.Max(1, sheet.TileHeight);
            int tilesX = Math.Max(1, cells / tileWidth);
            int tilesY = Math.Max(1, cells / tileHeight);
            _sheetWidth = tilesX * tileWidth;
            _sheetHeight = tilesY * tileHeight;
            Image ground = Raylib.GenImageColor(_sheetWidth, _sheetHeight, new Color(0, 0, 0, 0));
            for (int y = 0; y < tilesY; y++)
            {
                for (int x = 0; x < tilesX; x++)
                {
                    int gid = FloorTiles.At(x, y, fills);
                    int local = gid - sheet.FirstGid;
                    int sx = local % sheet.Columns * tileWidth;
                    int sy = local / sheet.Columns * tileHeight;
                    Raylib.ImageDraw(
                        ref ground,
                        image,
                        new Rectangle(sx, sy, tileWidth, tileHeight),
                        new Rectangle(x * tileWidth, y * tileHeight, tileWidth, tileHeight),
                        Color.White);
                }
            }

            _ground = Raylib.LoadTextureFromImage(ground);
            Raylib.SetTextureFilter(_ground, TextureFilter.Point);
            Raylib.UnloadImage(ground);
            _groundReady = Raylib.IsTextureValid(_ground);
        }
        finally
        {
            if (Raylib.IsImageValid(image))
            {
                Raylib.UnloadImage(image);
            }

            _baked = true;
        }
    }

    static bool TryMeasure(Image image, int sx, int sy, int tw, int th, int gid, out FloorTile tile)
    {
        tile = default;
        if (sx < 0 || sy < 0 || sx + tw > image.Width || sy + th > image.Height || tw <= 0 || th <= 0)
        {
            return false;
        }

        int n = tw * th;
        double sum = 0;
        var luma = new float[n];
        float edgeMin = float.MaxValue;
        float edgeMax = float.MinValue;
        int index = 0;
        for (int y = 0; y < th; y++)
        {
            for (int x = 0; x < tw; x++)
            {
                Color color = Raylib.GetImageColor(image, sx + x, sy + y);
                if (color.A == 0)
                {
                    return false;
                }

                float value = (0.3f * color.R) + (0.59f * color.G) + (0.11f * color.B);
                luma[index++] = value;
                sum += value;
                if (x == 0 || y == 0 || x == tw - 1 || y == th - 1)
                {
                    edgeMin = MathF.Min(edgeMin, value);
                    edgeMax = MathF.Max(edgeMax, value);
                }
            }
        }

        float mean = (float)(sum / n);
        double variance = 0;
        for (int i = 0; i < n; i++)
        {
            float delta = luma[i] - mean;
            variance += delta * delta;
        }

        tile = new FloorTile(gid, mean, MathF.Sqrt((float)(variance / n)), edgeMin, edgeMax);
        return true;
    }
}
