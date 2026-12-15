using ReelbugFishing.Core;
using Xunit;

namespace ReelbugFishing.Core.Tests;

public class SuperCycleTests
{
    [Theory]
    [InlineData(0, false, true, SuperAction.RunOriginal)]
    [InlineData(1, false, true, SuperAction.RunOriginal)]
    [InlineData(2, false, true, SuperAction.EnterFishing)]
    [InlineData(2, false, false, SuperAction.RunOriginal)]
    [InlineData(2, true, true, SuperAction.ExitFishing)]
    [InlineData(0, true, false, SuperAction.ExitFishing)]
    public void Decide(int state, bool active, bool cycle, SuperAction expected) =>
        Assert.Equal(expected, SuperCycle.Decide(state, active, cycle));
}
