using System;
using System.Collections.Generic;
using ReelbugFishing.Core;
using UnityEngine;

namespace ReelbugFishing.Fishing
{
    /// <summary>The fishing-mode cursor: a copy of the marker menu's placement cursor that moves and pans the
    /// map the way MapMarkerMenu.PanMap does (gamecode/decompiled/MapMarkerMenu.cs), and is pulled onto the
    /// nearest fishing marker it overlaps while the stick is idle. Created when fishing mode starts and
    /// destroyed when it ends. Submit is swallowed by MapPatches while fishing.</summary>
    internal class FishingCursor : MonoBehaviour
    {
        public static FishingCursor Current { get; private set; }

        public FishingMarker LockedMarker { get; private set; }
        public event Action<FishingMarker> LockChanged;
        /// <summary>The cursor visual, in the marker menu's space (HUD), and the menu whose cursor bounds
        /// frame the map view.</summary>
        public Transform Cursor => _cursor;
        public MapMarkerMenu Menu => _menu;

        private MapMarkerMenu _menu;
        private GameMap _map;
        private InputHandler _input;
        private Transform _cursor;
        private float _cursorRadius;

        internal static void Install(FishingMode mode)
        {
            mode.Entered += () =>
            {
                Remove();
                var map = GameManager.instance != null ? GameManager.instance.gameMap : null;
                var menu = mode.Map != null ? mode.Map.GetComponentInChildren<MapMarkerMenu>(true) : null;
                if (map == null || menu == null || menu.placementCursor == null)
                {
                    Plugin.Log.LogWarning($"Fishing cursor not created: map {(map != null)}, marker menu {(menu != null)}");
                    return;
                }
                var go = new GameObject("ReelbugFishing Cursor");
                go.transform.SetParent(mode.transform, false);
                Current = go.AddComponent<FishingCursor>();
                Current.Begin(map, menu);
            };
            mode.Exited += () =>
            {
                var mapManager = mode.Map;
                bool stillZoomedIn = Current != null && FishingMode.IsIdleZoomedIn(mapManager);
                var map = Current != null ? Current._map : null;
                Remove();
                if (stillZoomedIn && map != null) map.StartPan();  // the FSM only restarts panning on entering "Zoomed In"
            };
        }

        private static void Remove()
        {
            if (Current == null) return;
            if (Current._cursor != null) Destroy(Current._cursor.gameObject);
            Destroy(Current.gameObject);
            Current = null;
        }

        private void Begin(GameMap map, MapMarkerMenu menu)
        {
            _map = map;
            _menu = menu;
            _input = GameManager.instance.GetComponent<InputHandler>();

            var source = menu.placementCursor;
            var copy = Instantiate(source, source.transform.parent, false);
            copy.name = "ReelbugFishing Cursor Visual";
            _cursorRadius = 0f;
            // The game's Placement Box carries a CircleCollider2D (InvMarkerCollide); read its reach before removing it.
            foreach (var col in copy.GetComponentsInChildren<Collider2D>(true))
            {
                var scale = col.transform.lossyScale;
                float r = col is CircleCollider2D circle ? circle.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y))
                    : col is BoxCollider2D box ? Mathf.Min(Mathf.Abs(box.size.x * scale.x), Mathf.Abs(box.size.y * scale.y)) * 0.5f
                    : 0f;
                _cursorRadius = Mathf.Max(_cursorRadius, r);
            }
            // Keep only the look: no placement behaviour, no FSMs, no colliders touching map markers.
            foreach (var c in copy.GetComponentsInChildren<Collider2D>(true)) Destroy(c);
            foreach (var b in copy.GetComponentsInChildren<MonoBehaviour>(true)) b.enabled = false;
            _cursor = copy.transform;
            _cursor.localPosition = menu.placementCursorOrigin;
            copy.SetActive(true);

