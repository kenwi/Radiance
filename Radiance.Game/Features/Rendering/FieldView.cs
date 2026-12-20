using Radiance.Features.Input;
using Radiance.Features.Lighting;
using Raylib_cs;

namespace Radiance.Features.Rendering;

/// <summary>Draws the cascade as a point-filtered texture in the field rectangle.</summary>
public sealed class FieldView : IDisposable
{
    public const float Exposure = 3.5f;

    Texture2D _texture;
    Color[] _pixels = [];
    bool _ready;
    int _cells;

    public void Upload(ReadOnlySpan<Rgb> fluence, ReadOnlySpan<byte> opaque, ReadOnlySpan<Rgb> emission)
    {
        int cells = (int)MathF.Sqrt(fluence.Length);
        if (_ready && _cells != cells)
        {
            Release();
        }

        if (!_ready)
        {
            _cells = cells;
            _pixels = new Color[cells * cells];
            Image image = Raylib.GenImageColor(cells, cells, new Color(6, 7, 12, 255));
            _texture = Raylib.LoadTextureFromImage(image);
            Raylib.UnloadImage(image);
            Raylib.SetTextureFilter(_texture, TextureFilter.Point);
            _ready = true;
        }

        for (int x = 0; x < cells; x++)
        {
            for (int y = 0; y < cells; y++)
            {
                int index = x * cells + y;
                bool wall = opaque[index] != 0;
                Rgb light = fluence[index];
                if (wall)
                {
                    light = Brighter(light, fluence, cells, x - 1, y);
                    light = Brighter(light, fluence, cells, x + 1, y);
                    light = Brighter(light, fluence, cells, x, y - 1);
                    light = Brighter(light, fluence, cells, x, y + 1);
                }

                _pixels[y * cells + x] = Shade(light, wall, emission[index]);
            }
        }

        Raylib.UpdateTexture(_texture, _pixels);
    }

    public void Draw(FieldFrame frame, bool modulate = false)
    {
        if (!_ready)
        {
            return;
        }

        var source = new Rectangle(0f, 0f, _cells, _cells);
        var dest = new Rectangle(frame.OriginX, frame.OriginY, frame.Size, frame.Size);
        if (modulate)
        {
            Raylib.BeginBlendMode(BlendMode.Multiplied);
        }

        Raylib.DrawTexturePro(_texture, source, dest, System.Numerics.Vector2.Zero, 0f, Color.White);
        if (modulate)
        {
            Raylib.EndBlendMode();
        }
    }

    public void Dispose() => Release();

    void Release()
    {
        if (!_ready)
        {
            return;
        }

        Raylib.UnloadTexture(_texture);
        _ready = false;
    }

    public static Color Shade(Rgb fluence, bool opaque, Rgb emission)
    {
        if (opaque)
        {
            float emitted = emission.R + emission.G + emission.B;
            if (emitted > 0f)
            {
                return Channel(emission.R, emission.G, emission.B);
            }

            // No light on this wall: it stays black, so the stone under it stays dark too.
            if (fluence.R + fluence.G + fluence.B <= 0f)
            {
                return new Color(0, 0, 0, 255);
            }

            return Channel(
                (36f / 255f) * Tone(fluence.R * Exposure),
                (40f / 255f) * Tone(fluence.G * Exposure),
                (52f / 255f) * Tone(fluence.B * Exposure));
        }

        return Channel(
            Tone(fluence.R * Exposure),
            Tone(fluence.G * Exposure),
            Tone(fluence.B * Exposure));
    }

    static Rgb Brighter(Rgb current, ReadOnlySpan<Rgb> fluence, int cells, int x, int y)
    {
        if ((uint)x >= (uint)cells || (uint)y >= (uint)cells)
        {
            return current;
        }

        Rgb other = fluence[x * cells + y];
        float currentSum = current.R + current.G + current.B;
        float otherSum = other.R + other.G + other.B;
        return otherSum > currentSum ? other : current;
    }

    static Color Channel(float r, float g, float b) => new()
    {
        R = ToByte(r),
        G = ToByte(g),
        B = ToByte(b),
        A = 255,
    };

    static byte ToByte(float value) => (byte)(255f * Math.Clamp(value, 0f, 1f));

    static float Tone(float value) => MathF.Pow(MathF.Max(value, 0f), 1f / 2.2f);
}
