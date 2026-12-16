using ReelbugFishing.Core;
using Xunit;

namespace ReelbugFishing.Core.Tests;

public class SnapshotTests
{
    [Fact]
    public void UnreachableSpotsCarryReason()
    {
        Assert.Equal(263, TestData.Snapshot.Spots.Count);
        Assert.All(TestData.Snapshot.Spots.Where(s => !s.IsReachable),
            s => Assert.False(string.IsNullOrWhiteSpace(s.Unreachable.Reason)));
        // Real entries are suspected for now; a fixture exercises deserialization too.
        var fixture = Snapshot.Parse("{\"spots\":[{\"unreachable\":{\"reason\":\"hidden\",\"note\":\"No surface\"}},{\"unreachable\":null},{}]}");
        Assert.False(fixture.Spots[0].IsReachable);
        Assert.Equal("hidden", fixture.Spots[0].Unreachable.Reason);
        Assert.Equal("No surface", fixture.Spots[0].Unreachable.Note);
        Assert.True(fixture.Spots[1].IsReachable);
        Assert.True(fixture.Spots[2].IsReachable);
    }

    [Fact]
    public void SnapshotLoads()
    {
        var s = TestData.Snapshot;
        Assert.Equal(263, s.Spots.Count);
        Assert.Equal("27374781", s.Meta.GameBuild);
        Assert.Equal("6000.0.61f1", s.Meta.UnityVersion);
        Assert.All(s.Spots, sp => Assert.True(s.Groups.ContainsKey(sp.Group), sp.Key));
        Assert.All(s.Spots, sp => Assert.True(sp.SceneSize[0] > 0 && sp.SceneSize[1] > 0, sp.Key));
        Assert.All(s.Spots, sp => Assert.Equal(2, sp.Anchor.Length));
    }

    [Fact]
    public void WaterXHoldsTheAnchor()
    {
        var spots = TestData.Snapshot.Spots;
        Assert.All(spots.Where(s => s.WaterX != null), s =>
        {
            Assert.True(s.WaterX[0] < s.WaterX[1], s.Key);
            Assert.InRange(s.Anchor[0], s.WaterX[0], s.WaterX[1]);
        });
        // Gamorga's left open sea starts beyond the room's left edge.
        Assert.Equal(0f, spots.Single(s => s.Key == "Bay_Island#0").WaterX[0]);
    }

    [Fact]
    public void SpotKeysAreUnique() =>
        Assert.Equal(TestData.Snapshot.Spots.Count, TestData.Snapshot.Spots.Select(s => s.Key).Distinct().Count());

    [Fact]
    public void ElevenOneOffSpots()
    {
        var ones = TestData.Snapshot.Spots.Where(s => s.OneOff != null).ToList();
        Assert.Equal(11, ones.Count);
        var forge = ones.Single(s => s.Key == "Room_Forge#0").OneOff;
        Assert.Equal("Item Beast Shard", forge.Group);
        Assert.Equal(10f, forge.Chance);
        Assert.Equal("Lava Box", forge.BoolId);
        Assert.Equal("Room_Forge", forge.BoolScene);
    }

    [Fact]
    public void RequiredLureParses()
    {
        var rb = TestData.Snapshot.Reelbugs;
        Assert.Null(rb.Values.First(r => r.Name == "Engel").RequiredLure);
        Assert.Equal(Lure.Lifeblood, rb.Values.First(r => r.Name == "Plasmamor").RequiredLure);
        Assert.True(rb.Values.First(r => r.Name == "Engel").IsSpecies);
        Assert.Equal("Reelbug Angel", rb.Values.First(r => r.Name == "Engel").Collectible);
    }

    [Fact]
    public void SubSceneSpotIsPlacedInItsBaseScene()
    {
        var fest = TestData.Snapshot.Spots.Single(s => s.Key == "Aqueduct_05_festival#0");
        Assert.Equal("Aqueduct_05", fest.Scene);
        Assert.Equal("Aqueduct_05_festival", fest.SourceScene);
    }

    [Fact]
    public void VariantsParse()
    {
        var spots = TestData.Snapshot.Spots.ToDictionary(s => s.Key);
        var boss = spots["Bay_Cave_10#0"].Variant;
        Assert.Equal("bay_cave_10", boss.Set);
        Assert.Equal(Lure.Lifeblood, boss.Lure);
        Assert.Equal("Bay_Cave_10#1", boss.AttachTo);
        Assert.Equal("all", boss.Condition.Kind);
        Assert.Equal("encounteredBlueAngel", boss.Condition.Conditions[0].Field);
        Assert.False(boss.Condition.Conditions[0].EqualsValue);

        var noFlea = spots["Aqueduct_05#1"].Variant.Condition;
        Assert.Equal("not", noFlea.Kind);
        var loc = noFlea.Condition.Conditions[0];
        Assert.Equal(("playerDataInt", "CaravanTroupeLocation", "==", 3), (loc.Kind, loc.Field, loc.Op, loc.Value));

        Assert.Equal("never", spots["Bone_East_LavaChallenge#1"].Variant.Condition.Kind);
        Assert.Null(spots["Bay_Cave_10#1"].Variant);
    }

    [Fact]
    public void DataSourceExposesTheSnapshot()
    {
        var src = TestData.Source;
        Assert.Equal(263, src.Spots.Count);
        Assert.Equal(TestData.Snapshot.Groups.Count, src.Groups.Count);
        Assert.Equal("27374781", src.Meta.GameBuild);
    }
}
