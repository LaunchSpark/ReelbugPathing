using System.Diagnostics;
using Newtonsoft.Json.Linq;
using ReelbugFishing.Core;
using Xunit;
using Xunit.Abstractions;

namespace ReelbugFishing.Core.Tests;

public class OddsEngineTests
{
    private readonly ITestOutputHelper _out;

    public OddsEngineTests(ITestOutputHelper output)
    {
        _out = output;
    }

    private static readonly Lazy<OddsEngine> Precomputed = new(() =>
    {
        var e = new OddsEngine(TestData.Source);
        e.PrecomputeLifeblood();
        return e;
    });

    private static double Get(IReadOnlyDictionary<string, double> d, string id) => d.TryGetValue(id, out var p) ? p : 0.0;

    private static Dictionary<string, double> GoldenTable(JToken t) =>
        t.ToObject<Dictionary<string, double>>()!;

    [Fact]
    public void BasicAndLavaMatchGoldenExactly()
    {
        var e = new OddsEngine(TestData.Source);
        foreach (var g in (JObject)TestData.Golden["groups"]!)
        {
            foreach (var lure in new[] { Lure.Basic, Lure.Lava })
            {
                var golden = GoldenTable(g.Value![lure.ToString()]!);
                var mine = e.FirstCatch(g.Key, lure);
                Assert.NotNull(mine);
                foreach (var id in golden.Keys.Union(mine.Keys))
                    Assert.True(Math.Abs(Get(golden, id) - Get(mine, id)) < 1e-9, $"{g.Key} {lure} {id}: {Get(golden, id)} vs {Get(mine, id)}");
            }
        }
    }

    [Fact]
    public void LifebloodWithinHalfPoint()
    {
        var sw = Stopwatch.StartNew();
        var e = Precomputed.Value;
        _out.WriteLine($"PrecomputeLifeblood: {sw.ElapsedMilliseconds} ms (or cached)");
        int checkedGroups = 0;
        foreach (var g in (JObject)TestData.Golden["groups"]!)
        {
            if (g.Value!["Lifeblood"] is not JObject lb) continue;
            checkedGroups++;
            var golden = GoldenTable(lb);
            var mine = e.FirstCatch(g.Key, Lure.Lifeblood)!;
            foreach (var id in golden.Keys.Union(mine.Keys))
                Assert.True(Math.Abs(Get(golden, id) - Get(mine, id)) <= 0.005, $"{g.Key} {id}: {Get(golden, id):F4} vs {Get(mine, id):F4}");
        }
        Assert.Equal(15, checkedGroups);
    }

    [Fact]
    public void LifebloodRollsPerCatchWithinTenth()
    {
        var e = Precomputed.Value;
        foreach (var g in (JObject)TestData.Golden["lifebloodRollsPerCatch"]!)
        {
            double mine = e.LifebloodRollsPerCatch(g.Key)!.Value;
            Assert.True(Math.Abs((double)g.Value! - mine) <= 0.1, $"{g.Key}: {(double)g.Value!:F3} vs {mine:F3}");
        }
    }

    [Fact]
    public void OneOffSpotsMatchGolden()
    {
        var e = new OddsEngine(TestData.Source);
        var spots = TestData.Snapshot.Spots.ToDictionary(s => s.Key);
        foreach (var s in (JObject)TestData.Golden["oneOffSpots"]!)
        {
            var spot = spots[s.Key];
            var lure = spot.IsLava ? Lure.Lava : Lure.Basic;
            var golden = GoldenTable(s.Value![lure.ToString()]!);
            var mine = e.SpotOdds(spot, lure, oneOffPending: true)!;
            foreach (var id in golden.Keys.Union(mine.Keys))
                Assert.True(Math.Abs(Get(golden, id) - Get(mine, id)) < 1e-9, $"{s.Key} {id}");
        }
    }

    [Fact]
    public void OneOffDoneIsPlainGroup()
    {
        var e = new OddsEngine(TestData.Source);
        foreach (var spot in TestData.Snapshot.Spots.Where(s => s.OneOff != null))
        {
            var lure = spot.IsLava ? Lure.Lava : Lure.Basic;
            Assert.Equal(e.FirstCatch(spot.Group, lure), e.SpotOdds(spot, lure, oneOffPending: false));
        }
    }

    [Fact]
    public void OneOffChanceIsFloorOver99()
    {
        var e = new OddsEngine(TestData.Source);
        var forge = TestData.Snapshot.Spots.Single(s => s.Key == "Room_Forge#0");
        Assert.Equal(10.0 / 99, e.OneOffChance(forge)!.Value, 12);
        Assert.Null(e.OneOffChance(TestData.Snapshot.Spots.First(s => s.OneOff == null)));
    }

