using ReelbugFishing.Core;
using Xunit;

namespace ReelbugFishing.Core.Tests;

public class CursorReachTests
{
    [Fact]
    public void AtTheMapsLimitTheCursorReachesTheFarthestMarker()
    {
        // Gamorga: the map can't pan lower, and the basement markers sit below the cursor's usual floor.
        var (min, max) = CursorReach.Extend(-3f, 3f, atMinLimit: true, atMaxLimit: false, new[] { -4.2f, -3.5f, 1f });
        Assert.Equal(-4.2f, min);
        Assert.Equal(3f, max);
    }

    [Fact]
    public void WhileTheMapCanPanTheUsualBoundsStay()
    {
        var (min, max) = CursorReach.Extend(-3f, 3f, atMinLimit: false, atMaxLimit: false, new[] { -9f, 9f });
        Assert.Equal((-3f, 3f), (min, max));
    }

    [Fact]
    public void MarkersInsideTheBoundsNeverShrinkThem()
    {
        var (min, max) = CursorReach.Extend(-3f, 3f, atMinLimit: true, atMaxLimit: true, new[] { -1f, 2f });
        Assert.Equal((-3f, 3f), (min, max));
    }

    [Fact]
    public void BothEndsExtendAtBothLimits()
    {
        var (min, max) = CursorReach.Extend(-3f, 3f, atMinLimit: true, atMaxLimit: true, new[] { -5f, 4f });
        Assert.Equal((-5f, 4f), (min, max));
    }
}
