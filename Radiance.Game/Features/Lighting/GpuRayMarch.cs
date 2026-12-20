using Radiance.Features.Input;
using Raylib_cs;

namespace Radiance.Features.Lighting;

/// <summary>
/// GPU lighting pass. Each open cell sums the solid angle of every light cell it can see.
/// A wall on the segment blocks that light. A light does not. The light list is the same
/// emission the CPU pass reads, so a dimmer brush darkens both. The result is drawn at
/// cell resolution and scaled up.
/// </summary>
public sealed class GpuRayMarch : IDisposable
{
    public const int MaxLights = 64;

    /// <summary>Largest grid the march can cross. Half of 1280x720 is 344 and fits.</summary>
    public const int MaxCells = 768;

    const int MaxSteps = MaxCells * 2;

    Color[] _pixels = [];
    readonly Color[] _lightPixels = new Color[MaxLights];
    Texture2D _scene;
    Texture2D _lights;
    RenderTexture2D _target;
    Shader _shader;
    int _cells;
    int _lightCount;
    int _countLoc = -1;
    int _cellsLoc = -1;
    int _lightsLoc = -1;
    bool _shaderReady;
    bool _textureReady;
    bool _lightsReady;
    bool _targetReady;

    public bool IsReady => _shaderReady;

    public string Failure { get; private set; } = "";

    public static Color PackLight(int x, int y) => new()
    {
        R = (byte)(x & 255),
        G = (byte)((x >> 8) & 255),
        B = (byte)(y & 255),
        A = (byte)((y >> 8) & 255),
    };

    public void Load(bool browser)
    {
        Image list = Raylib.GenImageColor(MaxLights, 1, new Color(0, 0, 0, 0));
        _lights = Raylib.LoadTextureFromImage(list);
        Raylib.UnloadImage(list);
        Raylib.SetTextureFilter(_lights, TextureFilter.Point);
        Raylib.SetTextureWrap(_lights, TextureWrap.Clamp);
        _lightsReady = true;

        string vertex = browser ? WebVertex : DesktopVertex;
        string fragment = browser ? WebFragment : DesktopFragment;
        _shader = Raylib.LoadShaderFromMemory(vertex, fragment);
        _shaderReady = Raylib.IsShaderValid(_shader);
        if (_shaderReady)
        {
            _countLoc = Raylib.GetShaderLocation(_shader, "lightCount");
            _cellsLoc = Raylib.GetShaderLocation(_shader, "cells");
            _lightsLoc = Raylib.GetShaderLocation(_shader, "lightList");
        }
        else
        {
            Failure = "shader did not compile";
        }
    }

    public void Upload(ReadOnlySpan<Rgb> emission, ReadOnlySpan<byte> opaque)
    {
        int cells = (int)MathF.Sqrt(emission.Length);
        if (!_lightsReady || cells < 1 || cells * cells != emission.Length || opaque.Length != emission.Length)
        {
            return;
        }

        Ensure(cells);
        if (!_textureReady)
        {
            return;
        }

        for (int x = 0; x < cells; x++)
        {
            for (int y = 0; y < cells; y++)
            {
                int index = x * cells + y;
                Rgb color = emission[index];
                _pixels[y * cells + x] = new Color
                {
                    R = ToByte(color.R),
                    G = ToByte(color.G),
                    B = ToByte(color.B),
                    A = opaque[index] == 0 ? (byte)0 : (byte)255,
                };
            }
        }

        Raylib.UpdateTexture(_scene, _pixels);
        Array.Clear(_lightPixels);
        _lightCount = 0;
        for (int x = 0; x < cells && _lightCount < MaxLights; x++)
        {
            for (int y = 0; y < cells && _lightCount < MaxLights; y++)
            {
                int index = x * cells + y;
                Rgb color = emission[index];
                if (color.R + color.G + color.B <= 0f)
                {
                    continue;
                }

                _lightPixels[_lightCount] = PackLight(x, y);
                _lightCount++;
            }
        }

        Raylib.UpdateTexture(_lights, _lightPixels);
    }

    public void Render()
    {
        if (!_shaderReady || !_textureReady || !_targetReady || !_lightsReady)
        {
            return;
        }

        Raylib.BeginTextureMode(_target);
        Raylib.ClearBackground(new Color(0, 0, 0, 255));
        Raylib.BeginShaderMode(_shader);
        if (_countLoc >= 0)
        {
            Raylib.SetShaderValue(_shader, _countLoc, (float)_lightCount, ShaderUniformDataType.Float);
        }

        if (_cellsLoc >= 0)
        {
            Raylib.SetShaderValue(_shader, _cellsLoc, (float)_cells, ShaderUniformDataType.Float);
        }

        if (_lightsLoc >= 0)
        {
            Raylib.SetShaderValueTexture(_shader, _lightsLoc, _lights);
        }

        Raylib.DrawTexture(_scene, 0, 0, Color.White);
        Raylib.EndShaderMode();
        Raylib.EndTextureMode();
    }

