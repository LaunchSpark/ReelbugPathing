using Newtonsoft.Json.Linq;
using ReelbugFishing.Core;
using Xunit;

namespace ReelbugFishing.Core.Tests;

public class CatchStatusTests
{
    // Water group W: species A 3, B 1, junk J 1, Lifeblood species L 1. Lava group V: species M 1, junk J 1.
    // Water group Z: species Z0 at weight 0 plus junk J 2 (Z0 can never be caught).
    private static readonly IReelbugDataSource Src = Synthetic.Source(
        new JObject
        {
            ["A"] = Synthetic.Reelbug("A"), ["B"] = Synthetic.Reelbug("B"), ["L"] = Synthetic.Reelbug("L", "Lifeblood"),
            ["M"] = Synthetic.Reelbug("M"), ["Z0"] = Synthetic.Reelbug("Z0"),
            ["J"] = Synthetic.Reelbug("J", behaviour: "Junk", species: false),
            ["N"] = Synthetic.Reelbug("N", behaviour: "NoReelbugs", species: false),
        },
        new JObject
        {
            ["W"] = Synthetic.Group(("A", 3), ("B", 1), ("J", 1), ("L", 1)),
            ["V"] = Synthetic.Group(("M", 1), ("J", 1)),
            ["Z"] = Synthetic.Group(("Z0", 0), ("J", 2)),
            ["No"] = Synthetic.Group(("N", 1)),
        },
        Synthetic.Spot("Water#0", "W"), Synthetic.Spot("Lava#0", "V", kind: "lava"), Synthetic.Spot("Zero#0", "Z"),
        Synthetic.Spot("Dry#0", "No"));

    private static readonly OddsEngine Engine = MakeEngine();

    private static OddsEngine MakeEngine()
    {
        var e = new OddsEngine(Src, lifebloodSims: 20000);
        e.PrecomputeLifeblood();
        return e;
    }

    private static Spot SpotOf(string key) => Src.Spots.Single(s => s.Key == key);

    private static PlayerProgress Progress(string[] caught, params Lure[] owned) =>
        new(new HashSet<string>(caught.Select(c => "C " + c)), new HashSet<Lure>(owned), _ => false);

    /// <summary>Linecaster odds of W: L is filtered to 0, so its slack goes to the last-sorted entry.</summary>
    private static double[] BasicW() => Roll.Distribution(new[] { 3f, 1f, 1f, 0f });

    [Fact]
    public void ApplicableLures()
    {
        Assert.Equal(new[] { Lure.Basic, Lure.Lifeblood }, CatchStatus.ApplicableLures(SpotOf("Water#0"), Engine));
        Assert.Equal(new[] { Lure.Lava }, CatchStatus.ApplicableLures(SpotOf("Lava#0"), Engine));
        Assert.Equal(new[] { Lure.Basic }, CatchStatus.ApplicableLures(SpotOf("Zero#0"), Engine));
    }

    [Fact]
    public void PNewIsShareOfUncaughtSpecies()
    {
        var st = CatchStatus.Evaluate(SpotOf("Water#0"), Engine, Progress(new string[0]));
        var d = BasicW();
        Assert.Equal(d[0] + d[1], st.PNew, 12);
        Assert.False(st.Dull);
        Assert.Null(st.BadgeLure);
    }

    [Fact]
    public void CaughtSpeciesDropOut()
    {
        var st = CatchStatus.Evaluate(SpotOf("Water#0"), Engine, Progress(new[] { "A" }));
        Assert.Equal(BasicW()[1], st.PNew, 12);
    }

    [Fact]
    public void BasicIsAlwaysOwned() =>
        Assert.Contains(Lure.Basic, Progress(new string[0]).OwnedLures);

    [Fact]
    public void DullWhenAllOwnedLureSpeciesCaught()
    {
        var st = CatchStatus.Evaluate(SpotOf("Water#0"), Engine, Progress(new[] { "A", "B" }));
        Assert.Equal(0.0, st.PNew);
        Assert.True(st.Dull);
        Assert.Equal(Lure.Lifeblood, st.BadgeLure);
    }

