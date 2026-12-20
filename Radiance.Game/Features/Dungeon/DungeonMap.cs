using System.Globalization;
using System.Text.RegularExpressions;
using Radiance.Features.Editing;

namespace Radiance.Features.Dungeon;

/// <summary>
/// Dungeon1 from the tiled map. One cell is one map tile. Walls and the underwater
/// wall layer are solid. Floor, water and the darker floor overlays are the ground.
/// </summary>
public sealed class DungeonMap
{
    public const int SolverCells = SceneEditor.DefaultCells;

    readonly HashSet<(int X, int Y)> _solid;
    readonly HashSet<(int X, int Y)> _ground;
    readonly List<Tileset> _tilesets;

    DungeonMap(
        int originX,
        int originY,
        int width,
        int height,
        HashSet<(int X, int Y)> solid,
        HashSet<(int X, int Y)> ground,
        Dictionary<(int X, int Y), int> floorGids,
        IReadOnlyList<(int X, int Y)> lights,
        IReadOnlyList<Stamp> groundStamps,
        IReadOnlyList<Stamp> detailStamps,
        IReadOnlyDictionary<int, int> floorCounts,
        List<Tileset> tilesets)
    {
        OriginX = originX;
        OriginY = originY;
        Width = width;
        Height = height;
        _solid = solid;
        _ground = ground;
        FloorGids = floorGids;
        Lights = lights;
        Ground = groundStamps;
        Detail = detailStamps;
        FloorGidCounts = floorCounts;
        _tilesets = tilesets;
        PrimaryFloorGid = floorCounts.Count == 0
            ? 0
            : floorCounts.MaxBy(pair => pair.Value).Key;
    }

    public int OriginX { get; }

    public int OriginY { get; }

    public int Width { get; }

    public int Height { get; }

    /// <summary>Column where local cell 0 sits in the 64-cell lighting grid.</summary>
    public int OffsetX => (SolverCells - Width) / 2;

    /// <summary>Row where local cell 0 sits in the 64-cell lighting grid.</summary>
    public int OffsetY => (SolverCells - Height) / 2;

    public int WallCount => _solid.Count;

    public int LightCount => Lights.Count;

    public int PrimaryFloorGid { get; }

    public IReadOnlyDictionary<int, int> FloorGidCounts { get; }

    public IReadOnlyDictionary<(int X, int Y), int> FloorGids { get; }

    public IReadOnlyList<(int X, int Y)> Lights { get; }

    public IReadOnlyList<Stamp> Ground { get; }

    public IReadOnlyList<Stamp> Detail { get; }

    public bool IsSolid(int x, int y) => _solid.Contains((x, y));

    /// <summary>A ground tile with no wall on it. Light can cross these cells.</summary>
    public bool HasOpenFloor(int x, int y) => _ground.Contains((x, y)) && !_solid.Contains((x, y));

    public int FloorGid(int x, int y) => FloorGids.TryGetValue((x, y), out int gid) ? gid : 0;

    public int GridX(int localX) => OffsetX + localX;

    public int GridY(int localY) => OffsetY + localY;

    public bool TryTileSource(int gid, out string image, out int sourceX, out int sourceY, out int tileWidth, out int tileHeight)
    {
        image = "";
        sourceX = 0;
        sourceY = 0;
        tileWidth = 0;
        tileHeight = 0;
        Tileset? tileset = null;
        foreach (Tileset candidate in _tilesets)
        {
            if (candidate.FirstGid <= gid)
            {
                tileset = candidate;
            }
        }

        if (tileset == null)
        {
            return false;
        }

        int local = gid - tileset.FirstGid;
        if (local < 0)
        {
            return false;
        }

        image = tileset.Image;
        tileWidth = tileset.TileWidth;
        tileHeight = tileset.TileHeight;
        sourceX = local % tileset.Columns * tileset.TileWidth;
        sourceY = local / tileset.Columns * tileset.TileHeight;
        return true;
    }

