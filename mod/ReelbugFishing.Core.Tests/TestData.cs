using Newtonsoft.Json.Linq;
using ReelbugFishing.Core;

namespace ReelbugFishing.Core.Tests;

/// <summary>The embedded snapshot and the golden odds from tools/export_golden.py, loaded once.</summary>
internal static class TestData
{
    private static readonly Lazy<string> SnapshotJson =
        new(() => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "snapshot.json")));

    private static readonly Lazy<Snapshot> SnapshotLazy = new(() => Snapshot.Parse(SnapshotJson.Value));
    private static readonly Lazy<IReelbugDataSource> SourceLazy = new(() => new EmbeddedSnapshotSource(SnapshotJson.Value));
    private static readonly Lazy<JObject> GoldenLazy =
        new(() => JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "golden.json"))));

    public static Snapshot Snapshot => SnapshotLazy.Value;
    public static IReelbugDataSource Source => SourceLazy.Value;
    public static JObject Golden => GoldenLazy.Value;

    public static string ReelbugId(string displayName) =>
        Snapshot.Reelbugs.First(kv => kv.Value.Name == displayName).Key;
}
