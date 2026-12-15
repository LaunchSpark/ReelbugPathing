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
            var m = PanelModel.Build(new[] { spot }, Engine.Value, Progress(true, Lure.Lava, Lure.Lifeblood), null);
            foreach (var sec in m.Sections.Where(s => !s.Calculating && s.Rows.Count > 0))
                Assert.True(Math.Abs(sec.Rows.Sum(r => r.Probability) - 1) < 1e-9, $"{spot.Key} {sec.Lure}: {sec.Rows.Sum(r => r.Probability)}");
        }
    }

    [Fact]
    public void UncaughtFirstThenCaughtThenJunkThenOneOff()
    {
        var spot = SpotOf("Greymoor_15#0");  // has a one-off; Greymoor Craw
        var m = PanelModel.Build(new[] { spot }, Engine.Value, Caught("Squarb"), null);
        var rows = m.Sections[0].Rows;
        var kinds = rows.Select(r => r.Kind).ToList();
        Assert.Equal(RowKind.OneOff, kinds[^1]);
        Assert.Equal(RowKind.Junk, kinds[^2]);
        var species = rows.Where(r => r.Kind == RowKind.Species).ToList();
        int firstCaught = species.FindIndex(r => r.Caught);
        Assert.True(firstCaught > 0);
        Assert.All(species.Skip(firstCaught), r => Assert.True(r.Caught));
        Assert.Equal(species.Take(firstCaught).OrderByDescending(r => r.Probability).Select(r => r.Name), species.Take(firstCaught).Select(r => r.Name));
        Assert.Equal("Squarb", species[firstCaught].Name);
    }

    [Fact]
    public void PendingOneOffRowEqualsOneOffChance()
    {
        var spot = SpotOf("Greymoor_15#0");
        var row = PanelModel.Build(new[] { spot }, Engine.Value, Progress(), null).Sections[0].Rows.Single(r => r.Kind == RowKind.OneOff);
        Assert.Equal(Engine.Value.OneOffChance(spot)!.Value, row.Probability, 12);
        Assert.Equal("Rosary String Frayed", row.ReelbugId);
    }

    [Fact]
    public void DoneOneOffHasNoRow() =>
        Assert.DoesNotContain(PanelModel.Build(new[] { SpotOf("Greymoor_15#0") }, Engine.Value, Progress(false), null)
            .Sections[0].Rows, r => r.Kind == RowKind.OneOff);

    [Fact]
    public void LargePoolNeverDepletes() =>
        Assert.Equal("never depletes", PanelModel.Build(new[] { SpotOf("Bone_East_14b#1") }, Engine.Value, Progress(), null).StockLine);

    [Fact]
    public void SmallPoolStock()
    {
        var src = Synthetic.Source(new JObject { ["A"] = Synthetic.Reelbug("A") }, new JObject { ["G"] = Synthetic.Group(("A", 1)) },
            Synthetic.Spot("S#0", "G", poolWidth: 10f), Synthetic.Spot("T#0", "G", poolWidth: null), Synthetic.Spot("U#0", "G", poolWidth: 2f));
        var e = new OddsEngine(src);
        Assert.Equal("about 6 bites per bench rest", PanelModel.Build(new[] { src.Spots[0] }, e, Progress(), null).StockLine);
        Assert.Null(PanelModel.Build(new[] { src.Spots[1] }, e, Progress(), null).StockLine);
        Assert.Equal("about 2 bites per bench rest", PanelModel.Build(new[] { src.Spots[2] }, e, Progress(), null).StockLine);  // width clamps to 5
    }

    [Fact]
    public void NothingBitesPanel()
    {
        var m = PanelModel.Build(new[] { TestData.Snapshot.Spots.First(s => s.Group == "No Reelbugs") }, Engine.Value, Progress(), null);
        Assert.True(m.NothingBites);
        Assert.Empty(m.Sections);
        Assert.Equal(new[] { "Nothing bites here" }, m.Footer);
    }

    [Fact]
    public void MissingGroupGivesNoDataPanel()
    {
        var src = Synthetic.Source(new JObject(), new JObject(), Synthetic.Spot("Gone#0", "Missing"));
        var m = PanelModel.Build(new[] { src.Spots[0] }, new OddsEngine(src), Progress(), null);
        Assert.True(m.NoData);
        Assert.Empty(m.Sections);
    }

    [Fact]
    public void LifebloodNotReadyShowsCalculating()
    {
        var cold = new OddsEngine(TestData.Source);
        var m = PanelModel.Build(new[] { SpotOf("Bay_Cave_10#1") }, cold, Progress(true, Lure.Lifeblood), null);
        Assert.Equal(new[] { Lure.Basic, Lure.Lifeblood }, m.Sections.Select(s => s.Lure));
        Assert.True(m.Sections[1].Calculating);
        Assert.Empty(m.Sections[1].Rows);
        Assert.False(m.Sections[0].Calculating);
    }

    [Fact]
    public void LifebloodSectionHasRollsPerCatchAndFooter()
    {
        var m = PanelModel.Build(new[] { SpotOf("Bay_Cave_10#1") }, Engine.Value, Progress(true, Lure.Lifeblood), null);
        var lb = m.Sections.Single(s => s.Lure == Lure.Lifeblood);
        Assert.True(lb.LureOwned);
        Assert.NotNull(lb.RollsPerCatch);
        Assert.Contains(m.Footer, f => f.StartsWith("≈") && f.EndsWith(" rolls per catch (0.5 s each + wait)"));
    }

    [Fact]
    public void UnownedLureSectionIsMarked()
    {
        var m = PanelModel.Build(new[] { SpotOf("Bone_East_14b#1") }, Engine.Value, Progress(), null);
        Assert.Equal(Lure.Lava, m.Sections.Single().Lure);
        Assert.False(m.Sections.Single().LureOwned);
    }

    [Fact]
    public void WaterWithoutLifebloodFishSaysSo() =>
        Assert.Contains("No Lifeblood-attracted fish here",
            PanelModel.Build(new[] { SpotOf("Greymoor_15#0") }, Engine.Value, Progress(), null).Footer);

    [Fact]
    public void LifebloodIgnoresOneOffFooter()
    {
        // No spot in this build has both a one-off and Lifeblood fish, so build one.
        var src = Synthetic.Source(
            new JObject { ["A"] = Synthetic.Reelbug("A"), ["L"] = Synthetic.Reelbug("L", "Lifeblood"), ["I"] = Synthetic.Reelbug("I", behaviour: "Item", species: false) },
            new JObject { ["G"] = Synthetic.Group(("A", 1), ("L", 1)), ["One"] = Synthetic.Group(("I", 1)) },
            Synthetic.Spot("S#0", "G", oneOff: new JObject { ["group"] = "One", ["chance"] = 20f, ["boolId"] = "x", ["boolScene"] = "S" }));
        var e = new OddsEngine(src, lifebloodSims: 2000);
        e.PrecomputeLifeblood();
        var m = PanelModel.Build(new[] { src.Spots[0] }, e, Progress(true, Lure.Lifeblood), null);
        Assert.Contains("Lifeblood Lure ignores the one-time item", m.Footer);
        Assert.DoesNotContain(m.Sections.Single(x => x.Lure == Lure.Lifeblood).Rows, r => r.Kind == RowKind.OneOff);
        Assert.Contains(m.Sections.Single(x => x.Lure == Lure.Basic).Rows, r => r.Kind == RowKind.OneOff);
        Assert.DoesNotContain("Lifeblood Lure ignores the one-time item",
            PanelModel.Build(new[] { src.Spots[0] }, e, Progress(false, Lure.Lifeblood), null).Footer);
    }

    [Fact]
    public void UnknownVariantPairGivesLabelledSections()
    {
        var pair = new[] { SpotOf("Aqueduct_05#1"), SpotOf("Aqueduct_05_festival#0") };
        var m = PanelModel.Build(pair, Engine.Value, Progress(), null);
        Assert.Equal(new[] { "Before the Flea Festival", "During the Flea Festival" }, m.Sections.Select(s => s.ConditionLabel));
    }

    [Fact]
    public void AttachedVariantAddsLabelledSection()
    {
        var m = PanelModel.Build(new[] { SpotOf("Bay_Cave_10#1"), SpotOf("Bay_Cave_10#0") }, Engine.Value, Progress(true, Lure.Lifeblood), null);
        Assert.Equal(new[] { Lure.Basic, Lure.Lifeblood, Lure.Lifeblood }, m.Sections.Select(s => s.Lure));
        var boss = m.Sections[2];
        Assert.StartsWith("Before the Plasmidia fight", boss.ConditionLabel);
        Assert.Null(m.Sections[0].ConditionLabel);
        Assert.Equal("Bay Kelp Deep", m.Title.Split(" - ")[1]);
    }

    [Fact]
    public void StaleWarningIsLastFooterLine()
    {
        const string w = "Fishing data may be out of date: re-run the extractor";
        Assert.Equal(w, PanelModel.Build(new[] { SpotOf("Greymoor_15#0") }, Engine.Value, Progress(), w).Footer[^1]);
    }

    [Fact]
    public void TitleUsesZoneAndGroup()
    {
        var spot = SpotOf("Greymoor_15#0");
        Assert.Equal("Greymoor - " + spot.Group, PanelModel.Build(new[] { spot }, Engine.Value, Progress(), null).Title);
        Assert.Equal("Pharloom Bay", PanelModel.TitleCase("PHARLOOM_BAY"));
    }

    [Fact]
    public void HeaderPNewMatchesCatchStatus()
    {
        var spot = SpotOf("Greymoor_15#0");
        var p = Caught("Squarb");
        Assert.Equal(CatchStatus.Evaluate(spot, Engine.Value, p).PNew, PanelModel.Build(new[] { spot }, Engine.Value, p, null).PNew, 12);
    }
}
