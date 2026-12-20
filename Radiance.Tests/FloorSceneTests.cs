using System.Numerics;
using Radiance.Features.Dungeon;
using Radiance.Features.Editing;
using Radiance.Features.Lighting;
using Radiance.Features.Scenes;
using Xunit;

namespace Radiance.Tests;

[Collection("SceneList")]
public class FloorSceneTests
{
    [Fact]
    public void Only_plain_floor_tiles_alternate_across_the_whole_field()
    {
        FloorTile[] tiles =
        [
            new(515, 137.75f, 0f, 137.75f, 137.75f),
            new(605, 134.45f, 16.67f, 137.75f, 137.75f),
            new(606, 133.53f, 16.65f, 137.75f, 137.75f),
            new(622, 135.5f, 14.24f, 137.75f, 137.75f),
            new(623, 136.32f, 10.62f, 137.75f, 137.75f),
            new(488, 136.9f, 13.03f, 20f, 137.75f),
            new(549, 57.47f, 18.23f, 40f, 80f),
            new(413, 45f, 8f, 30f, 70f),
            new(627, 103.52f, 0f, 103.52f, 103.52f),
        ];

        int[] fills = FloorTiles.Fills(tiles, 137.75f);
        Assert.Equal([515, 605, 606, 622, 623], fills);
        Assert.DoesNotContain(488, fills);
        Assert.DoesNotContain(549, fills);
        Assert.DoesNotContain(413, fills);
        Assert.DoesNotContain(627, fills);

        var used = new HashSet<int>();
        const int cells = SceneEditor.DefaultCells;
        for (int y = 0; y < cells; y++)
        {
            for (int x = 0; x < cells; x++)
            {
                int gid = FloorTiles.At(x, y, fills);
                used.Add(gid);
                Assert.Contains(gid, fills);
                Assert.Equal(gid, FloorTiles.At(x, y, fills));
            }
        }

        Assert.Equal(fills.Length, used.Count);
        Assert.NotEqual(FloorTiles.At(0, 0, fills), FloorTiles.At(1, 0, fills));

        const int span = FloorScene.CellsPerTile;
        Assert.Equal(16, span);
        Assert.Equal(0, cells % span);
        Assert.Equal(0, FloorTiles.Block(0, span));
        Assert.Equal(0, FloorTiles.Block(span - 1, span));
        Assert.Equal(1, FloorTiles.Block(span, span));
        Assert.Equal(
            FloorTiles.At(FloorTiles.Block(0, span), FloorTiles.Block(0, span), fills),
            FloorTiles.At(FloorTiles.Block(span - 1, span), FloorTiles.Block(span - 1, span), fills));
        Assert.NotEqual(
            FloorTiles.At(FloorTiles.Block(0, span), 0, fills),
            FloorTiles.At(FloorTiles.Block(span, span), 0, fills));
    }

    [Fact]
    public void Floor_scene_has_no_wall_strokes_and_still_takes_a_light()
    {
        string? path = DungeonScene.FindTmx();
        Assert.NotNull(path);
        string xml = File.ReadAllText(path);
        DungeonMap map = DungeonMap.Parse(xml);
        Assert.True(map.TrySheet(map.PrimaryFloorGid, out DungeonMap.Sheet sheet));
        Assert.Equal(16, sheet.TileWidth);
        Assert.Equal(16, sheet.TileHeight);
        Assert.Equal(FloorScene.CellsPerTile, sheet.TileWidth);
        Assert.Equal(0, SceneEditor.DefaultCells % sheet.TileWidth);

        FloorScene scene = FloorScene.Parse(xml);
        Assert.Equal("floor", scene.Name);

        SceneList.FillFloor(scene);
        try
        {
            SceneEditor[] editors = SceneList.CreateEditors();
            SceneEditor floor = editors[SceneList.Floor];
            Assert.Equal(0, floor.StrokeCount);
            Assert.Equal(SceneEditor.DefaultCells, floor.Cells);
            Assert.Equal("dungeon", SceneList.All[SceneList.Dungeon].Name);

            floor.LightColor = new Rgb(1f, 0.5f, 0f);
            floor.Intensity = 0.4f;
            floor.BeginStroke(new Vector2(2.2f, 3.2f), PaintKind.Light);
            floor.EndStroke();

            var emission = new Rgb[SceneEditor.DefaultCells * SceneEditor.DefaultCells];
            var opaque = new byte[emission.Length];
            floor.Rasterize(emission, opaque);
            int index = 2 * SceneEditor.DefaultCells + 3;
            Assert.InRange(emission[index].R, 0.4f - 1e-4f, 0.4f + 1e-4f);
            Assert.InRange(emission[index].G, 0.2f - 1e-4f, 0.2f + 1e-4f);
            Assert.Equal(0f, emission[index].B);
            Assert.Equal(0, opaque[index]);
            Assert.Equal(1, floor.StrokeCount);
        }
        finally
        {
            SceneList.FillFloor(new NamedScene("floor"));
        }
    }

    sealed class NamedScene(string name) : IScene
    {
        public string Name { get; } = name;

        public void Seed(SceneEditor editor)
        {
        }
    }
}
