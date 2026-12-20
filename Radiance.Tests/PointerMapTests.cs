using System.Numerics;
using Radiance.Features.Input;
using Xunit;

namespace Radiance.Tests;

public class PointerMapTests
{
    [Fact]
    public void Field_letterbox_maps_the_centre_and_the_first_cell()
    {
        FieldFrame frame = FieldFrame.Fit(1280, 720, 64, 16f);
        Assert.Equal(688f, frame.Size);
        Assert.Equal(296f, frame.OriginX);
        Assert.Equal(16f, frame.OriginY);

        Vector2 centre = frame.ToWorld(new Vector2(640f, 360f));
        Assert.Equal(32f, centre.X, 3);
        Assert.Equal(32f, centre.Y, 3);

        Vector2 first = frame.ToBacking(new Vector2(0.5f, 0.5f));
        Vector2 roundTrip = frame.ToWorld(first);
        Assert.Equal(0.5f, roundTrip.X, 3);
        Assert.Equal(0.5f, roundTrip.Y, 3);
        Assert.False(frame.Contains(frame.ToWorld(new Vector2(10f, 360f))));
    }

    [Fact]
    public void Web_pointer_scales_css_pixels_when_the_host_did_not()
    {
        PointerMetrics metrics = PointerMetrics.ForWeb(1280, 720, 900, 506, mouseScaleX: 1f, mouseScaleY: 1f);
        Vector2 backing = metrics.ToBacking(new Vector2(225f, 253f));
        Assert.Equal(320f, backing.X, 2);
        Assert.Equal(360f, backing.Y, 2);
    }

    [Fact]
    public void Web_pointer_keeps_a_position_the_host_already_scaled()
    {
        PointerMetrics metrics = PointerMetrics.ForWeb(1280, 720, 900, 506, mouseScaleX: 1.422f, mouseScaleY: 1.423f);
        Vector2 backing = metrics.ToBacking(new Vector2(320f, 360f));
        Assert.Equal(320f, backing.X, 3);
        Assert.Equal(360f, backing.Y, 3);
    }

    [Fact]
    public void Web_pointer_removes_the_canvas_origin_before_scaling()
    {
        PointerMetrics metrics = PointerMetrics.ForWeb(
            1280, 720, 900, 506,
            mouseScaleX: 1f, mouseScaleY: 1f,
            canvasOriginX: 100f, canvasOriginY: 40f);
        Vector2 backing = metrics.ToBacking(new Vector2(325f, 293f));
        Assert.Equal(320f, backing.X, 2);
        Assert.Equal(360f, backing.Y, 2);
    }

    [Fact]
    public void Zoom_doubles_the_pixels_per_cell()
    {
        FieldFrame frame = FieldFrame.Fit(1280, 720, 64, 16f, zoom: 2f);
        Assert.Equal(32f, frame.VisibleCells);
        Assert.Equal(frame.Size / 32f, frame.CellSize);
    }
}
