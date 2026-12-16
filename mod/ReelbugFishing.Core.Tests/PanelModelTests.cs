using Newtonsoft.Json.Linq;
using ReelbugFishing.Core;
using Xunit;

namespace ReelbugFishing.Core.Tests;

public class PanelModelTests
{
    private static readonly Lazy<OddsEngine> Engine = new(() =>
    {
        var e = new OddsEngine(TestData.Source);
        e.PrecomputeLifeblood();
        return e;
    });

    private static Spot SpotOf(string key) => TestData.Snapshot.Spots.Single(s => s.Key == key);

    private static PlayerProgress Progress(bool oneOffPending = true, params Lure[] owned) =>
        new(new HashSet<string>(), new HashSet<Lure>(owned), _ => oneOffPending);

    private static PlayerProgress Caught(params string[] names) =>
        new(new HashSet<string>(names.Select(n => TestData.Snapshot.Reelbugs[TestData.ReelbugId(n)].Collectible)),
            new HashSet<Lure> { Lure.Lava, Lure.Lifeblood }, _ => true);

    [Fact]
    public void RowsSumToOneForEverySpotAndLure()
    {
        foreach (var spot in TestData.Snapshot.Spots)
        {
            var m = PanelModel.Build(new[] { spot }, Engine.Value, Progress(true, Lure.Lava, Lure.Lifeblood), false);
            foreach (var sec in m.Sections.Where(s => !s.Calculating && s.Rows.Count > 0))
                Assert.True(Math.Abs(sec.Rows.Sum(r => r.Probability) - 1) < 1e-9, $"{spot.Key} {sec.Lure}: {sec.Rows.Sum(r => r.Probability)}");
        }
    }

    [Fact]
    public void UncaughtFirstThenCaughtThenJunkThenOneOff()
    {
        var spot = SpotOf("Greymoor_15#0");  // has a one-off; Greymoor Craw
        var m = PanelModel.Build(new[] { spot }, Engine.Value, Caught("Squarb"), false);
        var rows = m.Sections[0].Rows;
        var kinds = rows.Select(r => r.Kind).ToList();
        Assert.Equal(RowKind.OneOff, kinds[^1]);
        Assert.Equal(RowKind.Junk, kinds[^2]);
        var species = rows.Where(r => r.Kind == RowKind.Species).ToList();
        int firstCaught = species.FindIndex(r => r.Caught);
        Assert.True(firstCaught > 0);
        Assert.All(species.Skip(firstCaught), r => Assert.True(r.Caught));
        Assert.Equal(species.Take(firstCaught).OrderByDescending(r => r.Probability).Select(r => r.ReelbugId), species.Take(firstCaught).Select(r => r.ReelbugId));
        Assert.Equal(TestData.ReelbugId("Squarb"), species[firstCaught].ReelbugId);
    }

    [Fact]
    public void PendingOneOffRowEqualsOneOffChance()
    {
        var spot = SpotOf("Greymoor_15#0");
        var row = PanelModel.Build(new[] { spot }, Engine.Value, Progress(), false).Sections[0].Rows.Single(r => r.Kind == RowKind.OneOff);
        Assert.Equal(Engine.Value.OneOffChance(spot)!.Value, row.Probability, 12);
        Assert.Equal("Rosary String Frayed", row.ReelbugId);
    }

    [Fact]
    public void DoneOneOffHasNoRow() =>
        Assert.DoesNotContain(PanelModel.Build(new[] { SpotOf("Greymoor_15#0") }, Engine.Value, Progress(false), false)
            .Sections[0].Rows, r => r.Kind == RowKind.OneOff);

    [Fact]
    public void LargePoolNeverDepletes()
    {
        var m = PanelModel.Build(new[] { SpotOf("Bone_East_14b#1") }, Engine.Value, Progress(), false);
        Assert.True(m.NeverDepletes);
        Assert.Null(m.BitesPerRest);
    }

    [Fact]
    public void SmallPoolStock()
    {
        var src = Synthetic.Source(new JObject { ["A"] = Synthetic.Reelbug("A") }, new JObject { ["G"] = Synthetic.Group(("A", 1)) },
            Synthetic.Spot("S#0", "G", poolWidth: 10f), Synthetic.Spot("T#0", "G", poolWidth: null), Synthetic.Spot("U#0", "G", poolWidth: 2f));
        var e = new OddsEngine(src);
        Assert.Equal(6, PanelModel.Build(new[] { src.Spots[0] }, e, Progress(), false).BitesPerRest);
        var none = PanelModel.Build(new[] { src.Spots[1] }, e, Progress(), false);
        Assert.Null(none.BitesPerRest);
        Assert.False(none.NeverDepletes);
        Assert.Equal(2, PanelModel.Build(new[] { src.Spots[2] }, e, Progress(), false).BitesPerRest);  // width clamps to 5
        Assert.Equal((false, (int?)null), PanelModel.Stock(null));
    }