    /// <summary>The tileset image that owns <paramref name="gid"/>.</summary>
    public bool TrySheet(int gid, out Sheet sheet)
    {
        sheet = default;
        Tileset? tileset = null;
        foreach (Tileset candidate in _tilesets)
        {
            if (candidate.FirstGid <= gid)
            {
                tileset = candidate;
            }
        }

        if (tileset == null)
        {
            return false;
        }

        int local = gid - tileset.FirstGid;
        if (local < 0 || local >= tileset.TileCount)
        {
            return false;
        }

        sheet = new Sheet(
            tileset.Image,
            tileset.FirstGid,
            tileset.TileCount,
            tileset.Columns,
            tileset.TileWidth,
            tileset.TileHeight);
        return true;
    }

    public static DungeonMap Parse(string xml)
    {
        ArgumentException.ThrowIfNullOrEmpty(xml);
        List<Tileset> tilesets = ParseTilesets(xml);
        List<RawLayer> layers = ParseLayers(xml);
        if (layers.Count == 0)
        {
            throw new InvalidDataException("Dungeon1 has no tile layers.");
        }

        int minX = int.MaxValue;
        int minY = int.MaxValue;
        int maxX = int.MinValue;
        int maxY = int.MinValue;
        bool any = false;
        foreach (RawLayer layer in layers)
        {
            if (RoleOf(layer.Name) == LayerRole.Skip && !IsSolidName(layer.Name))
            {
                continue;
            }

            foreach ((int x, int y) in layer.Cells.Keys)
            {
                any = true;
                minX = Math.Min(minX, x);
                minY = Math.Min(minY, y);
                maxX = Math.Max(maxX, x);
                maxY = Math.Max(maxY, y);
            }
        }

        if (!any)
        {
            throw new InvalidDataException("Dungeon1 has no floor or wall tiles.");
        }

        int width = maxX - minX + 1;
        int height = maxY - minY + 1;
        if (width > SolverCells || height > SolverCells)
        {
            throw new InvalidDataException(
                $"Dungeon1 is {width}x{height}, which does not fit the {SolverCells} lighting grid.");
        }

        var solid = new HashSet<(int X, int Y)>();
        var ground = new HashSet<(int X, int Y)>();
        var floorGids = new Dictionary<(int X, int Y), int>();
        var floorCounts = new Dictionary<int, int>();
        var groundStamps = new List<Stamp>();
        var detailStamps = new List<Stamp>();
        var lightWorld = new HashSet<(int X, int Y)>();

        foreach (RawLayer layer in layers)
        {
            LayerRole role = RoleOf(layer.Name);
            bool solidLayer = IsSolidName(layer.Name);
            foreach (KeyValuePair<(int X, int Y), RawTile> cell in layer.Cells)
            {
                int localX = cell.Key.X - minX;
                int localY = cell.Key.Y - minY;
                if (solidLayer)
                {
                    solid.Add((localX, localY));
                }

                if (role == LayerRole.Ground && layer.Name != "walls_under_water")
                {
                    ground.Add((localX, localY));
                }

                if (layer.Name == "Floor")
                {
                    floorGids[(localX, localY)] = cell.Value.Gid;
                    floorCounts[cell.Value.Gid] = floorCounts.GetValueOrDefault(cell.Value.Gid) + 1;
                }

                if (layer.Name == "Lights")
                {
                    lightWorld.Add(cell.Key);
                }

                if (role == LayerRole.Skip || !TrySource(tilesets, cell.Value.Gid, out string image, out int sx, out int sy, out int tw, out int th))
                {
                    continue;
                }

                var stamp = new Stamp(
                    localX,
                    localY,
                    cell.Value.Gid,
                    cell.Value.FlipH,
                    cell.Value.FlipV,
                    cell.Value.FlipD,
                    layer.Name,
                    image,
                    sx,
                    sy,
                    tw,
                    th);
                if (role == LayerRole.Ground)
                {
                    groundStamps.Add(stamp);
                }
                else if (role == LayerRole.Detail)
                {
                    detailStamps.Add(stamp);
                }
            }
        }

        return new DungeonMap(
            minX,
            minY,
            width,
            height,
            solid,
            ground,
            floorGids,
            ClusterLights(lightWorld, minX, minY),
            groundStamps,
            detailStamps,
            floorCounts,
            tilesets);
    }