    [Fact]
    public void LifebloodCountsWhenOwned()
    {
        var st = CatchStatus.Evaluate(SpotOf("Water#0"), Engine, Progress(new[] { "A", "B" }, Lure.Lifeblood));
        Assert.Equal(1.0, st.PNew, 9);  // re-rolls until L, the only Lifeblood-attracted entry
        Assert.False(st.Dull);
        Assert.Null(st.BadgeLure);
    }

    [Fact]
    public void LavaSpotWithoutLavaLureIsDullWithBadge()
    {
        var st = CatchStatus.Evaluate(SpotOf("Lava#0"), Engine, Progress(new string[0]));
        Assert.Equal(0.0, st.PNew);
        Assert.True(st.Dull);
        Assert.Equal(Lure.Lava, st.BadgeLure);
        var owned = CatchStatus.Evaluate(SpotOf("Lava#0"), Engine, Progress(new string[0], Lure.Lava));
        Assert.Equal(0.5, owned.PNew, 12);
        Assert.False(owned.Dull);
    }

    [Fact]
    public void ZeroWeightSpeciesDoesNotKeepMarkerLit()
    {
        var st = CatchStatus.Evaluate(SpotOf("Zero#0"), Engine, Progress(new string[0], Lure.Lava, Lure.Lifeblood));
        Assert.Equal(0.0, st.PNew);
        Assert.True(st.Dull);
        Assert.Null(st.BadgeLure);
    }

    [Fact]
    public void NothingBitesIsDull()
    {
        var st = CatchStatus.Evaluate(SpotOf("Dry#0"), Engine, Progress(new string[0]));
        Assert.True(st.NothingBites);
        Assert.True(st.Dull);
        Assert.Equal(0.0, st.PNew);
    }

    [Fact]
    public void PendingWhileOwnedLifebloodNotReady()
    {
        var cold = new OddsEngine(Src, lifebloodSims: 20000);
        var st = CatchStatus.Evaluate(SpotOf("Water#0"), cold, Progress(new[] { "A", "B" }, Lure.Lifeblood));
        Assert.True(st.Pending);
        Assert.False(st.Dull);  // not known yet: don't dull a spot that may still give something new
    }

    [Fact]
    public void PendingOneOffLowersPNew()
    {
        var oneOffSrc = Synthetic.Source(
            new JObject { ["A"] = Synthetic.Reelbug("A"), ["I"] = Synthetic.Reelbug("I", behaviour: "Item", species: false) },
            new JObject { ["G"] = Synthetic.Group(("A", 1)), ["One"] = Synthetic.Group(("I", 1)) },
            Synthetic.Spot("S#0", "G", oneOff: new JObject { ["group"] = "One", ["chance"] = 20f, ["boolId"] = "x", ["boolScene"] = "S" }));
        var e = new OddsEngine(oneOffSrc);
        var spot = oneOffSrc.Spots[0];
        var pending = new PlayerProgress(new HashSet<string>(), new HashSet<Lure>(), _ => true);
        var done = new PlayerProgress(new HashSet<string>(), new HashSet<Lure>(), _ => false);
        Assert.Equal(1 - 20.0 / 99, CatchStatus.Evaluate(spot, e, pending).PNew, 12);
        Assert.Equal(1.0, CatchStatus.Evaluate(spot, e, done).PNew, 12);
    }

    [Fact]
    public void MissingGroupIsDullNoData()
    {
        var src = Synthetic.Source(new JObject(), new JObject(), Synthetic.Spot("Gone#0", "Missing"));
        var st = CatchStatus.Evaluate(src.Spots[0], new OddsEngine(src), Progress(new string[0]));
        Assert.True(st.NoData);
        Assert.True(st.Dull);
    }
}