    [Fact]
    public void NothingBitesPanel()
    {
        var m = PanelModel.Build(new[] { TestData.Snapshot.Spots.First(s => s.Group == "No Reelbugs") }, Engine.Value, Progress(), false);
        Assert.True(m.NothingBites);
        Assert.Empty(m.Sections);
        Assert.Equal(0, m.PNew);
    }

    [Fact]
    public void MissingGroupGivesNoDataPanel()
    {
        var src = Synthetic.Source(new JObject(), new JObject(), Synthetic.Spot("Gone#0", "Missing"));
        var m = PanelModel.Build(new[] { src.Spots[0] }, new OddsEngine(src), Progress(), false);
        Assert.True(m.NoData);
        Assert.Empty(m.Sections);
    }

    [Fact]
    public void LifebloodNotReadyShowsCalculating()
    {
        var cold = new OddsEngine(TestData.Source);
        var m = PanelModel.Build(new[] { SpotOf("Bay_Cave_10#1") }, cold, Progress(true, Lure.Lifeblood), false);
        Assert.Equal(new[] { Lure.Basic, Lure.Lifeblood }, m.Sections.Select(s => s.Lure));
        Assert.True(m.Sections[1].Calculating);
        Assert.Empty(m.Sections[1].Rows);
        Assert.False(m.Sections[0].Calculating);
    }

    [Fact]
    public void LifebloodSectionHasRollsPerCatch()
    {
        var m = PanelModel.Build(new[] { SpotOf("Bay_Cave_10#1") }, Engine.Value, Progress(true, Lure.Lifeblood), false);
        var lb = m.Sections.Single(s => s.Lure == Lure.Lifeblood);
        Assert.True(lb.LureOwned);
        Assert.NotNull(lb.RollsPerCatch);
        Assert.All(m.Sections.Where(s => s.Lure != Lure.Lifeblood), s => Assert.Null(s.RollsPerCatch));
    }

    [Fact]
    public void UnownedLureSectionIsMarked()
    {
        var m = PanelModel.Build(new[] { SpotOf("Bone_East_14b#1") }, Engine.Value, Progress(), false);
        Assert.Equal(Lure.Lava, m.Sections.Single().Lure);
        Assert.False(m.Sections.Single().LureOwned);
    }

    [Fact]
    public void NoLifebloodFishMeansNoLifebloodSection() =>
        Assert.DoesNotContain(PanelModel.Build(new[] { SpotOf("Greymoor_15#0") }, Engine.Value, Progress(true, Lure.Lifeblood), false).Sections,
            s => s.Lure == Lure.Lifeblood);

    [Fact]
    public void LifebloodSectionHasNoOneOffRow()
    {
        // No spot in this build has both a one-off and Lifeblood fish, so build one.
        var src = Synthetic.Source(
            new JObject { ["A"] = Synthetic.Reelbug("A"), ["L"] = Synthetic.Reelbug("L", "Lifeblood"), ["I"] = Synthetic.Reelbug("I", behaviour: "Item", species: false) },
            new JObject { ["G"] = Synthetic.Group(("A", 1), ("L", 1)), ["One"] = Synthetic.Group(("I", 1)) },
            Synthetic.Spot("S#0", "G", oneOff: new JObject { ["group"] = "One", ["chance"] = 20f, ["boolId"] = "x", ["boolScene"] = "S" }));
        var e = new OddsEngine(src, lifebloodSims: 2000);
        e.PrecomputeLifeblood();
        var m = PanelModel.Build(new[] { src.Spots[0] }, e, Progress(true, Lure.Lifeblood), false);
        Assert.DoesNotContain(m.Sections.Single(x => x.Lure == Lure.Lifeblood).Rows, r => r.Kind == RowKind.OneOff);
        Assert.Contains(m.Sections.Single(x => x.Lure == Lure.Basic).Rows, r => r.Kind == RowKind.OneOff);
    }

    [Fact]
    public void UnknownVariantPairGivesLabelledSections()
    {
        var pair = new[] { SpotOf("Aqueduct_05#1"), SpotOf("Aqueduct_05_festival#0") };
        var m = PanelModel.Build(pair, Engine.Value, Progress(), false);
        Assert.Equal(2, m.Sections.Count);
        Assert.All(m.Sections, s => Assert.True(s.ConditionUnknown));
    }

    [Fact]
    public void AttachedVariantAddsKnownSection()
    {
        var m = PanelModel.Build(new[] { SpotOf("Bay_Cave_10#1"), SpotOf("Bay_Cave_10#0") }, Engine.Value, Progress(true, Lure.Lifeblood), false);
        Assert.Equal(new[] { Lure.Basic, Lure.Lifeblood, Lure.Lifeblood }, m.Sections.Select(s => s.Lure));
        var boss = m.Sections[2];
        Assert.All(m.Sections, s => Assert.False(s.ConditionUnknown));
        Assert.Equal("Boss Blue Angel", boss.Rows.Single().ReelbugIds[0]);  // the boss catch is not a species: junk row, drawn with its icon
        Assert.Equal("Bay Kelp Deep", m.Group);
    }

