using Newtonsoft.Json.Linq;
using ReelbugFishing.Core;

namespace ReelbugFishing.Core.Tests;

/// <summary>Builds small in-memory data sources for rule tests.</summary>
internal static class Synthetic
{
    public static JObject Reelbug(string name, string? lure = null, string behaviour = "Flop", bool species = true) =>
        new()
        {
            ["name"] = name, ["collectible"] = species ? "C " + name : null, ["requiredLure"] = lure,
            ["behaviour"] = behaviour, ["isSpecies"] = species,
        };

    public static JArray Group(params (string Id, float Weight)[] entries) =>
        new(entries.Select(e => new JObject { ["reelbug"] = e.Id, ["weight"] = e.Weight }));

    public static JObject Spot(string key, string group, string kind = "water", float? poolWidth = 50f, JObject? oneOff = null) =>
        new()
        {
            ["key"] = key, ["scene"] = key.Split('#')[0], ["sourceScene"] = key.Split('#')[0], ["go"] = "Surface Water Region",
            ["kind"] = kind, ["mapZone"] = "BONETOWN", ["group"] = group, ["groupIsZoneFallback"] = false,
            ["anchor"] = new JArray(1f, 2f), ["sceneSize"] = new JArray(100f, 50f), ["poolWidth"] = poolWidth,
            ["oneOff"] = oneOff, ["variant"] = null,
        };

    public static IReelbugDataSource Source(JObject reelbugs, JObject groups, params JObject[] spots) =>
        new EmbeddedSnapshotSource(new JObject
        {
            ["meta"] = new JObject { ["gameBuild"] = "1", ["unityVersion"] = "6000.0.61f1", ["dataVersion"] = 1 },
            ["reelbugs"] = reelbugs, ["groups"] = groups, ["spots"] = new JArray(spots),
        }.ToString());
}
