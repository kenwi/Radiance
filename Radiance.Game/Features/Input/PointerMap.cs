using System.Numerics;

namespace Radiance.Features.Input;

/// <summary>
/// Square field letterboxed inside the framebuffer. Cell (0, 0) is the top-left pixel of the cascade.
/// </summary>
public readonly record struct FieldFrame(float OriginX, float OriginY, float Size, int Cells, float Zoom = 1f, float PanX = 0f, float PanY = 0f)
{
    public float VisibleCells => Math.Max(4f, Cells / Math.Max(1f, Zoom));

    public float CellSize => Size / VisibleCells;

    public static FieldFrame Fit(
        int screenWidth,
        int screenHeight,
        int cells,
        float margin,
        float rightInset = 0f,
        float zoom = 1f,
        float panX = 0f,
        float panY = 0f)
    {
        float width = MathF.Max(1f, screenWidth - margin * 2f - rightInset);
        float height = MathF.Max(1f, screenHeight - margin * 2f);
        float size = MathF.Min(width, height);
        float originX = margin + (width - size) * 0.5f;
        return new FieldFrame(originX, (screenHeight - size) * 0.5f, size, cells, zoom, panX, panY);
    }

    /// <summary>Backing pixels to cascade coordinates. Inverse of a camera with this frame as its viewport.</summary>
    public Vector2 ToWorld(Vector2 backing)
    {
        float scale = CellSize;
        return new Vector2((backing.X - OriginX) / scale + PanX, (backing.Y - OriginY) / scale + PanY);
    }

    public Vector2 ToBacking(Vector2 world)
    {
        float scale = CellSize;
        return new Vector2(OriginX + (world.X - PanX) * scale, OriginY + (world.Y - PanY) * scale);
    }

    public bool Contains(Vector2 world)
        => world.X >= 0f && world.Y >= 0f && world.X < Cells && world.Y < Cells;

    /// <summary>
    /// Cell count for one cell per 2x2 pixels of the letterboxed field.
    /// An odd field rounds to the nearest count, and a tie rounds up.
    /// </summary>
    public static int HalfCells(int screenWidth, int screenHeight, float margin)
    {
        int inset = (int)MathF.Round(margin * 2f);
        int innerWidth = Math.Max(1, screenWidth - inset);
        int innerHeight = Math.Max(1, screenHeight - inset);
        int field = Math.Min(innerWidth, innerHeight);
        return Math.Max(1, (field + 1) / 2);
    }
}

/// <summary>
/// Maps a web pointer into framebuffer pixels before the field camera is applied.
/// </summary>
/// <remarks>
/// Raylib reports CSS pixels of the canvas. The web host multiplies by
/// <c>SetMouseScale(backing / css)</c>, which removes the letterbox scale. This type
/// covers the two cases that scale does not: a report that is still in CSS pixels, and a
/// report that still includes the canvas origin from <c>getBoundingClientRect</c>.
/// Origin is in the same space as the incoming report. Scale is backing/css, or 1 when
/// the host already scaled.
/// </remarks>
public readonly record struct PointerMetrics(float OriginX, float OriginY, float ScaleX, float ScaleY)
{
    public static PointerMetrics Identity { get; } = new(0f, 0f, 1f, 1f);

    public Vector2 ToBacking(Vector2 reported)
        => new((reported.X - OriginX) * ScaleX, (reported.Y - OriginY) * ScaleY);

    public static PointerMetrics ForWeb(
        int backingWidth,
        int backingHeight,
        int cssWidth,
        int cssHeight,
        float mouseScaleX,
        float mouseScaleY,
        float canvasOriginX = 0f,
        float canvasOriginY = 0f)
    {
        bool hostScaled = MathF.Abs(mouseScaleX - 1f) > 0.001f || MathF.Abs(mouseScaleY - 1f) > 0.001f;
        if (hostScaled || cssWidth <= 0 || cssHeight <= 0 || backingWidth <= 0 || backingHeight <= 0)
        {
            return new PointerMetrics(canvasOriginX, canvasOriginY, 1f, 1f);
        }

        return new PointerMetrics(
            canvasOriginX,
            canvasOriginY,
            backingWidth / (float)cssWidth,
            backingHeight / (float)cssHeight);
    }
}