    static List<(int X, int Y)> ClusterLights(HashSet<(int X, int Y)> world, int originX, int originY)
    {
        var lights = new List<(int X, int Y)>();
        var seen = new HashSet<(int X, int Y)>();
        foreach ((int X, int Y) start in world)
        {
            if (!seen.Add(start))
            {
                continue;
            }

            var component = new List<(int X, int Y)>();
            var stack = new Stack<(int X, int Y)>();
            stack.Push(start);
            while (stack.Count > 0)
            {
                (int X, int Y) cell = stack.Pop();
                component.Add(cell);
                ReadOnlySpan<(int X, int Y)> neighbors =
                [
                    (cell.X + 1, cell.Y),
                    (cell.X - 1, cell.Y),
                    (cell.X, cell.Y + 1),
                    (cell.X, cell.Y - 1),
                ];
                foreach ((int X, int Y) next in neighbors)
                {
                    if (world.Contains(next) && seen.Add(next))
                    {
                        stack.Push(next);
                    }
                }
            }

            double cx = 0;
            double cy = 0;
            foreach ((int X, int Y) cell in component)
            {
                cx += cell.X;
                cy += cell.Y;
            }

            cx /= component.Count;
            cy /= component.Count;
            (int X, int Y) best = component[0];
            double bestDistance = double.MaxValue;
            foreach ((int X, int Y) cell in component)
            {
                double dx = cell.X - cx;
                double dy = cell.Y - cy;
                double distance = dx * dx + dy * dy;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = cell;
                }
            }

            lights.Add((best.X - originX, best.Y - originY));
        }

