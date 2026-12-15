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
            local = GetMapPosition(map, new Vector2(spot.Anchor[0], spot.Anchor[1]), scene, sceneObj, scenePos,
                new Vector2(spot.SceneSize[0], spot.SceneSize[1]));
            return local != new Vector2(-1000f, -1000f);
        }

        /// <summary>The spot's room is revealed on the map (GameMapScene.IsMapped, the rule the map itself uses).</summary>
        public static bool IsSceneMapped(GameMap map, Spot spot) =>
            TryGetScene(map, spot, out var scene, out _, out _) && scene != null && scene.IsMapped;
    }
}
