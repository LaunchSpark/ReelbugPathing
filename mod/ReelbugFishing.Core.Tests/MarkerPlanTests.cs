using ReelbugFishing.Core;
using Xunit;

namespace ReelbugFishing.Core.Tests;

public class MarkerPlanTests
{
    private static Spot S(string key, string group = "G", float x = 0, float y = 0, string? set = null, string? attachTo = null,
        bool unreachable = false) =>
        new()
        {
            Key = key, Scene = key.Split('#')[0], Group = group, Kind = "water",
            Anchor = new[] { x, y },
            Variant = set == null && attachTo == null ? null : new Variant { Set = set ?? key, Label = "", AttachTo = attachTo },
            Unreachable = unreachable ? new Unreachable { Reason = "hidden", Note = "n" } : null,
        };

    // Positions come from the anchor so tests can place spots; "map" positions fail for scene "Unmapped".
    private static bool Pos(Spot s, out float x, out float y)
    {
        x = s.Anchor[0];
        y = s.Anchor[1];
        return s.Scene != "Unmapped";
    }

    private static IReadOnlyList<MarkerGroup> Plan(IEnumerable<Spot> spots, Func<Spot, bool?>? live = null, bool showUnreachable = false,
        Func<Spot, bool>? hasFish = null) =>
        MarkerPlan.Build(spots.ToList(), live ?? (_ => true), Pos, showUnreachable, mergeRadius: 0.5f, hasFish ?? (_ => true));

    private static string[] Keys(MarkerGroup g) => g.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray();

    [Fact]
    public void OneMarkerPerPlainSpot()
    {
        var m = Plan(new[] { S("A#0"), S("B#0", x: 5) });
        Assert.Equal(2, m.Count);
        Assert.All(m, g => Assert.Single(g.Spots));
    }

    [Fact]
    public void UnmappedOrUnplacedSpotHasNoMarker() =>
        Assert.Empty(Plan(new[] { S("Unmapped#0") }));

    [Fact]
    public void VariantPairShowsTheLiveMember()
    {
        var a = S("Aq#1", set: "aq");
        var b = S("Aq_festival#0", set: "aq", x: 1);
        var m = Plan(new[] { a, b }, s => s == b);
        Assert.Equal(new[] { "Aq_festival#0" }, Keys(m.Single()));
        Assert.Same(b, m.Single().Spots.Single());
    }

    [Fact]
    public void VariantPairUnknownShowsBothInOneMarker()
    {
        var a = S("Aq#1", set: "aq");
        var b = S("Aq_festival#0", set: "aq", x: 1);
        var m = Plan(new[] { a, b }, _ => null).Single();
        Assert.Equal(new[] { a, b }, m.Spots);
        Assert.Equal(a.Anchor[0], m.X);
    }

    [Fact]
    public void VariantPairAllFalseShowsNothing() =>
        Assert.Empty(Plan(new[] { S("Aq#1", set: "aq"), S("Aq_festival#0", set: "aq") }, _ => false));

    [Fact]
    public void SingleMemberSetShownWhenLiveOrUnknown()
    {
        var c = S("Lava#1", set: "challenge");
        Assert.Single(Plan(new[] { c }, _ => true));
        Assert.Single(Plan(new[] { c }, _ => null));
        Assert.Empty(Plan(new[] { c }, _ => false));
    }

    [Fact]
    public void AttachedVariantJoinsItsTargetOnlyWhileLive()
    {
        var main = S("Cave#1");
        var boss = S("Cave#0", attachTo: "Cave#1");
        var live = Plan(new[] { main, boss }, _ => true).Single();
        Assert.Equal(new[] { main, boss }, live.Spots);
        Assert.Equal(new[] { "Cave#0", "Cave#1" }, Keys(live));
        Assert.Equal(new[] { main }, Plan(new[] { main, boss }, s => s == boss ? false : true).Single().Spots);
        Assert.Equal(new[] { main }, Plan(new[] { main, boss }, s => s == boss ? null : true).Single().Spots);
    }

    [Fact]
    public void AttachedVariantWithoutVisibleTargetHasNoMarker() =>
        Assert.Empty(Plan(new[] { S("Cave#0", attachTo: "Cave#1") }));

