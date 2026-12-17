using System.IO;
using System.Threading.Tasks;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using ReelbugFishing.Core;
using ReelbugFishing.Fishing;

namespace ReelbugFishing
{
    [BepInPlugin(Guid, Name, Version)]
#if DEVTOOLS
    [BepInDependency(SilksongDevTools.Plugin.Guid, BepInDependency.DependencyFlags.SoftDependency)]
#endif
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
            var mode = gameObject.AddComponent<FishingMode>();
            MarkerLayer.Install(mode);  // markers first: the cursor reads them
            FishingCursor.Install(mode);
            FishingPanel.Install(mode);  // after the cursor: the panel follows it
#if DEVTOOLS
            // A separate class, so the dev tools assembly is loaded only when its plugin is.
            if (BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey(SilksongDevTools.Plugin.Guid)) Testing.DevToolsBridge.Register();
#endif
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
}
