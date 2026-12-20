using System.Numerics;
using Radiance.Features.Dungeon;
using Radiance.Features.Editing;
using Radiance.Features.Lighting;
using Radiance.Features.Scenes;
using Xunit;

namespace Radiance.Tests;

[CollectionDefinition("SceneList", DisableParallelization = true)]
public sealed class SceneListCollection;

[Collection("SceneList")]
public class FloorSceneTests
{
    [Fact]
    public void Dungeon_floor_is_its_own_strokes_and_walls_block_light()
    {
        FloorScene scene = Load();
        DungeonMap map = scene.Map;
        Assert.Equal(38, map.Width);
        Assert.Equal(28, map.Height);
        Assert.Equal(-19, map.OriginX);
        Assert.Equal(-5, map.OriginY);
        Assert.Equal(515, map.PrimaryFloorGid);
        Assert.True(map.FloorGidCounts.Count > 1);
        Assert.Equal(13, map.LightCount);
        Assert.True(map.WallCount > 500);

        SceneList.FillFloor(scene);
        try
        {
            SceneEditor[] editors = SceneList.CreateEditors();
            Assert.Equal(0, editors[0].StrokeCount);
            Assert.Equal(2, editors[1].StrokeCount);

            var emission = new Rgb[SceneEditor.Cells * SceneEditor.Cells];
            var opaque = new byte[emission.Length];
            editors[1].Rasterize(emission, opaque);

            bool blocked = false;
            for (int y = 1; y < map.Height; y++)
            {
                for (int x = 0; x < map.Width - 2; x++)
                {
                    if (!map.HasOpenFloor(x, y) || !map.IsSolid(x + 1, y) || !map.HasOpenFloor(x + 2, y) || !map.HasOpenFloor(x, y - 1))
                    {
                        continue;
                    }

                    int light = Index(map, x, y);
                    int wall = Index(map, x + 1, y);
                    int beyond = Index(map, x + 2, y);
                    int beside = Index(map, x, y - 1);
                    if (opaque[light] != 0 || opaque[beside] != 0 || emission[wall].R + emission[wall].G + emission[wall].B > 0f)
                    {
                        continue;
                    }

                    Assert.Equal(1, opaque[wall]);

                    var trialEmission = new Rgb[emission.Length];
                    var trialOpaque = new byte[opaque.Length];
                    trialEmission[light] = new Rgb(1f, 0f, 0f);
                    trialOpaque[light] = 1;
                    trialOpaque[wall] = 1;
                    var fluence = new Rgb[emission.Length];
                    SolidAngle.Solve(trialEmission, trialOpaque, fluence);
                    Assert.True(fluence[beside].R > 0.02f);
                    Assert.Equal(0f, fluence[beyond].R);
                    blocked = true;
                    break;
                }

                if (blocked)
                {
                    break;
                }
            }

            Assert.True(blocked);
        string? path = FloorScene.FindTmx();
        Assert.NotNull(path);
        Assert.Equal(File.ReadAllText(path), FloorScene.ReadMap());

            foreach ((int x, int y) in map.Lights)
            {
                Rgb torch = emission[Index(map, x, y)];
                Assert.True(torch.R + torch.G + torch.B > 0.5f);
                Assert.Equal(1, opaque[Index(map, x, y)]);
            }

            editors[1].LightColor = new Rgb(1f, 0.5f, 0f);
            editors[1].Intensity = 0.1f;
            editors[1].BeginStroke(new Vector2(map.GridX(1) + 0.2f, map.GridY(1) + 0.2f), PaintKind.Light);
            editors[1].EndStroke();
            editors[1].Rasterize(emission, opaque);
            Rgb painted = emission[Index(map, 1, 1)];
            Assert.InRange(painted.R, 0.1f - 1e-4f, 0.1f + 1e-4f);
            Assert.InRange(painted.G, 0.05f - 1e-4f, 0.05f + 1e-4f);
            Assert.Equal(0f, painted.B);
        }
        finally
        {
            SceneList.FillFloor(new NamedScene("floor"));
        }
    }

    [Fact]
    public void Plain_floor_tiles_alternate_and_edges_stay_put()
    {
        TileSample[] samples =
        [
            new(515, 300, 140f, 0f),
            new(623, 4, 138f, 11f),
            new(549, 9, 60f, 40f),
        ];
        int[] cycle = FloorVariation.Cycle(samples);
        Assert.Equal(2, cycle.Length);
        Assert.Contains(515, cycle);
        Assert.Contains(623, cycle);
        Assert.DoesNotContain(549, cycle);

        int primary = 515;
        var used = new HashSet<int>();
        for (int y = 0; y < 8; y++)
        {
            for (int x = 0; x < 8; x++)
            {
                int picked = FloorVariation.ForLayer("Floor", x, y, primary, primary, cycle);
                used.Add(picked);
                Assert.Equal(picked, FloorVariation.ForLayer("Floor", x, y, primary, primary, cycle));
            }
        }

        Assert.True(used.Count > 1);
        Assert.Equal(549, FloorVariation.ForLayer("Floor", 3, 4, 549, primary, cycle));
        Assert.Equal(1075, FloorVariation.ForLayer("Floor2_pool", 1, 1, 1075, primary, cycle));
    }

    [Fact]
    public void Tile_flip_mirrors_and_round_trips()
    {
        Assert.Equal((0, 4), TileFlip.Source(0, 4, 16, flipH: false, flipV: false, flipD: false));
        Assert.Equal((15, 4), TileFlip.Source(0, 4, 16, flipH: true, flipV: false, flipD: false));
        Assert.Equal((2, 0), TileFlip.Source(2, 15, 16, flipH: false, flipV: true, flipD: false));

        foreach (bool flipH in new[] { false, true })
        {
            foreach (bool flipV in new[] { false, true })
            {
                foreach (bool flipD in new[] { false, true })
                {
                    var seen = new HashSet<(int, int)>();
                    for (int y = 0; y < 16; y++)
                    {
                        for (int x = 0; x < 16; x++)
                        {
                            (int sx, int sy) = TileFlip.Source(x, y, 16, flipH, flipV, flipD);
                            Assert.InRange(sx, 0, 15);
                            Assert.InRange(sy, 0, 15);
                            Assert.True(seen.Add((sx, sy)));
                        }
                    }
                }
            }
        }
    }

    static int Index(DungeonMap map, int x, int y) => map.GridX(x) * SceneEditor.Cells + map.GridY(y);

    static FloorScene Load()
    {
        string? path = FloorScene.FindTmx();
        Assert.NotNull(path);
        return FloorScene.Parse(File.ReadAllText(path));
    }

    sealed class NamedScene(string name) : IScene
    {
        public string Name { get; } = name;

        public void Seed(SceneEditor editor)
        {
        }
    }
}
