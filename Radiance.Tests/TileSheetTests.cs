using Radiance.Features.TileLab;
using Xunit;

namespace Radiance.Tests;

public class TileSheetTests
{
    [Fact]
    public void The_floor_sheet_is_a_grid_of_sixteen_pixel_tiles()
    {
        Assert.Equal(17, TileSheet.Columns(272));
        Assert.Equal(29, TileSheet.Rows(464));
        Assert.Equal(493, TileSheet.Count(272, 464));
    }

    [Fact]
    public void Tiles_with_alpha_are_kept_in_the_catalog()
    {
        var rgba = new byte[32 * 32 * 4];
        rgba[(4 * 32 + 20) * 4 + 3] = 200;
        TileSlice[] tiles = TileSheet.CatalogFromRgba(32, 32, rgba);
        Assert.Equal(4, tiles.Length);
        Assert.True(tiles[1].HasAlpha);
        Assert.False(tiles[0].HasAlpha);
    }
}