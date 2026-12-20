namespace Radiance.Features.Lighting;

/// <summary>
/// Which lighting pass is active. The template draws with raylib on the GPU and has no
/// software rasterizer, so the test starts on the GPU march. The CPU cascade is the other pass.
/// </summary>
public enum LightSolver
{
    Cpu = 0,
    Gpu = 1,
}
