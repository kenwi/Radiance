using Radiance.Features.Input;
using Raylib_cs;

namespace Radiance.Features.Lighting;

/// <summary>
/// GPU lighting pass. One fragment per cell marches the same emission and opacity grid the CPU
/// cascade reads. Each free cell averages the first solid it hits over a fixed set of directions.
/// A wall is a solid with no emission, so a ray that meets it adds nothing. A light is a solid
/// that returns its own colour. This is the angular march from the radiance reference tracer,
/// run as a fragment shader, not the hierarchical cascade.
/// </summary>
public sealed class GpuRayMarch : IDisposable
{
    const int Cells = 64;

    readonly Color[] _pixels = new Color[Cells * Cells];
    Texture2D _scene;
    RenderTexture2D _target;
    Shader _shader;
    bool _shaderReady;
    bool _textureReady;
    bool _targetReady;

    public bool IsReady => _shaderReady;

    public string Failure { get; private set; } = "";

    public void Load(bool browser)
    {
        Image image = Raylib.GenImageColor(Cells, Cells, new Color(0, 0, 0, 0));
        _scene = Raylib.LoadTextureFromImage(image);
        Raylib.UnloadImage(image);
        Raylib.SetTextureFilter(_scene, TextureFilter.Point);
        Raylib.SetTextureWrap(_scene, TextureWrap.Clamp);
        _textureReady = true;

        // March one fragment per cell, then scale the result. A per-pixel march of the
        // letterboxed field is the same image and far too heavy for a software GL driver.
        _target = Raylib.LoadRenderTexture(Cells, Cells);
        Raylib.SetTextureFilter(_target.Texture, TextureFilter.Point);
        _targetReady = true;

        string vertex = browser ? WebVertex : DesktopVertex;
        string fragment = browser ? WebFragment : DesktopFragment;
        _shader = Raylib.LoadShaderFromMemory(vertex, fragment);
        _shaderReady = Raylib.IsShaderValid(_shader);
        if (!_shaderReady)
        {
            Failure = "shader did not compile";
        }
    }

    public void Upload(ReadOnlySpan<Rgb> emission, ReadOnlySpan<byte> opaque)
    {
        if (!_textureReady || emission.Length != Cells * Cells || opaque.Length != Cells * Cells)
        {
            return;
        }

        for (int x = 0; x < Cells; x++)
        {
            for (int y = 0; y < Cells; y++)
            {
                int index = x * Cells + y;
                Rgb color = emission[index];
                _pixels[y * Cells + x] = new Color
                {
                    R = ToByte(color.R),
                    G = ToByte(color.G),
                    B = ToByte(color.B),
                    A = opaque[index] == 0 ? (byte)0 : (byte)255,
                };
            }
        }

        Raylib.UpdateTexture(_scene, _pixels);
    }

    public void Draw(FieldFrame frame)
    {
        if (!_shaderReady || !_textureReady || !_targetReady)
        {
            return;
        }

        Raylib.BeginTextureMode(_target);
        Raylib.ClearBackground(new Color(0, 0, 0, 255));
        Raylib.BeginShaderMode(_shader);
        Raylib.DrawTexture(_scene, 0, 0, Color.White);
        Raylib.EndShaderMode();
        Raylib.EndTextureMode();

        // Render textures are stored bottom-up. A negative height reads them top-down.
        var source = new Rectangle(0f, 0f, Cells, -Cells);
        var dest = new Rectangle(frame.OriginX, frame.OriginY, frame.Size, frame.Size);
        Raylib.DrawTexturePro(_target.Texture, source, dest, System.Numerics.Vector2.Zero, 0f, Color.White);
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
    }

    static byte ToByte(float value) => (byte)(255f * Math.Clamp(value, 0f, 1f));

    const string March = """
        const float CELLS = 64.0;
        const float EXPOSURE = 18.0;
        const vec3 WALL = vec3(36.0 / 255.0, 40.0 / 255.0, 52.0 / 255.0);

        vec4 sampleCell(float x, float y)
        {
            vec2 uv = (vec2(x, y) + vec2(0.5)) / CELLS;
            return SAMPLE(uv);
        }

        vec3 march(vec2 origin, vec2 dir)
        {
            float ax = abs(dir.x);
            float ay = abs(dir.y);
            vec2 cell = floor(origin);
            vec2 advance = vec2(dir.x > 0.0 ? 1.0 : -1.0, dir.y > 0.0 ? 1.0 : -1.0);
            vec2 delta = vec2(ax > 1e-5 ? 1.0 / ax : 1e20, ay > 1e-5 ? 1.0 / ay : 1e20);
            vec2 frac = origin - cell;
            vec2 tmax;
            tmax.x = ax > 1e-5 ? ((dir.x > 0.0 ? (1.0 - frac.x) : frac.x) / ax) : 1e20;
            tmax.y = ay > 1e-5 ? ((dir.y > 0.0 ? (1.0 - frac.y) : frac.y) / ay) : 1e20;

            for (int i = 0; i < 64; i++)
            {
                if (tmax.x < tmax.y)
                {
                    cell.x += advance.x;
                    tmax.x += delta.x;
                }
                else
                {
                    cell.y += advance.y;
                    tmax.y += delta.y;
                }

                if (cell.x < 0.0 || cell.y < 0.0 || cell.x >= CELLS || cell.y >= CELLS)
                {
                    return vec3(0.0);
                }

                vec4 hit = sampleCell(cell.x, cell.y);
                if (hit.a > 0.5)
                {
                    return hit.rgb;
                }
            }

            return vec3(0.0);
        }

        vec3 tone(vec3 color)
        {
            return pow(max(color, vec3(0.0)), vec3(0.454545));
        }

        void main()
        {
            vec2 cell = floor(fragTexCoord * CELLS);
            cell = min(cell, vec2(CELLS - 1.0));
            vec4 self = sampleCell(cell.x, cell.y);
            if (self.a > 0.5)
            {
                float emitted = self.r + self.g + self.b;
                COLOR = vec4(emitted > 0.001 ? self.rgb : WALL, 1.0);
                return;
            }

            vec3 sum = vec3(0.0);
            vec2 origin = cell + vec2(0.5);
            for (int i = 0; i < 48; i++)
            {
                float theta = (float(i) + 0.5) * 6.2831853 / 48.0;
                vec2 dir = vec2(cos(theta), sin(theta));
                sum += march(origin, dir);
            }

            COLOR = vec4(clamp(tone((sum / 48.0) * EXPOSURE), 0.0, 1.0), 1.0);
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

    static readonly string DesktopFragment = "#version 330\n" + """
        in vec2 fragTexCoord;
        in vec4 fragColor;
        out vec4 finalColor;
        uniform sampler2D texture0;
        #define SAMPLE(uv) texture(texture0, (uv))
        #define COLOR finalColor

        """ + "\n" + March;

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

    static readonly string WebFragment = "#version 100\n" + """
        precision highp float;
        varying vec2 fragTexCoord;
        varying vec4 fragColor;
        uniform sampler2D texture0;
        #define SAMPLE(uv) texture2D(texture0, (uv))
        #define COLOR gl_FragColor

        """ + "\n" + March;
}