    public void Blit(FieldFrame frame, bool modulate = false)
    {
        if (!_targetReady || _cells < 1)
        {
            return;
        }

        // Render textures are stored bottom-up. A negative height reads them top-down.
        // Modulation applies only to this blit. The lighting pass above stays on the normal blend.
        var source = new Rectangle(0f, 0f, _cells, -_cells);
        var dest = new Rectangle(frame.OriginX, frame.OriginY, frame.Size, frame.Size);
        if (modulate)
        {
            Raylib.BeginBlendMode(BlendMode.Multiplied);
        }

        Raylib.DrawTexturePro(_target.Texture, source, dest, System.Numerics.Vector2.Zero, 0f, Color.White);
        if (modulate)
        {
            Raylib.EndBlendMode();
        }
    }

    public void Dispose()
    {
        if (_shaderReady)
        {
            Raylib.UnloadShader(_shader);
            _shaderReady = false;
        }

        if (_textureReady)
        {
            Raylib.UnloadTexture(_scene);
            _textureReady = false;
        }

        if (_targetReady)
        {
            Raylib.UnloadRenderTexture(_target);
            _targetReady = false;
        }

        if (_lightsReady)
        {
            Raylib.UnloadTexture(_lights);
            _lightsReady = false;
        }
    }

    void Ensure(int cells)
    {
        if (cells > MaxCells)
        {
            cells = MaxCells;
        }

        if (_textureReady && _targetReady && _cells == cells && _pixels.Length == cells * cells)
        {
            return;
        }

        if (_textureReady)
        {
            Raylib.UnloadTexture(_scene);
            _textureReady = false;
        }

        if (_targetReady)
        {
            Raylib.UnloadRenderTexture(_target);
            _targetReady = false;
        }

        _cells = cells;
        _pixels = new Color[cells * cells];
        Image image = Raylib.GenImageColor(cells, cells, new Color(0, 0, 0, 0));
        _scene = Raylib.LoadTextureFromImage(image);
        Raylib.UnloadImage(image);
        Raylib.SetTextureFilter(_scene, TextureFilter.Point);
        Raylib.SetTextureWrap(_scene, TextureWrap.Clamp);
        _textureReady = true;

        _target = Raylib.LoadRenderTexture(cells, cells);
        Raylib.SetTextureFilter(_target.Texture, TextureFilter.Point);
        _targetReady = true;
    }

    static byte ToByte(float value) => (byte)(255f * Math.Clamp(value, 0f, 1f));

    static string Fill(string source) => source
        .Replace("__MAX_LIGHTS__", MaxLights.ToString(), StringComparison.Ordinal)
        .Replace("__MAX_STEPS__", MaxSteps.ToString(), StringComparison.Ordinal);

