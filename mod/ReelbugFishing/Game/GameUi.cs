using System.Collections.Generic;
using UnityEngine;

namespace ReelbugFishing.Game
{
    /// <summary>Cached lookups of the game's own sprites by name. Names were picked from the running game
    /// with the debug channel (sprites / sheet / used commands, see CLAUDE.md).</summary>
    internal static class GameUi
    {
        /// <summary>Linecaster lure (grey bobber): the water marker and the S-prompt icon.</summary>
        public const string WaterMarker = "T_cast_reel_lure_basic";
        /// <summary>Lava lure: the lava marker and the Lava badge.</summary>
        public const string LavaMarker = "T_cast_reel_lure_lava";
        /// <summary>Lifeblood (locket) lure: the Lifeblood badge.</summary>
        public const string LifebloodBadge = "T_cast_reel_lure_locket";

        /// <summary>Hunter's Journal divider line (Inventory/Journal/divider).</summary>
        public const string Divider = "Inv_0017_divider";
        /// <summary>The Journal's "new entry" orb (Journal Entry/New Item Orb), drawn in NewOrbColor.</summary>
        public const string NewOrb = "new_item_orb";
        public static readonly Color NewOrbColor = new Color(0.996f, 0.412f, 0.525f, 1f);
        /// <summary>Filled quest-progress dot: a caught species.</summary>
        public const string CaughtDot = "quest_dot_full";
        /// <summary>Map bench pin: bite stock until the next bench rest.</summary>
        public const string Bench = "pin_bench";
        /// <summary>Rosary icon: the junk row when none of its outcomes has an item icon.</summary>
        public const string JunkFallback = "I_rosary_icon_clean";
        /// <summary>Hunter's Journal record of Plasmidia, for the boss catch's row (it has no item).</summary>
        public const string BossJournalRecord = "Blueblood Angel";

        private static Dictionary<string, Sprite> _sprites;
        private static readonly HashSet<string> Missing = new HashSet<string>();

        /// <summary>The sprite with that name, or null. Rescans once per missing name, since atlases load
        /// with the scenes and the inventory.</summary>
        public static Sprite FindSprite(string name)
        {
            if (_sprites != null && _sprites.TryGetValue(name, out var s) && s != null) return s;
            if (_sprites != null && Missing.Contains(name)) return null;
            _sprites = new Dictionary<string, Sprite>();
            foreach (var sp in Resources.FindObjectsOfTypeAll<Sprite>())
                if (sp != null && !_sprites.ContainsKey(sp.name)) _sprites[sp.name] = sp;
            if (_sprites.TryGetValue(name, out s)) return s;
            Missing.Add(name);
            Plugin.Log.LogWarning($"Game sprite not found: {name}");
            return null;
        }

        /// <summary>The Hunter's Journal text object (Inventory/Journal/Text Name for titles, Text Desc for
        /// body text), to clone with its font, material and language font switching.</summary>
        public static TMProOld.TextMeshPro FindJournalText(string name)
        {
            foreach (var t in Resources.FindObjectsOfTypeAll<TMProOld.TextMeshPro>())
                if (t != null && t.name == name && t.transform.parent != null && t.transform.parent.name == "Journal"
                    && t.gameObject.scene.IsValid())
                    return t;
            return null;
        }
    }
}