    [Fact]
    public void StaleFlagIsPassedThrough()
    {
        Assert.True(PanelModel.Build(new[] { SpotOf("Greymoor_15#0") }, Engine.Value, Progress(), true).Stale);
        Assert.False(PanelModel.Build(new[] { SpotOf("Greymoor_15#0") }, Engine.Value, Progress(), false).Stale);
        var src = Synthetic.Source(new JObject(), new JObject(), Synthetic.Spot("Gone#0", "Missing"));
        Assert.True(PanelModel.Build(new[] { src.Spots[0] }, new OddsEngine(src), Progress(), true).Stale);
    }

    [Fact]
    public void HeaderCarriesZoneAndGroup()
    {
        var spot = SpotOf("Greymoor_15#0");
        var m = PanelModel.Build(new[] { spot }, Engine.Value, Progress(), false);
        Assert.Equal(spot.MapZone, m.MapZone);
        Assert.Equal(spot.Group, m.Group);
    }

    [Fact]
    public void JunkRowListsJunkOutcomesByProbability()
    {
        var junk = PanelModel.Build(new[] { SpotOf("Greymoor_15#0") }, Engine.Value, Progress(), false)
            .Sections[0].Rows.Single(r => r.Kind == RowKind.Junk);
        Assert.Null(junk.ReelbugId);
        Assert.NotEmpty(junk.ReelbugIds);
        Assert.All(junk.ReelbugIds, id => Assert.False(TestData.Snapshot.Reelbugs[id].IsSpecies));
        Assert.DoesNotContain("Rosary String Frayed", junk.ReelbugIds);  // the one-off has its own row
        var odds = Engine.Value.SpotOdds(SpotOf("Greymoor_15#0"), Lure.Basic, true)!;
        var p = junk.ReelbugIds.Select(id => odds[id]).ToList();
        Assert.Equal(p.OrderByDescending(x => x), p);
    }

    [Fact]
    public void ModelHasNoDisplayText()
    {
        static IEnumerable<string> StringMembers(Type t) =>
            t.GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static)
                .Where(f => f.FieldType == typeof(string)).Select(f => f.Name)
            .Concat(t.GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static)
                .Where(pr => pr.PropertyType == typeof(string)).Select(pr => pr.Name));
        var names = new[] { typeof(PanelModel), typeof(PanelSection), typeof(PanelRow) }.SelectMany(StringMembers).OrderBy(n => n).ToArray();
        Assert.Equal(new[] { "Group", "MapZone", "ReelbugId" }, names);
        Assert.DoesNotContain(typeof(PanelModel).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static), f => f.IsLiteral);
        Assert.Equal(typeof(Unreachable), typeof(PanelModel).GetField("Unreachable")!.FieldType);
        Assert.Equal(new[] { "Note", "Reason" }, StringMembers(typeof(Unreachable)).OrderBy(n => n));
    }

    [Fact]
    public void UnreachableSpotSetsUnreachable()
    {
        var src = Synthetic.Source(
            new JObject { ["A"] = Synthetic.Reelbug("A") },
            new JObject { ["G"] = Synthetic.Group(("A", 1)) },
            Synthetic.Spot("S#0", "G"), Synthetic.Spot("S#1", "G"), Synthetic.Spot("S#2", "G"));
        var e = new OddsEngine(src);
        Assert.Null(PanelModel.Build(src.Spots, e, Progress(), false).Unreachable);
        src.Spots[1].Unreachable = new Unreachable { Reason = "hidden", Note = "No surface" };
        src.Spots[2].Unreachable = new Unreachable { Reason = "obstructed", Note = "No footing" };
        var m = PanelModel.Build(src.Spots, e, Progress(), false);
        Assert.Same(src.Spots[1].Unreachable, m.Unreachable);
        Assert.Equal(3, m.Sections.Count);
        Assert.All(m.Sections, s => Assert.Equal(1.0, s.Rows.Sum(r => r.Probability), 12));
        src.Spots[1].Group = "Missing";
        var noData = PanelModel.Build(new[] { src.Spots[1] }, e, Progress(), false);
        Assert.True(noData.NoData);
        Assert.Same(src.Spots[1].Unreachable, noData.Unreachable);
    }

    [Fact]
    public void HeaderPNewMatchesCatchStatus()
    {
        var spot = SpotOf("Greymoor_15#0");
        var p = Caught("Squarb");
        Assert.Equal(CatchStatus.Evaluate(spot, Engine.Value, p).PNew, PanelModel.Build(new[] { spot }, Engine.Value, p, false).PNew, 12);
    }
}