            map.StopPan();  // the stick drives the cursor now, as in the marker menu
            Plugin.Log.LogInfo($"Fishing cursor on (cursor radius {_cursorRadius:0.00}, parent active {source.transform.parent.gameObject.activeInHierarchy})");
        }

        private void Update()
        {
            if (_cursor == null || _map == null) return;
            bool moving = Pan();
            var nearest = NearestOverlapping(out var target);
            if (!moving && nearest != null)
                _cursor.SetPosition2D(Vector2.Lerp(_cursor.position, target, _menu.markerPullSpeed * Time.unscaledDeltaTime));
            if (nearest != LockedMarker)
            {
                LockedMarker = nearest;
                LockChanged?.Invoke(nearest);
            }
        }

        /// <summary>Test channel only: pan the map so the marker sits at the cursor's start point, and put the
        /// cursor on it.</summary>
        internal void JumpTo(FishingMarker marker)
        {
            if (marker?.Go == null || _cursor == null) return;
            Vector2 offset = _map.transform.parent.position;
            Vector2 origin = _cursor.parent.TransformPoint(_menu.placementCursorOrigin);
            Vector2 delta = origin - ((Vector2)marker.Go.transform.position - offset);
            Vector2 local = _map.transform.parent.InverseTransformVector(delta);
            _map.transform.SetLocalPosition2D((Vector2)_map.transform.localPosition + local);
            _map.KeepWithinBounds(_map.transform.localScale);
            _cursor.SetPosition2D((Vector2)marker.Go.transform.position - offset);
        }

        /// <summary>MapMarkerMenu.PanMap at the zoomed map's own scale: move the cursor; at the cursor bounds,
        /// move the map instead.</summary>
        private bool Pan()
        {
            var stick = _input.GetSticksInput(out bool rightStick);
            if (stick.magnitude <= Mathf.Epsilon) return false;
            float speed = rightStick ? _menu.panSpeed * 2f : _menu.panSpeed;
            var delta = stick * (speed * Time.unscaledDeltaTime);
            Vector2 pos = (Vector2)_cursor.localPosition + delta;
            Vector2 mapPos = _map.transform.localPosition;
            Reach(out float minX, out float maxX, out float minY, out float maxY);
            if (pos.x < minX) { pos.x = minX; mapPos.x -= delta.x; }
            else if (pos.x > maxX) { pos.x = maxX; mapPos.x -= delta.x; }
            if (pos.y < minY) { pos.y = minY; mapPos.y -= delta.y; }
            else if (pos.y > maxY) { pos.y = maxY; mapPos.y -= delta.y; }
            _cursor.SetLocalPosition2D(pos);
            if (_map.CanStartPan())
            {
                _map.transform.SetLocalPosition2D(mapPos);
                _map.KeepWithinBounds(_map.transform.localScale);
            }
            return true;
        }

        /// <summary>The cursor's bounds: the marker menu's, stretched to the farthest marker on any side the map
        /// can't pan toward (CursorReach). The game's own pin cursor gets the same reach from its marker zoom
        /// bounds; fishing keeps the ordinary zoomed bounds, which on a small island stop short of the edges.</summary>
        private void Reach(out float minX, out float maxX, out float minY, out float maxY)
        {
            var xs = new List<float>();
            var ys = new List<float>();
            var layer = MarkerLayer.Current;
            if (layer != null)
            {
                Vector2 offset = _map.transform.parent.position;
                foreach (var m in layer.Markers)
                {
                    if (m.Go == null) continue;
                    Vector2 local = _cursor.parent.InverseTransformPoint((Vector2)m.Go.transform.position - offset);
                    xs.Add(local.x);
                    ys.Add(local.y);
                }
            }
            bool pans = _map.CanStartPan();
            // Cursor left/down moves the map right/up (Pan): the map is at its limit when it can't go that way.
            (minX, maxX) = CursorReach.Extend(_menu.placementCursorMinX, _menu.placementCursorMaxX,
                !pans || !CanMapMove(new Vector2(1f, 0f)), !pans || !CanMapMove(new Vector2(-1f, 0f)), xs);
            (minY, maxY) = CursorReach.Extend(_menu.placementCursorMinY, _menu.placementCursorMaxY,
                !pans || !CanMapMove(new Vector2(0f, 1f)), !pans || !CanMapMove(new Vector2(0f, -1f)), ys);
        }

        private bool CanMapMove(Vector2 direction)
        {
            const float step = 0.01f;
            Vector3 at = _map.transform.localPosition;
            Vector3 to = at + (Vector3)(direction * step);
            Vector3 clamped = _map.GetClampedPosition(to, _map.transform.localScale);
            return Vector2.Dot((Vector2)(clamped - at), direction) > step * 0.5f;
        }

        /// <summary>The fishing marker nearest the cursor among those it overlaps, and where the cursor goes to
        /// sit on it. Markers live in the map's render space; the cursor sits in the HUD, offset by the map
        /// parent's position (the conversion MapMarkerMenu uses).</summary>
        private FishingMarker NearestOverlapping(out Vector2 target)
        {
            target = default;
            var layer = MarkerLayer.Current;
            if (layer == null) return null;
            Vector2 offset = _map.transform.parent.position;
            Vector2 cursorInMap = (Vector2)_cursor.position + offset;
            FishingMarker best = null;
            float bestDist = float.MaxValue;
            foreach (var m in layer.Markers)
            {
                if (m.Go == null) continue;
                Vector2 p = m.Go.transform.position;
                float d = Vector2.Distance(cursorInMap, p);
                float reach = MarkerLayer.MarkerSize * 0.5f * Mathf.Abs(m.Go.transform.lossyScale.y / m.Go.transform.localScale.y) + _cursorRadius;
                if (d > reach || d >= bestDist) continue;
                best = m;
                bestDist = d;
                target = p - offset;
            }
            return best;
        }
    }
}
