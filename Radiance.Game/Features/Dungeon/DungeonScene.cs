using System.Numerics;
using Radiance.Features.Editing;
using Radiance.Features.Input;
using Radiance.Features.Lighting;
using Radiance.Features.Scenes;
using Raylib_cs;

namespace Radiance.Features.Dungeon;

/// <summary>
/// Ground drawn under the lighting field. The brush, the intensity and both solvers stay on the game.
/// </summary>
public interface ITileGround
{
    bool DrawGround(FieldFrame frame);

    void DrawDetail(FieldFrame frame);
}

/// <summary>
/// Dungeon1. Its strokes are the dungeon walls and one light per torch.
/// Walls, water, props and the floor variation stay on this scene.
/// The brush, the intensity and the solver stay on the game and apply to this editor
/// the same way they apply to the light test.
/// </summary>
public sealed class DungeonScene : IScene, ITileGround, IDisposable
{
    public const string ImageDirectory = "assets/free-2d-top-down-pixel-dungeon-asset-pack/Tiled_files";

    public const string WebPath = ImageDirectory + "/Dungeon1.tmx";

    static readonly Rgb Torch = new(1f, 0.72f, 0.35f);

    readonly DungeonMap _map;
    Texture2D _ground;
    Texture2D _detail;
    int _sheetWidth;
    int _sheetHeight;
    bool _groundReady;
    bool _detailReady;
    bool _baked;

    DungeonScene(DungeonMap map)
    {
        _map = map;
    }

    public DungeonMap Map => _map;

    public string Name => "dungeon";

    public static DungeonScene Parse(string xml) => new(DungeonMap.Parse(xml));

    /// <summary>Call before the game is constructed. The game seeds every editor in its constructor.</summary>
    public static void Install()
    {
        DungeonScene scene = Parse(ReadMap());
        SceneList.FillDungeon(scene);
        Console.WriteLine(
            $"dungeon {scene.Map.Width}x{scene.Map.Height} walls {scene.Map.WallCount} lights {scene.Map.LightCount}");
    }

