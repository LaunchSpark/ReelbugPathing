#if DEVTOOLS
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using ReelbugFishing.Fishing;
using ReelbugFishing.Game;
using SilksongDevTools;

namespace ReelbugFishing.Testing
{
    /// <summary>Fishing commands for the Silksong Dev Tools channel. Compiled only into Debug builds made while
    /// the dev tools plugin is in the profile (see ReelbugFishing.csproj), and run only when it is loaded.
    /// Adds fishing= and lock= to the state line, and the markers, goto and drawn commands.</summary>
    internal static class DevToolsBridge
    {
        public static void Register()
        {
            DevCommands.AddState(() => $"fishing={FishingMode.IsActive}"
                + (FishingCursor.Current != null
                    ? $" lock={(FishingCursor.Current.LockedMarker != null ? string.Join(",", FishingCursor.Current.LockedMarker.Keys) : "-")}"
                    : ""));
            DevCommands.Register("markers", (p, _) => { Markers(p.Length > 1 ? p[1] : "."); return null; });
            DevCommands.Register("goto", (p, _) => { GoTo(p[1]); return null; });
            DevCommands.Register("drawn", (p, _) => { Drawn(p[1], p.Length > 2 ? float.Parse(p[2], CultureInfo.InvariantCulture) : 0f); return null; });
            Plugin.Log.LogInfo("Fishing commands added to Silksong Dev Tools");
        }

        /// <summary>The fishing markers whose spot keys or scene match a regex: keys, status, GameMap local position.</summary>
        private static void Markers(string pattern)
        {
            var layer = MarkerLayer.Current;
            if (layer == null) { DevCommands.Write("MARKERS none (fishing mode off)"); return; }
            var rx = new Regex(pattern, RegexOptions.IgnoreCase);
            int n = 0;
            foreach (var m in layer.Markers)
            {
                if (!m.Keys.Any(k => rx.IsMatch(k)) && !rx.IsMatch(m.Spots[0].Scene)) continue;
                n++;
                var st = m.Status;
                DevCommands.Write($"MARKER {string.Join(",", m.Keys)} scene={m.Spots[0].Scene} group={m.Spots[0].Group} pnew={st.PNew:0.000} "
                                  + $"dull={st.Dull} badge={st.BadgeLure?.ToString() ?? "-"} pending={st.Pending} unreachable={m.Unreachable} "
                                  + $"pos=({m.LocalPos.x:0.00},{m.LocalPos.y:0.00})");
            }
            DevCommands.Write($"MARKERS {n} of {layer.Markers.Count}");
        }

        /// <summary>While fishing: pan the map to that spot's marker and put the cursor on it.</summary>
        private static void GoTo(string key)
        {
            var target = MarkerLayer.Current?.Markers.FirstOrDefault(m => m.Keys.Contains(key));
            if (target == null || FishingCursor.Current == null)
            {
                DevCommands.Write($"GOTO no marker {key} (fishing off, hidden or merged under another key)");
                return;
            }
            FishingCursor.Current.JumpTo(target);
            DevCommands.Write($"GOTO {string.Join(",", target.Keys)}");
        }

        /// <summary>A map room's picture in GameMap local x: renderer bounds, the sprite mesh's extent, and the
        /// x range the marker placement treats as drawn at height y.</summary>
        private static void Drawn(string scene, float atY)
        {
            var map = GameManager.instance != null ? GameManager.instance.gameMap : null;
            if (map == null) { DevCommands.Write("DRAWN no map"); return; }
            foreach (var gs in map.GetComponentsInChildren<GameMapScene>(true).Where(g => g.name == scene))
            {
                var sr = gs.GetComponent<UnityEngine.SpriteRenderer>();
                if (sr == null || sr.sprite == null)
                {
                    DevCommands.Write($"DRAWN {scene} no picture");
                    continue;
                }
                var bd = sr.bounds;
                float bMin = map.transform.InverseTransformPoint(bd.min).x, bMax = map.transform.InverseTransformPoint(bd.max).x;
                float vMin = float.MaxValue, vMax = float.MinValue;
                foreach (var v in sr.sprite.vertices)
                {
                    float x = map.transform.InverseTransformPoint(sr.transform.TransformPoint(v)).x;
                    vMin = UnityEngine.Mathf.Min(vMin, x);
                    vMax = UnityEngine.Mathf.Max(vMax, x);
                }
                bool drawn = MapGeometry.TryGetDrawnX(map, gs, atY, out float dMin, out float dMax);
                DevCommands.Write($"DRAWN {scene} at y={atY:0.00} drawnX={(drawn ? $"({dMin:0.00},{dMax:0.00})" : "-")}");
                DevCommands.Write($"DRAWN {scene} on={gs.gameObject.activeInHierarchy} bounds=({bMin:0.00},{bMax:0.00}) mesh=({vMin:0.00},{vMax:0.00}) verts={sr.sprite.vertices.Length} rect={sr.sprite.rect} ppu={sr.sprite.pixelsPerUnit}");
            }
        }
    }
}
#endif