    const string March = """
        const float EXPOSURE = 3.5;
        const vec3 WALL = vec3(36.0 / 255.0, 40.0 / 255.0, 52.0 / 255.0);

        float chan(float value)
        {
            return floor(value * 255.0 + 0.5);
        }

        vec4 sampleCell(float x, float y)
        {
            vec2 uv = (vec2(x, y) + vec2(0.5)) / cells;
            return SAMPLE(uv);
        }

        float wedge(vec2 p, float x, float y, float base)
        {
            float a = atan(y - p.y, x - p.x) - base;
            return a - 6.2831853 * floor(a / 6.2831853 + 0.5);
        }

        float cover(vec2 p, vec2 cell)
        {
            float base = atan(cell.y + 0.5 - p.y, cell.x + 0.5 - p.x);
            float a = wedge(p, cell.x, cell.y, base);
            float b = wedge(p, cell.x + 1.0, cell.y, base);
            float c = wedge(p, cell.x, cell.y + 1.0, base);
            float d = wedge(p, cell.x + 1.0, cell.y + 1.0, base);
            float lo = min(min(a, b), min(c, d));
            float hi = max(max(a, b), max(c, d));
            return max(hi - lo, 0.0);
        }

        float sees(vec2 from, vec2 lightCell)
        {
            vec2 delta = lightCell - floor(from);
            float ax = abs(delta.x);
            float ay = abs(delta.y);
            if (ax < 1e-5 && ay < 1e-5)
            {
                return 1.0;
            }

            vec2 advance = vec2(delta.x > 0.0 ? 1.0 : -1.0, delta.y > 0.0 ? 1.0 : -1.0);
            vec2 tmax = vec2(ax > 1e-5 ? 0.5 / ax : 1e20, ay > 1e-5 ? 0.5 / ay : 1e20);
            vec2 tdelta = vec2(ax > 1e-5 ? 1.0 / ax : 1e20, ay > 1e-5 ? 1.0 / ay : 1e20);
            vec2 cell = floor(from);
            for (int i = 0; i < __MAX_STEPS__; i++)
            {
                if (tmax.x < tmax.y)
                {
                    cell.x += advance.x;
                    tmax.x += tdelta.x;
                }
                else
                {
                    cell.y += advance.y;
                    tmax.y += tdelta.y;
                }

                if (cell.x < 0.0 || cell.y < 0.0 || cell.x >= cells || cell.y >= cells)
                {
                    return 0.0;
                }

                if (abs(cell.x - lightCell.x) < 0.5 && abs(cell.y - lightCell.y) < 0.5)
                {
                    return 1.0;
                }

                vec4 hit = sampleCell(cell.x, cell.y);
                if (hit.a > 0.5 && hit.r + hit.g + hit.b <= 0.001)
                {
                    return 0.0;
                }
            }

            return 0.0;
        }

        vec3 tone(vec3 color)
        {
            return pow(max(color, vec3(0.0)), vec3(0.454545));
        }

        void main()
        {
            vec2 cell = floor(fragTexCoord * cells);
            cell = min(cell, vec2(cells - 1.0));
            vec4 self = sampleCell(cell.x, cell.y);
            if (self.a > 0.5 && self.r + self.g + self.b <= 0.001)
            {
                COLOR = vec4(WALL, 1.0);
                return;
            }

            vec3 sum = vec3(0.0);
            vec2 origin = cell + vec2(0.5);
            for (int i = 0; i < __MAX_LIGHTS__; i++)
            {
                if (float(i) >= lightCount)
                {
                    break;
                }

                vec4 item = LOOK(vec2((float(i) + 0.5) / __MAX_LIGHTS__.0, 0.5));
                vec2 lightCell = vec2(
                    chan(item.r) + chan(item.g) * 256.0,
                    chan(item.b) + chan(item.a) * 256.0);
                if (sees(origin, lightCell) < 0.5)
                {
                    continue;
                }

                vec4 ink = sampleCell(lightCell.x, lightCell.y);
                sum += ink.rgb * cover(origin, lightCell);
            }

            COLOR = vec4(clamp(tone(sum * EXPOSURE), 0.0, 1.0), 1.0);
        }
        """;

    static readonly string DesktopVertex = """
        #version 330
        in vec3 vertexPosition;
        in vec2 vertexTexCoord;
        in vec4 vertexColor;
        uniform mat4 mvp;
        out vec2 fragTexCoord;
        out vec4 fragColor;
        void main()
        {
            fragTexCoord = vertexTexCoord;
            fragColor = vertexColor;
            gl_Position = mvp * vec4(vertexPosition, 1.0);
        }
        """;

    static readonly string DesktopFragment = "#version 330\n" + Fill("""
        in vec2 fragTexCoord;
        in vec4 fragColor;
        out vec4 finalColor;
        uniform sampler2D texture0;
        uniform sampler2D lightList;
        uniform float lightCount;
        uniform float cells;
        #define SAMPLE(uv) texture(texture0, (uv))
        #define LOOK(uv) texture(lightList, (uv))
        #define COLOR finalColor

        """) + "\n" + Fill(March);

    static readonly string WebVertex = """
        #version 100
        precision mediump float;
        attribute vec3 vertexPosition;
        attribute vec2 vertexTexCoord;
        attribute vec4 vertexColor;
        uniform mat4 mvp;
        varying vec2 fragTexCoord;
        varying vec4 fragColor;
        void main()
        {
            fragTexCoord = vertexTexCoord;
            fragColor = vertexColor;
            gl_Position = mvp * vec4(vertexPosition, 1.0);
        }
        """;

    static readonly string WebFragment = "#version 100\n" + Fill("""
        precision highp float;
        varying vec2 fragTexCoord;
        varying vec4 fragColor;
        uniform sampler2D texture0;
        uniform sampler2D lightList;
        uniform float lightCount;
        uniform float cells;
        #define SAMPLE(uv) texture2D(texture0, (uv))
        #define LOOK(uv) texture2D(lightList, (uv))
        #define COLOR gl_FragColor

        """) + "\n" + Fill(March);
}
