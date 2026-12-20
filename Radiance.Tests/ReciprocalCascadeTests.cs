using Radiance.Features.Lighting;
using Xunit;

namespace Radiance.Tests;

public class ReciprocalCascadeTests
{
    // Values from the plain line-field solver (site/line-field/lines.ts) at N=32,
    // one light of radiance 1 at (2, 16).
    const float Near = 0.50005263f;
    const float Far = 0.070468195f;
    const float Beside = 0.10150472f;

    [Fact]
    public void Open_scene_matches_the_reference_solver()
    {
        Rgb[] fluence = Solve(wall: false, gap: false);
        AssertClose(Near, fluence[At(5, 16)].R);
        AssertClose(Far, fluence[At(20, 16)].R);
        AssertClose(Beside, fluence[At(5, 4)].R);
        Assert.Equal(0f, fluence[At(2, 16)].R);
        Assert.Equal(0f, fluence[At(5, 16)].G);
        Assert.Equal(0f, fluence[At(5, 16)].B);
    }

    [Fact]
    public void Full_wall_stops_the_light()
    {
        Rgb[] open = Solve(wall: false, gap: false);
        Rgb[] blocked = Solve(wall: true, gap: false);

        AssertClose(Near, blocked[At(5, 16)].R);
        Assert.Equal(0f, blocked[At(20, 16)].R);
        Assert.True(blocked[At(20, 16)].R < open[At(20, 16)].R);
        AssertClose(Beside, blocked[At(5, 4)].R);
    }

    [Fact]
    public void Gap_in_the_wall_lets_the_row_through()
    {
        Rgb[] fluence = Solve(wall: true, gap: true);
        AssertClose(Far, fluence[At(20, 16)].R);
        Assert.Equal(0f, fluence[At(20, 4)].R);
    }

    static Rgb[] Solve(bool wall, bool gap)
    {
        const int n = 32;
        var emission = new Rgb[n * n];
        var opaque = new byte[n * n];
        emission[2 * n + 16] = new Rgb(1f, 0f, 0f);
        opaque[2 * n + 16] = 1;
        if (wall)
        {
            for (int y = 0; y < n; y++)
            {
                if (gap && y == 16)
                {
                    continue;
                }

                opaque[8 * n + y] = 1;
            }
        }

        var fluence = new Rgb[n * n];
        new ReciprocalCascade(n).Solve(emission, opaque, fluence);
        return fluence;
    }

    static int At(int x, int y) => x * 32 + y;

    static void AssertClose(float expected, float actual)
        => Assert.InRange(actual, expected - 2e-4f, expected + 2e-4f);
}