    [Fact]
    public void LifebloodSpotOddsIgnoreOneOff()
    {
        var rb = new JObject { ["J"] = Synthetic.Reelbug("J", behaviour: "Junk", species: false), ["L"] = Synthetic.Reelbug("L", "Lifeblood"), ["I"] = Synthetic.Reelbug("I", behaviour: "Item", species: false) };
        var groups = new JObject { ["G"] = Synthetic.Group(("J", 3), ("L", 1)), ["One"] = Synthetic.Group(("I", 1)) };
        var spot = Synthetic.Spot("S#0", "G", oneOff: new JObject { ["group"] = "One", ["chance"] = 99f, ["boolId"] = "x", ["boolScene"] = "S" });
        var src = Synthetic.Source(rb, groups, spot);
        var e = new OddsEngine(src, lifebloodSims: 2000);
        e.PrecomputeLifeblood();
        var d = e.SpotOdds(src.Spots[0], Lure.Lifeblood, oneOffPending: true)!;
        Assert.Equal(1.0, Get(d, "L"), 9);
        Assert.Equal(0.0, Get(d, "I"));
    }

    [Fact]
    public void LavaFieldsRightChaskIsZero()
    {
        var d = new OddsEngine(TestData.Source).FirstCatch("Lava Fields Right", Lure.Lava)!;
        Assert.Equal(0.0, Get(d, TestData.ReelbugId("Chask")));
        Assert.Equal(0.3846, Get(d, TestData.ReelbugId("Shardfin")), 4);
    }

    [Fact]
    public void BayKelpEastBasicLaomaGetsSlack() =>
        Assert.Equal(0.4687, Get(new OddsEngine(TestData.Source).FirstCatch("Bay Kelp East", Lure.Basic)!, TestData.ReelbugId("Laoma")), 4);

    [Fact]
    public void SingleEntryGroupIsCertain()
    {
        var rb = new JObject { ["A"] = Synthetic.Reelbug("A") };
        var src = Synthetic.Source(rb, new JObject { ["G"] = Synthetic.Group(("A", 0f)) });
        Assert.Equal(1.0, new OddsEngine(src).FirstCatch("G", Lure.Basic)!["A"]);
    }

    [Fact]
    public void EveryTableSumsToOne()
    {
        var e = new OddsEngine(TestData.Source);
        foreach (var g in TestData.Snapshot.Groups.Keys)
            foreach (var lure in new[] { Lure.Basic, Lure.Lava })
                Assert.True(Math.Abs(e.FirstCatch(g, lure)!.Values.Sum() - 1) < 1e-9, $"{g} {lure}");
        foreach (var spot in TestData.Snapshot.Spots.Where(s => s.OneOff != null))
            Assert.True(Math.Abs(e.SpotOdds(spot, spot.IsLava ? Lure.Lava : Lure.Basic, true)!.Values.Sum() - 1) < 1e-9, spot.Key);
    }

    [Fact]
    public void LifebloodNotReadyReturnsNull()
    {
        var e = new OddsEngine(TestData.Source);
        Assert.Null(e.FirstCatch("Bay Kelp East", Lure.Lifeblood));
        Assert.Null(e.LifebloodRollsPerCatch("Bay Kelp East"));
    }

    [Fact]
    public void LifebloodInPoolWithoutLifebloodFishCatchesNothing()
    {
        var e = new OddsEngine(TestData.Source);
        Assert.False(e.HasLifebloodFish("Lava Fields Right"));
        Assert.Empty(e.FirstCatch("Lava Fields Right", Lure.Lifeblood)!);
    }

    [Fact]
    public void MissingGroupGivesNull()
    {
        var e = new OddsEngine(TestData.Source);
        Assert.Null(e.FirstCatch("No Such Group", Lure.Basic));
        Assert.False(e.HasLifebloodFish("No Such Group"));
    }

    [Fact]
    public void NoReelbugsGroupsNothingBites()
    {
        var e = new OddsEngine(TestData.Source);
        Assert.True(e.NothingBites("No Reelbugs"));
        Assert.False(e.NothingBites("Bay Kelp East"));
        Assert.Contains(TestData.Snapshot.Spots, s => s.Group == "No Reelbugs");
    }

    [Fact]
    public void HasLifebloodFish()
    {
        var e = new OddsEngine(TestData.Source);
        Assert.True(e.HasLifebloodFish("Bay Kelp East"));
        Assert.Equal(15, TestData.Snapshot.Groups.Keys.Count(e.HasLifebloodFish));
    }
}
