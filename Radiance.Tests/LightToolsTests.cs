using System.Numerics;
using Radiance.Features.Editing;
using Radiance.Features.Input;
using Radiance.Features.Lighting;
using Radiance.Features.Rendering;
using Radiance.Features.Scenes;
using Raylib_cs;
using Xunit;

namespace Radiance.Tests;

[Collection("SceneList")]
public class LightToolsTests
{
    [Fact]
    public void Intensity_scales_the_light_before_it_is_stored()
    {
        var editor = new SceneEditor
        {
            LightColor = new Rgb(1f, 0.5f, 0.25f),
            Intensity = 0.4f,
        };
        editor.BeginStroke(new Vector2(3.2f, 4.8f), PaintKind.Light);
        editor.EndStroke();

        editor.BeginStroke(new Vector2(6.2f, 7.4f), PaintKind.Wall);
        editor.EndStroke();

        int cells = editor.Cells;
        var emission = new Rgb[cells * cells];
        var opaque = new byte[emission.Length];
        editor.Rasterize(emission, opaque);

        Rgb stored = emission[3 * cells + 4];
        Assert.InRange(stored.R, 0.4f - 1e-4f, 0.4f + 1e-4f);
        Assert.InRange(stored.G, 0.2f - 1e-4f, 0.2f + 1e-4f);
        Assert.InRange(stored.B, 0.1f - 1e-4f, 0.1f + 1e-4f);
        Assert.Equal(0, opaque[3 * cells + 4]);
        Assert.Equal(1, opaque[6 * cells + 7]);
        Assert.Equal(0f, emission[6 * cells + 7].R);
    }

    [Fact]
    public void Half_intensity_halves_the_fluence_of_both_channels()
    {
        const int n = 32;
        var full = new Rgb[n * n];
        var half = new Rgb[n * n];
        var opaque = new byte[n * n];
        full[2 * n + 16] = new Rgb(1f, 0.4f, 0f);
        half[2 * n + 16] = full[2 * n + 16] * 0.5f;

        var fullField = new Rgb[n * n];
        var halfField = new Rgb[n * n];
        SolidAngle.Solve(full, opaque, fullField);
        SolidAngle.Solve(half, opaque, halfField);

        Rgb lit = fullField[8 * n + 16];
        Rgb dim = halfField[8 * n + 16];
        Assert.True(lit.R > 0.05f);
        Assert.InRange(dim.R, lit.R * 0.5f - 1e-4f, lit.R * 0.5f + 1e-4f);
        Assert.InRange(dim.G, lit.G * 0.5f - 1e-4f, lit.G * 0.5f + 1e-4f);
    }

    [Fact]
    public void Solid_angle_is_smooth_and_a_wall_blocks_it()
    {
        const int n = 64;
        var emission = new Rgb[n * n];
        var opaque = new byte[n * n];
        emission[32 * n + 32] = new Rgb(1f, 0f, 0f);
        var open = new Rgb[n * n];
        SolidAngle.Solve(emission, opaque, open);

        Assert.True(open[32 * n + 32].R > open[33 * n + 32].R);
        Assert.True(open[36 * n + 32].R > open[36 * n + 36].R);

        for (int i = 0; i < 36; i++)
        {
            double angle = i * Math.PI * 2 / 36;
            int x = 32 + (int)Math.Round(Math.Cos(angle) * 12);
            int y = 32 + (int)Math.Round(Math.Sin(angle) * 12);
            float value = open[x * n + y].R;
            float expected = SolidAngle.Cover(x + 0.5f, y + 0.5f, 32, 32);
            Assert.InRange(value, expected * 0.98f, expected * 1.02f);
        }

        for (int y = 0; y < n; y++)
        {
            opaque[40 * n + y] = 1;
        }

        var blocked = new Rgb[n * n];
        SolidAngle.Solve(emission, opaque, blocked);
        Assert.True(blocked[36 * n + 32].R > 0.02f);
        Assert.Equal(0f, blocked[48 * n + 32].R);
    }

    [Fact]
    public void A_light_does_not_block_and_its_center_stays_bright()
    {
        const int n = 32;
        var emission = new Rgb[n * n];
        var opaque = new byte[n * n];
        emission[8 * n + 16] = new Rgb(1f, 0f, 0f);
        emission[20 * n + 16] = new Rgb(0f, 1f, 0f);
        var fluence = new Rgb[n * n];
        SolidAngle.Solve(emission, opaque, fluence);

        Assert.True(fluence[8 * n + 16].R > fluence[9 * n + 16].R);
        Assert.True(fluence[9 * n + 16].R > 1f);
        Assert.True(fluence[12 * n + 16].R > fluence[12 * n + 20].R);
        Assert.True(fluence[4 * n + 16].G > 0.01f);
        Assert.True(fluence[24 * n + 16].R > 0.01f);
    }

