using ReelbugFishing.Core;
using Xunit;

namespace ReelbugFishing.Core.Tests;

public class MapPlacementTests
{
    [Fact]
    public void WaterReachingPastThePictureCentresOnTheDrawnPart()
    {
        // Gamorga's left water runs from the room's left edge (29.14) to 33.07; the picture starts at 31.30.
        Assert.True(MapPlacement.MiddleOfDrawn(29.14f, 33.07f, 31.30f, 38.23f, out var x));
        Assert.Equal(32.185f, x, 3);
    }

    [Fact]
    public void WaterInsideThePictureKeepsItsMiddle()
    {
        Assert.True(MapPlacement.MiddleOfDrawn(33f, 35f, 31.30f, 38.23f, out var x));
        Assert.Equal(34f, x, 3);
    }

    [Fact]
    public void EndsGivenRightToLeftWorkTheSame()
    {
        Assert.True(MapPlacement.MiddleOfDrawn(33.07f, 29.14f, 31.30f, 38.23f, out var x));
        Assert.Equal(32.185f, x, 3);
    }

    [Fact]
    public void WaterOutsideThePictureIsNotNarrowed()
    {
        Assert.False(MapPlacement.MiddleOfDrawn(20f, 25f, 31.30f, 38.23f, out _));
    }
}
