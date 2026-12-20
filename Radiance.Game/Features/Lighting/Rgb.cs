namespace Radiance.Features.Lighting;

/// <summary>Linear radiance, one pixel or one ray.</summary>
public readonly record struct Rgb(float R, float G, float B)
{
    public static Rgb operator +(Rgb a, Rgb b) => new(a.R + b.R, a.G + b.G, a.B + b.B);

    public static Rgb operator *(Rgb color, float scale) => new(color.R * scale, color.G * scale, color.B * scale);

    public float this[int channel] => channel switch
    {
        0 => R,
        1 => G,
        _ => B,
    };
}