    [Fact]
    public void SameSceneAndGroupWithinRadiusMerge()
    {
        var m = Plan(new[] { S("A#0"), S("A#1", x: 0.3f), S("A#2", x: 3f) });
        Assert.Equal(2, m.Count);
        var merged = m.Single(g => g.Keys.Count == 2);
        Assert.Equal(new[] { "A#0", "A#1" }, Keys(merged));
        Assert.Single(merged.Spots);  // identical odds: the panel gets one representative
    }

    [Fact]
    public void DifferentGroupNeverMerge() =>
        Assert.Equal(2, Plan(new[] { S("A#0"), S("A#1", group: "H") }).Count);

    [Fact]
    public void SameWaterSeenFromTwoScenesMerges()
    {
        // Verdania: Clover_01 and Clover_01b hold the same water object at the same map spot.
        var m = Plan(new[] { S("A#0"), S("B#1", x: 0.01f) });
        Assert.Equal(new[] { "A#0", "B#1" }, Keys(Assert.Single(m)));
    }

    [Fact]
    public void ScenesNeverMergeAOneOffAway()
    {
        var withItem = S("B#1", x: 0.01f);
        withItem.OneOff = new OneOff { Group = "Item", Chance = 10f, BoolId = "b", BoolScene = "B" };
        Assert.Equal(2, Plan(new[] { S("A#0"), withItem }).Count);
    }

    [Fact]
    public void UnreachableHiddenUnlessShown()
    {
        var u = S("A#1", x: 3, unreachable: true);
        Assert.Single(Plan(new[] { S("A#0"), u }));
        var shown = Plan(new[] { S("A#0"), u }, showUnreachable: true);
        Assert.Equal(2, shown.Count);
        Assert.True(shown.Single(g => g.Keys.Contains("A#1")).Unreachable);
        Assert.False(shown.Single(g => g.Keys.Contains("A#0")).Unreachable);
    }

    [Fact]
    public void UnreachableNeverMergesWithReachable()
    {
        var shown = Plan(new[] { S("A#0"), S("A#1", x: 0.1f, unreachable: true) }, showUnreachable: true);
        Assert.Equal(2, shown.Count);
    }

    [Fact]
    public void CombineStatusesOfAMarker()
    {
        var bright = new SpotStatus { PNew = 0.4 };
        var dull = new SpotStatus { Dull = true, BadgeLure = Lure.Lava };
        var pending = new SpotStatus { Pending = true };
        var c = MarkerPlan.Combine(new[] { dull, bright });
        Assert.Equal(0.4, c.PNew);
        Assert.False(c.Dull);
        Assert.Null(c.BadgeLure);
        var d = MarkerPlan.Combine(new[] { dull, new SpotStatus { Dull = true } });
        Assert.True(d.Dull);
        Assert.Equal(Lure.Lava, d.BadgeLure);
        Assert.True(MarkerPlan.Combine(new[] { dull, pending }).Pending);
        Assert.False(MarkerPlan.Combine(new[] { dull, pending }).Dull);
    }

    [Fact]
    public void SpotWithNoFishHasNoMarker()
    {
        var m = Plan(new[] { S("Spare#0", group: "No Reelbugs"), S("Lake#0", x: 5) }, hasFish: s => s.Group != "No Reelbugs");
        Assert.Equal(new[] { "Lake#0" }, Keys(m.Single()));
    }

    [Fact]
    public void VariantPairShowsOnlyTheMemberWithFishWhenStateUnknown()
    {
        var dry = S("Aq#1", group: "No Reelbugs", set: "aq");
        var wet = S("Aq_festival#0", set: "aq", x: 1);
        var m = Plan(new[] { dry, wet }, _ => null, hasFish: s => s.Group != "No Reelbugs");
        Assert.Same(wet, m.Single().Spots.Single());
    }

    [Fact]
    public void LiveMemberWithNoFishGivesNoMarker()
    {
        var dry = S("Aq#1", group: "No Reelbugs", set: "aq");
        var wet = S("Aq_festival#0", set: "aq", x: 1);
        Assert.Empty(Plan(new[] { dry, wet }, s => s == dry, hasFish: s => s.Group != "No Reelbugs"));
    }
}
