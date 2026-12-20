using System.Numerics;
using Radiance.Features.Editing;
using Radiance.Features.Lighting;
using Radiance.Features.Scenes;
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

        var emission = new Rgb[SceneEditor.Cells * SceneEditor.Cells];
        var opaque = new byte[emission.Length];
        editor.Rasterize(emission, opaque);

        Rgb stored = emission[3 * SceneEditor.Cells + 4];
        Assert.InRange(stored.R, 0.4f - 1e-4f, 0.4f + 1e-4f);
        Assert.InRange(stored.G, 0.2f - 1e-4f, 0.2f + 1e-4f);
        Assert.InRange(stored.B, 0.1f - 1e-4f, 0.1f + 1e-4f);
        Assert.Equal(1, opaque[3 * SceneEditor.Cells + 4]);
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
        opaque[2 * n + 16] = 1;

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
        opaque[32 * n + 32] = 1;
        var open = new Rgb[n * n];
        SolidAngle.Solve(emission, opaque, open);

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
    public void Page_keys_cycle_the_light_test_and_the_floor_slot()
    {
        Assert.Equal(2, SceneList.All.Count);
        Assert.Equal("light test", SceneList.All[0].Name);
        Assert.Equal("floor", SceneList.All[1].Name);

        SceneList.FillFloor(new NamedScene("floor hall"));
        Assert.Equal("floor hall", SceneList.All[1].Name);
        SceneList.FillFloor(new NamedScene("floor"));
    }

    sealed class NamedScene(string name) : IScene
    {
        public string Name { get; } = name;

        public void Seed(SceneEditor editor)
        {
        }
    }
}
