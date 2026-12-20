using System.Numerics;
using Radiance.Features.Editing;
using Radiance.Features.Input;
using Radiance.Features.Lighting;
using Radiance.Features.Scenes;
using Raylib_cs;

namespace Radiance.Features.Dungeon;

/// <summary>
/// A field of floor tiles only. Each pixel of a 16 by 16 tile is one lighting cell.
/// After the tiles are placed, pixels darker than the plain floor become walls.
/// Water and props stay on <see cref="DungeonScene"/>.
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
    Layout? _layout;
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
        Layout? layout = LayoutOf();
        if (layout == null)
        {
            return;
        }

        var walls = new List<(int X, int Y)>();
        FloorTiles.CollectWalls(
            editor.Cells,
            layout.TileWidth,
            layout.TileHeight,
            layout.Fills,
            layout.Luma,
            layout.PrimaryLuma,
            walls,
            LightResolution.Scale);
        if (walls.Count == 0)
        {
            return;
        }

        var stroke = new List<(int X, int Y, PaintKind Kind, Rgb Color)>(walls.Count);
        foreach ((int x, int y) in walls)
        {
            stroke.Add((x, y, PaintKind.Wall, default));
        }

        editor.SetBase(stroke);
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

        Layout? layout = LayoutOf();
        if (layout == null)
        {
            _baked = true;
            return;
        }

        Image image = LoadSheet(layout.ImageFile);
        try
        {
            if (!Raylib.IsImageValid(image))
            {
                return;
            }

            int[] fills = layout.Fills;
            int tileWidth = layout.TileWidth;
            int tileHeight = layout.TileHeight;
            int cells = SceneEditor.DefaultCells;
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
                    int local = gid - layout.FirstGid;
                    int sx = local % layout.Columns * tileWidth;
                    int sy = local / layout.Columns * tileHeight;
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

    Layout? LayoutOf()
    {
        if (_layout != null)
        {
            return _layout;
        }

        if (!_map.TrySheet(_map.PrimaryFloorGid, out DungeonMap.Sheet sheet))
        {
            return null;
        }

        Image image = LoadSheet(sheet.Image);
        try
        {
            if (!Raylib.IsImageValid(image))
            {
                return null;
            }

            var samples = new List<FloorTile>(sheet.TileCount);
            var luma = new Dictionary<int, float[]>();
            float primaryLuma = 0f;
            bool foundPrimary = false;
            for (int local = 0; local < sheet.TileCount; local++)
            {
                int gid = sheet.FirstGid + local;
                int sx = local % sheet.Columns * sheet.TileWidth;
                int sy = local / sheet.Columns * sheet.TileHeight;
                if (!TryMeasure(image, sx, sy, sheet.TileWidth, sheet.TileHeight, gid, out FloorTile tile, out float[] pixels))
                {
                    continue;
                }

                samples.Add(tile);
                luma[gid] = pixels;
                if (gid == _map.PrimaryFloorGid)
                {
                    primaryLuma = tile.MeanLuma;
                    foundPrimary = true;
                }
            }

            if (!foundPrimary)
            {
                return null;
            }

            int[] fills = FloorTiles.Fills(samples.ToArray(), primaryLuma);
            if (fills.Length == 0)
            {
                return null;
            }

            _layout = new Layout(
                sheet.Image,
                sheet.FirstGid,
                sheet.Columns,
                Math.Max(1, sheet.TileWidth),
                Math.Max(1, sheet.TileHeight),
                primaryLuma,
                fills,
                luma);
            return _layout;
        }
        finally
        {
            if (Raylib.IsImageValid(image))
            {
                Raylib.UnloadImage(image);
            }
        }
    }

    static Image LoadSheet(string file)
    {
        Image image = Raylib.LoadImage($"{DungeonScene.ImageDirectory}/{file}");
        if (Raylib.IsImageValid(image))
        {
            return image;
        }

        string? found = FindImage(file);
        if (found == null)
        {
            return image;
        }

        return Raylib.LoadImage(found);
    }

    static string? FindImage(string file)
    {
        string besideApp = Path.Combine(
            AppContext.BaseDirectory,
            "assets",
            "free-2d-top-down-pixel-dungeon-asset-pack",
            "Tiled_files",
            file);
        if (File.Exists(besideApp))
        {
            return besideApp;
        }

        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            string candidate = Path.Combine(
                dir.FullName,
                "Assets",
                "free-2d-top-down-pixel-dungeon-asset-pack",
                "Tiled_files",
                file);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    static bool TryMeasure(Image image, int sx, int sy, int tw, int th, int gid, out FloorTile tile, out float[] luma)
    {
        tile = default;
        luma = [];
        if (sx < 0 || sy < 0 || sx + tw > image.Width || sy + th > image.Height || tw <= 0 || th <= 0)
        {
            return false;
        }

        int n = tw * th;
        double sum = 0;
        luma = new float[n];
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

    sealed class Layout(
        string imageFile,
        int firstGid,
        int columns,
        int tileWidth,
        int tileHeight,
        float primaryLuma,
        int[] fills,
        Dictionary<int, float[]> luma)
    {
        public string ImageFile { get; } = imageFile;

        public int FirstGid { get; } = firstGid;

        public int Columns { get; } = columns;

        public int TileWidth { get; } = tileWidth;

        public int TileHeight { get; } = tileHeight;

        public float PrimaryLuma { get; } = primaryLuma;

        public int[] Fills { get; } = fills;

        public Dictionary<int, float[]> Luma { get; } = luma;
    }
}
