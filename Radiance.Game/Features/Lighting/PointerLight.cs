namespace Radiance.Features.Lighting;

/// <summary>
/// A light that follows the pointer. It is applied on top of the painted grid each
/// solve, so it moves without becoming a stroke. Walls stay solid and are left alone.
/// </summary>
public static class PointerLight
{
    public static bool Apply(Span<Rgb> emission, ReadOnlySpan<byte> opaque, int cells, int x, int y, Rgb color)
    {
        if ((uint)x >= (uint)cells || (uint)y >= (uint)cells)
        {
            return false;
        }

        int index = x * cells + y;
        if (index >= emission.Length || index >= opaque.Length || opaque[index] != 0)
        {
            return false;
        }

        emission[index] += color;
        return true;
    }
}