    [Fact]
    public void Page_keys_cycle_light_test_dungeon_floor_and_stress()
    {
        Assert.Equal(5, SceneList.All.Count);
        Assert.Equal("light test", SceneList.All[0].Name);
        Assert.Equal("dungeon", SceneList.All[SceneList.Dungeon].Name);
        Assert.Equal("floor", SceneList.All[SceneList.Floor].Name);
        Assert.Equal("tiles", SceneList.All[SceneList.TileLab].Name);
        Assert.Equal("stress", SceneList.All[SceneList.Stress].Name);
        Assert.Equal(344, FieldFrame.HalfCells(1280, 720, 16f));
        Assert.Equal(345, FieldFrame.HalfCells(1280, 721, 16f));

        SceneEditor[] editors = SceneList.CreateEditors(344);
        Assert.Equal(SceneEditor.DefaultCells, editors[0].Cells);
        Assert.Equal(SceneEditor.DefaultCells, editors[SceneList.Dungeon].Cells);
        Assert.Equal(SceneEditor.DefaultCells, editors[SceneList.Floor].Cells);
        Assert.Equal(344, editors[SceneList.Stress].Cells);

        SceneList.FillFloor(new NamedScene("floor hall"));
        Assert.Equal("floor hall", SceneList.All[SceneList.Floor].Name);
        Assert.Equal("dungeon", SceneList.All[SceneList.Dungeon].Name);
        Assert.Equal("stress", SceneList.All[SceneList.Stress].Name);
        SceneList.FillFloor(new NamedScene("floor"));
    }

    [Fact]
    public void Light_grid_doubles_from_64_up_to_2048()
    {
        try
        {
            LightResolution.Reset();
            Assert.Equal(64, LightResolution.Cells);
            foreach (int step in new[] { 128, 256, 512, 1024, 2048 })
            {
                LightResolution.Cycle();
                Assert.Equal(step, LightResolution.Cells);
            }

            LightResolution.Cycle();
            Assert.Equal(64, LightResolution.Cells);
            LightResolution.Cycle(-1);
            Assert.Equal(2048, LightResolution.Cells);
            LightResolution.Cycle(-1);
            Assert.Equal(1024, LightResolution.Cells);
            LightResolution.Set(FieldFrame.HalfCells(1280, 720, 16f));
            Assert.Equal(344, LightResolution.Cells);
            LightResolution.Cycle(1);
            Assert.Equal(512, LightResolution.Cells);
            LightResolution.Set(FieldFrame.HalfCells(1280, 720, 16f));
            LightResolution.Cycle(-1);
            Assert.Equal(256, LightResolution.Cells);
            Assert.Equal(2048, GpuRayMarch.MaxCells);
        }
        finally
        {
            LightResolution.Reset();
        }
    }

    [Fact]
    public void A_finer_light_grid_makes_each_wall_pixel_thicker()
    {
        const int game = 2;
        const int light = 4;
        var emission = new Rgb[game * game];
        var opaque = new byte[game * game];
        opaque[1 * game + 0] = 1;
        emission[0 * game + 1] = new Rgb(0.4f, 0.2f, 0f);
        var lightEmission = new Rgb[light * light];
        var lightOpaque = new byte[light * light];
        LightResolution.Resample(emission, opaque, game, lightEmission, lightOpaque, light);

        for (int y = 0; y < 2; y++)
        {
            for (int x = 2; x < 4; x++)
            {
                Assert.Equal(1, lightOpaque[x * light + y]);
                Assert.Equal(0f, lightEmission[x * light + y].R);
            }
        }

        Assert.Equal(0, lightOpaque[0 * light + 2]);
        Assert.InRange(lightEmission[0 * light + 2].R, 0.4f - 1e-4f, 0.4f + 1e-4f);
    }

    [Fact]
    public void An_unlit_wall_is_black_and_a_lit_wall_shows()
    {
        Color dark = FieldView.Shade(default, opaque: true, default);
        Assert.Equal(0, dark.R);
        Assert.Equal(0, dark.G);
        Assert.Equal(0, dark.B);

        Color lit = FieldView.Shade(new Rgb(1f, 0.2f, 0f), opaque: true, default);
        Assert.True(lit.R > lit.G);
        Assert.True(lit.R > 0);

        Color open = FieldView.Shade(default, opaque: false, default);
        Assert.Equal(0, open.R);
        Assert.Equal(0, open.G);
        Assert.Equal(0, open.B);
    }

    [Fact]
    public void Pointer_light_follows_the_cell_and_skips_walls()
    {
        const int cells = 4;
        var emission = new Rgb[cells * cells];
        var opaque = new byte[emission.Length];
        opaque[1 * cells + 2] = 1;
        var color = new Rgb(0.4f, 0.2f, 0.1f);

        Assert.True(PointerLight.Apply(emission, opaque, cells, 3, 1, color));
        Assert.InRange(emission[3 * cells + 1].R, 0.4f - 1e-4f, 0.4f + 1e-4f);
        Assert.False(PointerLight.Apply(emission, opaque, cells, 1, 2, color));
        Assert.Equal(0f, emission[1 * cells + 2].R);
        Assert.False(PointerLight.Apply(emission, opaque, cells, -1, 0, color));
        Assert.False(PointerLight.Apply(emission, opaque, cells, 4, 0, color));
    }

    [Fact]
    public void Light_positions_past_255_pack_into_two_bytes()
    {
        Color packed = GpuRayMarch.PackLight(300, 344);
        Assert.Equal(300, packed.R + packed.G * 256);
        Assert.Equal(344, packed.B + packed.A * 256);
    }

    sealed class NamedScene(string name) : IScene
    {
        public string Name { get; } = name;

        public void Seed(SceneEditor editor)
        {
        }
    }
}
