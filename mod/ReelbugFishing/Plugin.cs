using System.IO;
using System.Linq;
using System.Threading.Tasks;
using BepInEx;
using BepInEx.Logging;
using GlobalEnums;
using HarmonyLib;
using ReelbugFishing.Core;
using ReelbugFishing.Game;

namespace ReelbugFishing
{
    [BepInPlugin(Guid, Name, Version)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "launchspark.reelbugfishing";
        public const string Name = "Reelbug Fishing";
        public const string Version = "0.1.0";

        internal static Plugin Instance;
        internal static ManualLogSource Log;
        internal static PluginConfig Cfg;
        internal static IReelbugDataSource Data;
        internal static OddsEngine Odds;

        private void Awake()
        {
            Instance = this;
            Log = Logger;
            Cfg = new PluginConfig(Config);
            if (!Cfg.Enabled.Value)
            {
                Log.LogInfo("Reelbug Fishing disabled in config");
                return;
            }
            Data = new EmbeddedSnapshotSource(ReadSnapshot());
            Odds = new OddsEngine(Data);
            Task.Run(() =>
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                Odds.PrecomputeLifeblood();
                Log.LogInfo($"Lifeblood odds ready in {sw.ElapsedMilliseconds} ms");
            });
            new Harmony(Guid).PatchAll(typeof(Plugin).Assembly);
            Log.LogInfo($"Reelbug Fishing loaded: {Data.Spots.Count} spots, data from game build {Data.Meta.GameBuild}");
        }

        private static string ReadSnapshot()
        {
            using (var s = typeof(Plugin).Assembly.GetManifestResourceStream("ReelbugFishing.snapshot.json"))
            using (var r = new StreamReader(s))
                return r.ReadToEnd();
        }
    }

    // Temporary diagnostic for Task 9: logs what the readers see when a map zone is zoomed into.
    [HarmonyPatch(typeof(InventoryMapManager), nameof(InventoryMapManager.ZoomIn))]
    internal static class ZoomInDiagnosticPatch
    {
        private static void Postfix(MapZone mapZone)
        {
            var map = GameManager.instance != null ? GameManager.instance.gameMap : null;
            var progress = GameStateReader.ReadProgress();
            if (progress == null || map == null)
            {
                Plugin.Log.LogInfo($"ZoomIn {mapZone}: player state not ready (progress={progress != null}, map={map != null})");
                return;
            }
            StaleDataMonitor.Check();
            var unplaced = Plugin.Data.Spots.Where(s => !MapGeometry.TryGetMapPosition(map, s, out _)).ToList();
            int placed = Plugin.Data.Spots.Count - unplaced.Count;
            if (unplaced.Count > 0)
                Plugin.Log.LogInfo("Unplaced spots: " + string.Join(", ", unplaced.Select(s => $"{s.Key}({s.MapZone})")));
            int mapped = Plugin.Data.Spots.Count(s => MapGeometry.IsSceneMapped(map, s));
            int pending = Plugin.Data.Spots.Count(s => s.OneOff != null && GameStateReader.IsOneOffPending(s));
            var variants = string.Join(", ", Plugin.Data.Spots.Where(s => s.Variant != null)
                .Select(s => $"{s.Key}={GameStateReader.IsVariantLive(s)?.ToString() ?? "?"}"));
            Plugin.Log.LogInfo($"ZoomIn {mapZone}: progress {progress.CaughtCollectibles.Count}/60 caught, lures "
                               + string.Join(",", progress.OwnedLures.OrderBy(l => l)) + $"; spots placed {placed}/{Plugin.Data.Spots.Count}, "
                               + $"mapped {mapped}; one-offs pending {pending}/11; variants {variants}; "
                               + $"stale warning: {StaleDataMonitor.Warning ?? "none"}");
        }
    }
}