        return lights;
    }

    static bool TrySource(
        List<Tileset> tilesets,
        int gid,
        out string image,
        out int sourceX,
        out int sourceY,
        out int tileWidth,
        out int tileHeight)
    {
        image = "";
        sourceX = 0;
        sourceY = 0;
        tileWidth = 0;
        tileHeight = 0;
        Tileset? tileset = null;
        foreach (Tileset candidate in tilesets)
        {
            if (candidate.FirstGid <= gid)
            {
                tileset = candidate;
            }
        }

        if (tileset == null)
        {
            return false;
        }

        int local = gid - tileset.FirstGid;
        if (local < 0)
        {
            return false;
        }

        image = tileset.Image;
        tileWidth = tileset.TileWidth;
        tileHeight = tileset.TileHeight;
        sourceX = local % tileset.Columns * tileset.TileWidth;
        sourceY = local / tileset.Columns * tileset.TileHeight;
        return true;
    }

    static bool IsSolidName(string name)
        => name.Equals("Walls", StringComparison.OrdinalIgnoreCase)
           || name.Equals("walls_under_water", StringComparison.OrdinalIgnoreCase);

    static LayerRole RoleOf(string name) => name switch
    {
        "water_floor3" or "walls_under_water" or "water_detailization2" or "water_detailization"
            or "Floor2_pool" or "Floor2_darker_surface" or "Floor" or "Floor_darker_surface" => LayerRole.Ground,
        "Walls" or "Windows" or "Lights" => LayerRole.Detail,
        _ => LayerRole.Skip,
    };

    static List<Tileset> ParseTilesets(string xml)
    {
        var tilesets = new List<Tileset>();
        foreach (Match match in TilesetPattern.Matches(xml))
        {
            tilesets.Add(new Tileset(
                int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture),
                int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture),
                int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture),
                int.Parse(match.Groups[4].Value, CultureInfo.InvariantCulture),
                int.Parse(match.Groups[5].Value, CultureInfo.InvariantCulture),
                match.Groups[6].Value));
        }

        tilesets.Sort((a, b) => a.FirstGid.CompareTo(b.FirstGid));
        return tilesets;
    }

    static List<RawLayer> ParseLayers(string xml)
    {
        var layers = new List<RawLayer>();
        foreach (Match match in LayerPattern.Matches(xml))
        {
            var cells = new Dictionary<(int X, int Y), RawTile>();
            string data = match.Groups[2].Value;
            foreach (Match chunk in ChunkPattern.Matches(data))
            {
                int originX = int.Parse(chunk.Groups[1].Value, CultureInfo.InvariantCulture);
                int originY = int.Parse(chunk.Groups[2].Value, CultureInfo.InvariantCulture);
                int width = int.Parse(chunk.Groups[3].Value, CultureInfo.InvariantCulture);
                MatchCollection numbers = NumberPattern.Matches(chunk.Groups[5].Value);
                if (numbers.Count != width * int.Parse(chunk.Groups[4].Value, CultureInfo.InvariantCulture))
                {
                    throw new InvalidDataException(
                        $"Chunk {originX},{originY} in {match.Groups[1].Value} has {numbers.Count} tiles.");
                }

                for (int i = 0; i < numbers.Count; i++)
                {
                    long raw = long.Parse(numbers[i].Value, CultureInfo.InvariantCulture);
                    if (raw == 0)
                    {
                        continue;
                    }

                    uint bits = unchecked((uint)raw);
                    int gid = (int)(bits & 0x1FFFFFFF);
                    if (gid == 0)
                    {
                        continue;
                    }

                    cells[(originX + i % width, originY + i / width)] = new RawTile(
                        gid,
                        (bits & 0x80000000) != 0,
                        (bits & 0x40000000) != 0,
                        (bits & 0x20000000) != 0);
                }
            }

            layers.Add(new RawLayer(match.Groups[1].Value, cells));
        }

        return layers;
    }

    static readonly Regex TilesetPattern = new(
        """<tileset firstgid="(\d+)" [^>]*tilewidth="(\d+)" tileheight="(\d+)" tilecount="(\d+)" columns="(\d+)">\s*<image source="([^"]+)""",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    static readonly Regex LayerPattern = new(
        """<layer id="\d+" name="([^"]+)"[^>]*>\s*<data encoding="csv">(.*?)</data>\s*</layer>""",
        RegexOptions.CultureInvariant | RegexOptions.Compiled | RegexOptions.Singleline);

    static readonly Regex ChunkPattern = new(
        """<chunk x="(-?\d+)" y="(-?\d+)" width="(\d+)" height="(\d+)">(.*?)</chunk>""",
        RegexOptions.CultureInvariant | RegexOptions.Compiled | RegexOptions.Singleline);

    static readonly Regex NumberPattern = new("-?\\d+", RegexOptions.CultureInvariant | RegexOptions.Compiled);

    sealed class Tileset(int firstGid, int tileWidth, int tileHeight, int tileCount, int columns, string image)
    {
        public int FirstGid { get; } = firstGid;

        public int TileWidth { get; } = tileWidth;

        public int TileHeight { get; } = tileHeight;

        public int TileCount { get; } = tileCount;

        public int Columns { get; } = columns;

        public string Image { get; } = image;
    }

    sealed class RawLayer(string name, Dictionary<(int X, int Y), RawTile> cells)
    {
        public string Name { get; } = name;

        public Dictionary<(int X, int Y), RawTile> Cells { get; } = cells;
    }

    readonly record struct RawTile(int Gid, bool FlipH, bool FlipV, bool FlipD);

    enum LayerRole
    {
        Skip,
        Ground,
        Detail,
    }

    public readonly record struct Sheet(
        string Image,
        int FirstGid,
        int TileCount,
        int Columns,
        int TileWidth,
        int TileHeight);

    public readonly record struct Stamp(
        int X,
        int Y,
        int Gid,
        bool FlipH,
        bool FlipV,
        bool FlipD,
        string Layer,
        string Image,
        int SourceX,
        int SourceY,
        int TileWidth,
        int TileHeight);
}
