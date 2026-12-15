using System;
using System.Collections.Generic;
using System.Reflection;
using GlobalEnums;
using ReelbugFishing.Core;

namespace ReelbugFishing.Game
{
    /// <summary>Reads caught species, owned lures, one-off flags and alternate-state conditions from the
    /// running game. Never writes anything.</summary>
    internal static class GameStateReader
    {
        private static bool _loggedIgnore;

        /// <summary>Null when player state is not safely readable (menu, loading, scene transition).</summary>
        public static PlayerProgress ReadProgress()
        {
            var gm = GameManager.UnsafeInstance;
            var pd = PlayerData.instance;
            if (gm == null || gm.IsInSceneTransition || pd == null) return null;
            if (gm.GameState != GameState.PLAYING && gm.GameState != GameState.PAUSED) return null;
            if (pd.Collectables == null || pd.ReelbugsDeposited == null) return null;

            var caught = new HashSet<string>();
            bool ignoreCaught = Plugin.Cfg.TestIgnoreCaught.Value;
            if (ignoreCaught && !_loggedIgnore)
            {
                _loggedIgnore = true;
                Plugin.Log.LogInfo("TestIgnoreCaught is on: every species is treated as uncaught (save unchanged)");
            }
            foreach (var rb in Plugin.Data.Reelbugs.Values)
            {
                if (ignoreCaught) break;
                if (!rb.IsSpecies || rb.Collectible == null) continue;
                // Deposited with the collector, or carried (tools/save_reader.py uses the same rule).
                if (pd.ReelbugsDeposited.GetData(rb.Collectible).IsDeposited || pd.Collectables.GetData(rb.Collectible).Amount > 0)
                    caught.Add(rb.Collectible);
            }
            var owned = new HashSet<Lure> { Lure.Basic };
            if (pd.hasLavaLure) owned.Add(Lure.Lava);
            if (pd.HasLocketLure) owned.Add(Lure.Lifeblood);
            return new PlayerProgress(caught, owned, IsOneOffPending);
        }

        /// <summary>The one-off item is pending until ReelbugSource sets its PersistentBoolItem (at roll time).</summary>
        public static bool IsOneOffPending(Spot spot)
        {
            if (spot.OneOff == null) return false;
            return !(SceneData.instance.PersistentBools.TryGetValue(spot.OneOff.BoolScene, spot.OneOff.BoolId, out var d) && d.Value);
        }

        /// <summary>True/false when the spot's water exists in this save; null when it can't be told.</summary>
        public static bool? IsVariantLive(Spot spot) => spot.Variant == null ? true : Evaluate(spot.Variant.Condition);

        private static bool? Evaluate(VariantCondition c)
        {
            switch (c.Kind)
            {
                case "never":
                    return false;
                case "playerDataBool":
                {
                    object v = PlayerField(c.Field);
                    return v is bool b ? b == (c.EqualsValue ?? true) : (bool?)null;
                }
                case "playerDataInt":
                {
                    object v = PlayerField(c.Field);
                    if (v == null || c.Value == null) return null;
                    int i = Convert.ToInt32(v);  // ints and enums (e.g. CaravanTroupeLocation)
                    switch (c.Op)
                    {
                        case "==": return i == c.Value.Value;
                        case ">=": return i >= c.Value.Value;
                        case "<": return i < c.Value.Value;
                        default: return null;
                    }
                }
                case "sceneBool":
                    return SceneData.instance.PersistentBools.TryGetValue(c.Scene, c.Id, out var d)
                        ? d.Value == (c.EqualsValue ?? true)
                        : !(c.EqualsValue ?? true);
                case "not":
                {
                    bool? r = Evaluate(c.Condition);
                    return r == null ? (bool?)null : !r.Value;
                }
                case "all":
                {
                    bool unknown = false;
                    foreach (var sub in c.Conditions)
                    {
                        bool? r = Evaluate(sub);
                        if (r == false) return false;
                        if (r == null) unknown = true;
                    }
                    return unknown ? (bool?)null : true;
                }
                default:
                    return null;
            }
        }

        private static readonly Dictionary<string, FieldInfo> Fields = new Dictionary<string, FieldInfo>();

        private static object PlayerField(string name)
        {
            if (!Fields.TryGetValue(name, out var f))
            {
                f = typeof(PlayerData).GetField(name, BindingFlags.Public | BindingFlags.Instance);
                Fields[name] = f;
                if (f == null) Plugin.Log.LogWarning($"PlayerData has no field '{name}' (alt-state condition)");
            }
            return f?.GetValue(PlayerData.instance);
        }
    }
}
