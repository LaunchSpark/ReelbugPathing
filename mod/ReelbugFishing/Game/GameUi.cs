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

        private static Dictionary<string, Sprite> _sprites;

        /// <summary>The sprite with that name, or null. Rescans once when a name is missing, since atlases
        /// load with the scenes and the inventory.</summary>
        public static Sprite FindSprite(string name)
        {
            if (_sprites != null && _sprites.TryGetValue(name, out var s) && s != null) return s;
            _sprites = new Dictionary<string, Sprite>();
            foreach (var sp in Resources.FindObjectsOfTypeAll<Sprite>())
                if (sp != null && !_sprites.ContainsKey(sp.name)) _sprites[sp.name] = sp;
            return _sprites.TryGetValue(name, out s) ? s : null;
        }
    }
}
