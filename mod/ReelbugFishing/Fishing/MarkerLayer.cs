using System.Collections.Generic;
using System.Linq;
using ReelbugFishing.Core;
using ReelbugFishing.Game;
using UnityEngine;

namespace ReelbugFishing.Fishing
{
    internal class FishingMarker
    {
        public GameObject Go;
        public IReadOnlyList<Spot> Spots;
        public IReadOnlyList<string> Keys;
        public SpotStatus Status;
        public Vector2 LocalPos;
        public bool Unreachable;
    }

    /// <summary>The fishing markers, drawn under the GameMap transform (GameMap local space, as the compass
    /// icon) on the map's own layer so the Map Camera renders them. Created when fishing mode starts and
    /// destroyed when it ends.</summary>
    internal class MarkerLayer : MonoBehaviour
    {
        public static MarkerLayer Current { get; private set; }

        /// <summary>Marker height in GameMap units (a bench pin is about 1.5).</summary>
        public const float MarkerSize = 0.7f;
        /// <summary>Spots of one room and pool closer than this share a marker.</summary>
        public const float MergeRadius = MarkerSize * 0.5f;
        private const float BadgeSize = 0.45f;
        private const int SortingOrder = 20;
        private const float Z = -4f;  // in front of the room outlines and quest pins (z -3)

        private static readonly Color Neutral = new Color(0.55f, 0.55f, 0.6f, 1f);
        private static readonly Color Bright = Color.white;
        private static readonly Color DullColor = new Color(1f, 1f, 1f, 0.6f);

        private readonly List<FishingMarker> _markers = new List<FishingMarker>();
        public IReadOnlyList<FishingMarker> Markers => _markers;

        internal static void Install(FishingMode mode)
        {
            mode.Entered += () =>
            {
                Remove();
                var map = GameManager.instance != null ? GameManager.instance.gameMap : null;
                if (map == null) return;
                var go = new GameObject("ReelbugFishing Markers");
                go.layer = map.gameObject.layer;
                go.transform.SetParent(map.transform, false);
                Current = go.AddComponent<MarkerLayer>();
                Current.Build(map, mode.Progress);
            };
            mode.Exited += Remove;
        }

        private static void Remove()
        {
            if (Current != null) Destroy(Current.gameObject);
            Current = null;
        }

        private void Build(GameMap map, PlayerProgress progress)
        {
            var spots = Plugin.Data.Spots;
            int unmapped = 0, unplaced = 0, hidden = 0;
            bool Position(Spot s, out float x, out float y)
            {
                x = y = 0;
                if (!MapGeometry.TryGetMapPosition(map, s, out var p)) { unplaced++; return false; }
                if (!MapGeometry.IsSceneMapped(map, s)) { unmapped++; return false; }
                if (!MapGeometry.IsSceneDrawn(map, s)) { hidden++; return false; }
                x = p.x;
                y = p.y;
                return true;
            }
            var plan = MarkerPlan.Build(spots, GameStateReader.IsVariantLive, Position,
                Plugin.Cfg.ShowUnreachableSpots.Value, MergeRadius, s => !Plugin.Odds.NothingBites(s.Group));

            var water = GameUi.FindSprite(GameUi.WaterMarker);
            var lava = GameUi.FindSprite(GameUi.LavaMarker);
            foreach (var g in plan)
            {
                var status = MarkerPlan.Combine(g.Spots.Select(s => CatchStatus.Evaluate(s, Plugin.Odds, progress)).ToList());
                var marker = new FishingMarker
                {
                    Spots = g.Spots, Keys = g.Keys, Status = status, LocalPos = new Vector2(g.X, g.Y), Unreachable = g.Unreachable,
                };
                marker.Go = MakeMarker(g.Spots[0].IsLava ? lava : water, marker);
                _markers.Add(marker);
            }
            int shown = _markers.Sum(m => m.Keys.Count);
            Plugin.Log.LogInfo($"Fishing markers: {_markers.Count} markers for {shown} spots; {unmapped} in unmapped rooms, {hidden} in rooms the map hides, "
                               + $"{unplaced} not placeable; {_markers.Count(m => m.Status.Dull)} dull"
                               + (water == null || lava == null ? "; marker sprite missing" : ""));
        }

        private GameObject MakeMarker(Sprite sprite, FishingMarker m)
        {
            var go = new GameObject("Fishing Marker " + m.Keys[0]);
            go.layer = gameObject.layer;
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(m.LocalPos.x, m.LocalPos.y, Z);
            float scale = sprite != null && sprite.bounds.size.y > 0 ? MarkerSize / sprite.bounds.size.y : 1f;
            go.transform.localScale = new Vector3(scale, scale, 1f);

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = SortingOrder;
            sr.color = m.Unreachable || m.Status.Dull ? DullColor : Color.Lerp(Neutral, Bright, Mathf.Sqrt((float)m.Status.PNew));

            var col = go.AddComponent<CircleCollider2D>();
            col.isTrigger = true;
            col.radius = MarkerSize * 0.5f / scale;

            if (m.Status.BadgeLure != null && !m.Unreachable)
            {
                var badgeSprite = GameUi.FindSprite(m.Status.BadgeLure == Lure.Lava ? GameUi.LavaMarker : GameUi.LifebloodBadge);
                if (badgeSprite != null)
                {
                    var b = new GameObject("Badge");
                    b.layer = go.layer;
                    b.transform.SetParent(go.transform, false);
                    float bs = BadgeSize / badgeSprite.bounds.size.y / scale;
                    b.transform.localScale = new Vector3(bs, bs, 1f);
                    b.transform.localPosition = new Vector3(MarkerSize * 0.4f / scale, -MarkerSize * 0.35f / scale, -0.01f);
                    var bsr = b.AddComponent<SpriteRenderer>();
                    bsr.sprite = badgeSprite;
                    bsr.sortingOrder = SortingOrder + 1;
                }
            }
            return go;
        }
    }
}
