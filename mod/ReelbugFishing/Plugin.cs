using BepInEx;
using BepInEx.Logging;
using GlobalEnums;
using HarmonyLib;

namespace ReelbugFishing
{
    [BepInPlugin(Guid, Name, Version)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "launchspark.reelbugfishing";
        public const string Name = "Reelbug Fishing";
        public const string Version = "0.1.0";

        internal static ManualLogSource Log;

        private void Awake()
        {
            Log = Logger;
            new Harmony(Guid).PatchAll(typeof(Plugin).Assembly);
            Log.LogInfo("Reelbug Fishing loaded");
        }
    }

    [HarmonyPatch(typeof(InventoryMapManager), nameof(InventoryMapManager.ZoomIn))]
    internal static class ZoomInLogPatch
    {
        private static void Postfix(MapZone mapZone)
        {
            Plugin.Log.LogInfo($"ZoomIn {mapZone}");
        }
    }
}
