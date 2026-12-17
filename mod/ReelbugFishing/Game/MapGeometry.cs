using System;
using GlobalEnums;
using HarmonyLib;
using ReelbugFishing.Core;
using UnityEngine;

namespace ReelbugFishing.Game
{
    /// <summary>Places spots on the map with the game's own corpse-marker conversion
    /// (GameMap.GetSceneInfo + GameMap.GetMapPosition, both private).</summary>
    internal static class MapGeometry
    {
        private delegate void GetSceneInfoFn(GameMap map, string sceneName, MapZone zone,
            out GameMapScene scene, out GameObject sceneObj, out Vector2 scenePos);

        private delegate Vector2 GetMapPositionFn(GameMap map, Vector2 positionInScene, GameMapScene scene,
            GameObject sceneObj, Vector2 scenePos, Vector2 sceneSize);

        private static readonly GetSceneInfoFn GetSceneInfo =
            AccessTools.MethodDelegate<GetSceneInfoFn>(AccessTools.Method(typeof(GameMap), "GetSceneInfo"));

        private static readonly GetMapPositionFn GetMapPosition =
            AccessTools.MethodDelegate<GetMapPositionFn>(AccessTools.Method(typeof(GameMap), "GetMapPosition"));

        private delegate MapZone GetMapZoneFromSceneNameFn(GameMap map, string sceneName);

        private static readonly GetMapZoneFromSceneNameFn GetMapZoneFromSceneName =
            AccessTools.MethodDelegate<GetMapZoneFromSceneNameFn>(AccessTools.Method(typeof(GameMap), "GetMapZoneFromSceneName"));

        public static bool TryParseZone(string name, out MapZone zone) => Enum.TryParse(name, out zone);

        /// <summary>The map zone whose pieces contain this room, found the way the game finds the corpse's
        /// zone (GameMap.GetMapZoneFromSceneName); a scene's own CustomSceneManager zone can differ from
        /// where the map files the room. Falls back to the spot's scene zone.</summary>
        public static bool TryGetMapZone(GameMap map, Spot spot, out MapZone zone)
        {
            zone = GetMapZoneFromSceneName(map, spot.Scene);
            return zone != MapZone.NONE || TryParseZone(spot.MapZone, out zone);
        }

        /// <summary>The map room for a spot; false when the map has no such room in that zone.</summary>
        public static bool TryGetScene(GameMap map, Spot spot, out GameMapScene scene, out GameObject sceneObj, out Vector2 scenePos)
        {
            scene = null;
            sceneObj = null;
            scenePos = Vector2.zero;
            if (!TryGetMapZone(map, spot, out var zone)) return false;
            GetSceneInfo(map, spot.Scene, zone, out scene, out sceneObj, out scenePos);
            return sceneObj != null;
        }

        /// <summary>The spot's position in GameMap local space.</summary>
        public static bool TryGetMapPosition(GameMap map, Spot spot, out Vector2 local)
        {
            local = default;
            if (!TryGetScene(map, spot, out var scene, out var sceneObj, out var scenePos)) return false;
            var size = new Vector2(spot.SceneSize[0], spot.SceneSize[1]);
            local = GetMapPosition(map, new Vector2(spot.Anchor[0], spot.Anchor[1]), scene, sceneObj, scenePos, size);
            if (local == new Vector2(-1000f, -1000f)) return false;
            // An island room is wider than the picture the map draws for it, and its open-sea water reaches
            // past the picture's edge: centre the marker on the water the picture shows.
            if (spot.WaterX != null && TryGetDrawnX(map, scene, local.y, out float min, out float max))
            {
                float a = GetMapPosition(map, new Vector2(spot.WaterX[0], spot.Anchor[1]), scene, sceneObj, scenePos, size).x;
                float b = GetMapPosition(map, new Vector2(spot.WaterX[1], spot.Anchor[1]), scene, sceneObj, scenePos, size).x;
                if (MapPlacement.MiddleOfDrawn(a, b, min, max, out var x)) local.x = x;
            }
            return true;
        }

        /// <summary>The x range, in GameMap local space, of what the map draws for a room at height y right now.
        /// Most rooms draw their own sprite. Some island rooms (Gamorga's Bay_Island) carry only a sizing sprite,
        /// nearly all see-through, and the island is drawn by sibling pieces (Bay_Island_Left, _Top, _Right):
        /// then it is the pieces at that height that overlap the room.</summary>
        internal static bool TryGetDrawnX(GameMap map, GameMapScene scene, float y, out float min, out float max)
        {
            min = float.MaxValue;
            max = float.MinValue;
            var own = scene != null ? scene.GetComponent<SpriteRenderer>() : null;
            if (own == null || own.sprite == null) return false;
            float ownMin = LocalX(map, own.bounds.min), ownMax = LocalX(map, own.bounds.max);
            var ownMesh = MeshRect(map, own);
            if (ownMesh.width >= 0.5f * (ownMax - ownMin))
            {
                min = ownMin;
                max = ownMax;
                return min < max;
            }
            foreach (Transform sibling in scene.transform.parent)
            {
                if (sibling == scene.transform || !sibling.gameObject.activeInHierarchy) continue;
                var sr = sibling.GetComponent<SpriteRenderer>();
                if (sr == null || sr.sprite == null || !sr.enabled || sibling.GetComponent<GameMapScene>() == null) continue;
                // The opaque outline, not the sprite's box: a basement piece's box can reach up past the waterline.
                var mesh = MeshRect(map, sr);
                if (y < mesh.yMin || y > mesh.yMax || mesh.xMax <= ownMin || mesh.xMin >= ownMax) continue;
                min = Mathf.Min(min, mesh.xMin);
                max = Mathf.Max(max, mesh.xMax);
            }
            return min < max;
        }

        private static float LocalX(GameMap map, Vector3 world) => map.transform.InverseTransformPoint(world).x;

        /// <summary>The sprite mesh's extent (its opaque outline, for tight-packed sprites) in GameMap local space.</summary>
        private static Rect MeshRect(GameMap map, SpriteRenderer sr)
        {
            float xMin = float.MaxValue, xMax = float.MinValue, yMin = float.MaxValue, yMax = float.MinValue;
            foreach (var v in sr.sprite.vertices)
            {
                Vector2 p = map.transform.InverseTransformPoint(sr.transform.TransformPoint(v));
                xMin = Mathf.Min(xMin, p.x);
                xMax = Mathf.Max(xMax, p.x);
                yMin = Mathf.Min(yMin, p.y);
                yMax = Mathf.Max(yMax, p.y);
            }
            return Rect.MinMaxRect(xMin, yMin, xMax, yMax);
        }

        /// <summary>The game is drawing the spot's room right now. On an island the map shows only that island's
        /// group (GameMap.EnableUnlockedAreas); on the mainland every island group is hidden. A marker on a room
        /// the game hides would float over empty map.</summary>
        public static bool IsSceneDrawn(GameMap map, Spot spot) =>
            TryGetScene(map, spot, out _, out var sceneObj, out _) && sceneObj.activeInHierarchy;

        /// <summary>The spot's room is revealed on the map (GameMapScene.IsMapped, the rule the map itself uses).</summary>
        public static bool IsSceneMapped(GameMap map, Spot spot) =>
            TryGetScene(map, spot, out var scene, out _, out _) && scene != null && scene.IsMapped;
    }
}
