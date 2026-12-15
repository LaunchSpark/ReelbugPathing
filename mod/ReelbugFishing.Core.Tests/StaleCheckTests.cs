using ReelbugFishing.Core;
using Xunit;

namespace ReelbugFishing.Core.Tests;

public class StaleCheckTests
{
    private static readonly List<GroupEntry> Snap = new()
    {
        new GroupEntry { Reelbug = "A", Weight = 1f },
        new GroupEntry { Reelbug = "B", Weight = 0.3f },
    };

    [Fact]
    public void EqualGroupsHaveNoDifferences() =>
        Assert.Empty(StaleCheck.Compare(Snap, new List<(string, float)> { ("A", 1f), ("B", 0.3f) }));

    [Fact]
    public void ChangedWeightIsReported()
    {
        var diffs = StaleCheck.Compare(Snap, new List<(string, float)> { ("A", 1f), ("B", 0.5f) });
        Assert.Single(diffs);
        Assert.Contains("B", diffs[0]);
    }

    [Fact]
    public void ReorderedOrRenamedEntryIsReported()
    {
        Assert.NotEmpty(StaleCheck.Compare(Snap, new List<(string, float)> { ("B", 0.3f), ("A", 1f) }));
        Assert.NotEmpty(StaleCheck.Compare(Snap, new List<(string, float)> { ("A", 1f), ("C", 0.3f) }));
    }

    [Fact]
    public void AddedOrRemovedEntryIsReported()
    {
        Assert.NotEmpty(StaleCheck.Compare(Snap, new List<(string, float)> { ("A", 1f) }));
        Assert.NotEmpty(StaleCheck.Compare(Snap, new List<(string, float)> { ("A", 1f), ("B", 0.3f), ("C", 1f) }));
    }

    [Fact]
    public void VersionDiffersOnUnityVersion()
    {
        var meta = new SnapshotMeta { GameBuild = "27374781", UnityVersion = "6000.0.61f1" };
        Assert.False(StaleCheck.VersionDiffers(meta, "6000.0.61f1", null));
        Assert.True(StaleCheck.VersionDiffers(meta, "6000.0.62f1", null));
        Assert.True(StaleCheck.VersionDiffers(meta, "6000.0.61f1", "27999999"));
        Assert.False(StaleCheck.VersionDiffers(meta, "6000.0.61f1", "27374781"));
    }
}