    public static string ReadMap()
    {
        const string name = "Radiance.Dungeon1.tmx";
        using Stream? stream = typeof(DungeonScene).Assembly.GetManifestResourceStream(name);
        if (stream == null)
        {
            throw new InvalidOperationException($"Embedded map {name} is missing.");
        }

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public static string? FindTmx()
    {
        string besideApp = Path.Combine(
            AppContext.BaseDirectory,
            "assets",
            "free-2d-top-down-pixel-dungeon-asset-pack",
            "Tiled_files",
            "Dungeon1.tmx");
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
                "Dungeon1.tmx");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    public void Seed(SceneEditor editor)
    {
        var walls = new List<(int X, int Y, PaintKind Kind, Rgb Color)>(_map.WallCount);
        for (int y = 0; y < _map.Height; y++)
        {
            for (int x = 0; x < _map.Width; x++)
            {
                if (_map.IsSolid(x, y))
                {
                    walls.Add((_map.GridX(x), _map.GridY(y), PaintKind.Wall, default));
                }
            }
        }

        var lights = new List<(int X, int Y, PaintKind Kind, Rgb Color)>(_map.LightCount);
        foreach ((int x, int y) in _map.Lights)
        {
            lights.Add((_map.GridX(x), _map.GridY(y), PaintKind.Light, Torch));
        }

        LightResolution.Thicken(walls, editor.Cells, LightResolution.Scale);
        editor.SetBase(walls, lights);
    }

    public bool DrawGround(FieldFrame frame)
    {
        EnsureBaked();
        if (!_groundReady)
        {
            return false;
        }

        DrawSheet(_ground, frame);
        return true;
    }

    public void DrawDetail(FieldFrame frame)
    {
        if (!_detailReady)
        {
            return;
        }

        DrawSheet(_detail, frame);
    }

    public void Dispose()
    {
        if (_groundReady)
        {
            Raylib.UnloadTexture(_ground);
            _groundReady = false;
        }

        if (_detailReady)
        {
            Raylib.UnloadTexture(_detail);
            _detailReady = false;
        }
    }

    void DrawSheet(Texture2D texture, FieldFrame frame)
    {
        float cell = frame.CellSize;
        var source = new Rectangle(0f, 0f, _sheetWidth, _sheetHeight);
        var dest = new Rectangle(
            frame.OriginX + _map.OffsetX * cell,
            frame.OriginY + _map.OffsetY * cell,
            _map.Width * cell,
            _map.Height * cell);
        Raylib.DrawTexturePro(texture, source, dest, Vector2.Zero, 0f, Color.White);
    }

    void EnsureBaked()
    {
        if (_baked)
        {
            return;
        }

        var sheets = new Dictionary<string, Image>(StringComparer.Ordinal);
        try
        {
            int[] cycle = BuildCycle(sheets);
            int tile = _map.Ground.Count > 0 ? _map.Ground[0].TileWidth : 16;
            _sheetWidth = _map.Width * tile;
            _sheetHeight = _map.Height * tile;
            Image ground = Raylib.GenImageColor(_sheetWidth, _sheetHeight, new Color(0, 0, 0, 0));
            Image detail = Raylib.GenImageColor(_sheetWidth, _sheetHeight, new Color(0, 0, 0, 0));
            Blit(_map.Ground, ref ground, cycle, sheets);
            Blit(_map.Detail, ref detail, cycle, sheets);
            _ground = Raylib.LoadTextureFromImage(ground);
            _detail = Raylib.LoadTextureFromImage(detail);
            Raylib.SetTextureFilter(_ground, TextureFilter.Point);
            Raylib.SetTextureFilter(_detail, TextureFilter.Point);
            Raylib.UnloadImage(ground);
            Raylib.UnloadImage(detail);
            _groundReady = Raylib.IsTextureValid(_ground);
            _detailReady = Raylib.IsTextureValid(_detail);
        }
        finally
        {
            foreach (Image image in sheets.Values)
            {
                if (Raylib.IsImageValid(image))
                {
                    Raylib.UnloadImage(image);
                }
            }

            _baked = true;
        }
    }

    int[] BuildCycle(Dictionary<string, Image> sheets)
    {
        var samples = new List<TileSample>(_map.FloorGidCounts.Count);
        foreach (KeyValuePair<int, int> pair in _map.FloorGidCounts)
        {
            if (!_map.TryTileSource(pair.Key, out string image, out int sx, out int sy, out int tw, out int th))
            {
                continue;
            }

            Image pixels = Sheet(sheets, image);
            if (!Raylib.IsImageValid(pixels) || !TrySample(pixels, sx, sy, tw, th, pair.Key, pair.Value, out TileSample sample))
            {
                continue;
            }

            samples.Add(sample);
        }

        return FloorVariation.Cycle(samples.ToArray());
    }

    void Blit(IReadOnlyList<DungeonMap.Stamp> stamps, ref Image dest, int[] cycle, Dictionary<string, Image> sheets)
    {
        foreach (DungeonMap.Stamp stamp in stamps)
        {
            int gid = FloorVariation.ForLayer(stamp.Layer, stamp.X, stamp.Y, stamp.Gid, _map.PrimaryFloorGid, cycle);
            bool flipH = stamp.FlipH;
            bool flipV = stamp.FlipV;
            bool flipD = stamp.FlipD;
            string image = stamp.Image;
            int sx = stamp.SourceX;
            int sy = stamp.SourceY;
            int tw = stamp.TileWidth;
            int th = stamp.TileHeight;
            if (gid != stamp.Gid
                && _map.TryTileSource(gid, out string altImage, out int altX, out int altY, out int altW, out int altH))
            {
                image = altImage;
                sx = altX;
                sy = altY;
                tw = altW;
                th = altH;
                flipH = false;
                flipV = false;
                flipD = false;
            }

            Image sheet = Sheet(sheets, image);
            if (!Raylib.IsImageValid(sheet) || sheet.Width <= 0 || sheet.Height <= 0)
            {
                continue;
            }

            if (sx < 0 || sy < 0 || sx + tw > sheet.Width || sy + th > sheet.Height)
            {
                continue;
            }

            int dx = stamp.X * tw;
            int dy = stamp.Y * th;
            if (!flipH && !flipV && !flipD)
            {
                Raylib.ImageDraw(
                    ref dest,
                    sheet,
                    new Rectangle(sx, sy, tw, th),
                    new Rectangle(dx, dy, tw, th),
                    Color.White);
                continue;
            }

            for (int y = 0; y < th; y++)
            {
                for (int x = 0; x < tw; x++)
                {
                    (int u, int v) = TileFlip.Source(x, y, tw, flipH, flipV, flipD);
                    if ((uint)u >= (uint)tw || (uint)v >= (uint)th)
                    {
                        continue;
                    }

                    Color color = Raylib.GetImageColor(sheet, sx + u, sy + v);
                    if (color.A == 0)
                    {
                        continue;
                    }

                    Raylib.ImageDrawPixel(ref dest, dx + x, dy + y, color);
                }
            }
        }
    }

    static Image Sheet(Dictionary<string, Image> sheets, string file)
    {
        if (sheets.TryGetValue(file, out Image image))
        {
            return image;
        }

        image = Raylib.LoadImage($"{ImageDirectory}/{file}");
        sheets[file] = image;
        return image;
    }

    static bool TrySample(Image image, int sx, int sy, int tw, int th, int gid, int count, out TileSample sample)
    {
        sample = default;
        if (sx < 0 || sy < 0 || sx + tw > image.Width || sy + th > image.Height || tw <= 0 || th <= 0)
        {
            return false;
        }

        int n = tw * th;
        double sum = 0;
        var luma = new float[n];
        int index = 0;
        for (int y = 0; y < th; y++)
        {
            for (int x = 0; x < tw; x++)
            {
                Color color = Raylib.GetImageColor(image, sx + x, sy + y);
                float value = (0.3f * color.R) + (0.59f * color.G) + (0.11f * color.B);
                luma[index++] = value;
                sum += value;
            }
        }

        float mean = (float)(sum / n);
        double variance = 0;
        for (int i = 0; i < n; i++)
        {
            float delta = luma[i] - mean;
            variance += delta * delta;
        }

        sample = new TileSample(gid, count, mean, MathF.Sqrt((float)(variance / n)));
        return true;
    }
}
