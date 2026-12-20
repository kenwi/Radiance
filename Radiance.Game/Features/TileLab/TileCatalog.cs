using Radiance.Features.Dungeon;
using Raylib_cs;

namespace Radiance.Features.TileLab;

/// <summary>
/// The walls and floor sheet opened at startup and cut into 16 by 16 tiles.
/// </summary>
public sealed class TileCatalog : IDisposable
{
    Texture2D _texture;
    bool _ready;

    public int SheetWidth { get; private set; }

    public int SheetHeight { get; private set; }

    public TileSlice[] Tiles { get; private set; } = [];

    public bool IsReady => _ready;

    public void Load()
    {
        if (_ready)
        {
            return;
        }

        Image image = LoadImage();
        try
        {
            if (!Raylib.IsImageValid(image))
            {
                return;
            }

            SheetWidth = image.Width;
            SheetHeight = image.Height;
            Tiles = BuildCatalog(image);

            _texture = Raylib.LoadTextureFromImage(image);
            Raylib.SetTextureFilter(_texture, TextureFilter.Point);
            _ready = Raylib.IsTextureValid(_texture);
        }
        finally
        {
            if (Raylib.IsImageValid(image))
            {
                Raylib.UnloadImage(image);
            }
        }
    }

    public void DrawTile(int sheetX, int sheetY, Rectangle dest)
    {
        if (!_ready)
        {
            return;
        }

        var source = new Rectangle(sheetX, sheetY, TileSheet.TileSize, TileSheet.TileSize);
        Raylib.DrawTexturePro(_texture, source, dest, System.Numerics.Vector2.Zero, 0f, Color.White);
    }

    public void DrawTile(int sheetX, int sheetY, float x, float y, float scale)
    {
        float size = TileSheet.TileSize * scale;
        DrawTile(sheetX, sheetY, new Rectangle(x, y, size, size));
    }

    static TileSlice[] BuildCatalog(Image image)
    {
        int columns = TileSheet.Columns(image.Width);
        int rows = TileSheet.Rows(image.Height);
        var tiles = new TileSlice[columns * rows];
        int index = 0;
        for (int row = 0; row < rows; row++)
        {
            for (int col = 0; col < columns; col++)
            {
                int sx = col * TileSheet.TileSize;
                int sy = row * TileSheet.TileSize;
                bool visible = false;
                for (int y = 0; y < TileSheet.TileSize && !visible; y++)
                {
                    for (int x = 0; x < TileSheet.TileSize; x++)
                    {
                        if (Raylib.GetImageColor(image, sx + x, sy + y).A > 8)
                        {
                            visible = true;
                            break;
                        }
                    }
                }

                tiles[index++] = new TileSlice(index - 1, sx, sy, visible);
            }
        }

        return tiles;
    }

    public void Dispose()
    {
        if (_ready)
        {
            Raylib.UnloadTexture(_texture);
            _ready = false;
        }
    }

    static Image LoadImage()
    {
        string relative = $"{DungeonScene.ImageDirectory}/{TileSheet.FileName}";
        Image image = Raylib.LoadImage(relative);
        if (Raylib.IsImageValid(image))
        {
            return image;
        }

        string? found = FindImage();
        if (found == null)
        {
            return image;
        }

        return Raylib.LoadImage(found);
    }

    static string? FindImage()
    {
        string besideApp = Path.Combine(
            AppContext.BaseDirectory,
            "assets",
            "free-2d-top-down-pixel-dungeon-asset-pack",
            "Tiled_files",
            TileSheet.FileName);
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
                TileSheet.FileName);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }
}