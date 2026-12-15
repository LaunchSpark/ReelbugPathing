using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GlobalEnums;
using ReelbugFishing.Core;
using ReelbugFishing.Game;
using TeamCherry.NestedFadeGroup;
using TMProOld;
using UnityEngine;

namespace ReelbugFishing.Fishing
{
    /// <summary>The Journal-style odds panel beside the fishing cursor, shown while the cursor is locked on a
    /// marker. Only game strings (area, species and item names), game sprites, numbers and symbols
    /// (% × ∞ ~ ? !) appear in it; the one exception is the English unreachable note, shown only with
    /// ShowUnreachableSpots on.</summary>
    internal class FishingPanel : MonoBehaviour
    {
        public static FishingPanel Current { get; private set; }

        // Layout, in the marker menu's (HUD) units (about 64 px each at 1080p).
        private const float Width = 9.5f;
        private const float Pad = 0.45f;
        private const float Row = 0.75f;
        private const float Icon = 0.64f;
        private const float TitleSize = 7f;
        private const float BodySize = 5.5f;
        private const float Gap = 0.9f;          // between the cursor and the panel
        private const int Order = 200;           // above the map quads (MeshSortingOrder) and the cursor
        private const float GreyAlpha = 0.45f;   // a lure the player doesn't own
        private const float CaughtAlpha = 0.5f;

        private static readonly Color BoardColor = new Color(0.03f, 0.03f, 0.04f, 0.95f);
        private static Sprite _fill;
        /// <summary>A one-unit white square to tint: a fill, not art.</summary>
        private static Sprite Fill => _fill != null ? _fill
            : _fill = UnityEngine.Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f);

        private FishingCursor _cursor;
        private InventoryMapManager _mapManager;
        private NestedFadeGroupBase _fade;
        private TextMeshPro _titleSource, _bodySource;
        private Transform _content;
        private float _height;
        private PanelModel _model;
        private float _nextRefresh;
        private readonly List<(Renderer R, Color C)> _sprites = new List<(Renderer, Color)>();
        private readonly List<(TMP_Text T, Color C)> _texts = new List<(TMP_Text, Color)>();
        private readonly List<SpriteRenderer> _pulsing = new List<SpriteRenderer>();
        private int _sortingLayer;

        internal static void Install(FishingMode mode)
        {
            mode.Entered += () =>
            {
                Remove();
                var cursor = FishingCursor.Current;
                if (cursor == null || cursor.Cursor == null) return;
                var go = new GameObject("ReelbugFishing Panel");
                go.layer = cursor.Cursor.gameObject.layer;
                go.transform.SetParent(cursor.Cursor.parent, false);
                Current = go.AddComponent<FishingPanel>();
                Current.Begin(cursor, mode.Map);
            };
            mode.Exited += Remove;
        }

        private static void Remove()
        {
            if (Current == null) return;
            if (Current._cursor != null) Current._cursor.LockChanged -= Current.OnLock;
            Destroy(Current.gameObject);
            Current = null;
        }

        private void Begin(FishingCursor cursor, InventoryMapManager mapManager)
        {
            _cursor = cursor;
            _mapManager = mapManager;
            _titleSource = GameUi.FindJournalText("Text Name");
            _bodySource = GameUi.FindJournalText("Text Desc");
            if (_titleSource == null || _bodySource == null) Plugin.Log.LogWarning("Journal text not found: the panel has no text");
            var cursorSprite = cursor.Cursor.GetComponentInChildren<SpriteRenderer>(true);
            _sortingLayer = cursorSprite != null ? cursorSprite.sortingLayerID : 0;
            _fade = Resources.FindObjectsOfTypeAll<NestedFadeGroupBase>()
                        .FirstOrDefault(g => g != null && g.name == "Game Map Quads" && g.gameObject.scene.IsValid())
                    ?? (mapManager != null ? mapManager.GetComponent<NestedFadeGroupBase>() : null);
            cursor.LockChanged += OnLock;
            OnLock(cursor.LockedMarker);
        }

        private void OnLock(FishingMarker marker)
        {
            Clear();
            _model = null;
            if (marker == null || FishingMode.Instance == null || FishingMode.Instance.Progress == null) return;
            _model = PanelModel.Build(marker.Spots, Plugin.Odds, FishingMode.Instance.Progress, StaleDataMonitor.Stale);
            Plugin.Log.LogInfo($"Fishing panel: {_model.Group} [{string.Join(", ", marker.Keys)}] P(new) {_model.PNew:0.000}; "
                               + string.Join("; ", _model.Sections.Select(s =>
                                   $"{s.Lure} {s.Rows.Sum(r => r.Probability) * 100:0.0}% in {s.Rows.Count} rows"
                                   + (s.Calculating ? " (calculating)" : ""))));
            Draw(marker);
        }

        private void Update()
        {
            if (_cursor == null || _cursor.Cursor == null) return;
            if (_model != null && _model.Sections.Any(s => s.Calculating) && Time.unscaledTime >= _nextRefresh)
            {
                _nextRefresh = Time.unscaledTime + 1f;
                OnLock(_cursor.LockedMarker);
            }
            Place();
            float fade = _fade != null ? _fade.AlphaTotal : 1f;
            float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 4f);
            foreach (var (r, c) in _sprites)
                if (r != null) SetAlpha(r, c, fade * (_pulsing.Contains(r as SpriteRenderer) ? pulse : 1f));
            foreach (var (t, c) in _texts)
                if (t != null) t.color = new Color(c.r, c.g, c.b, c.a * fade);
        }

        private static void SetAlpha(Renderer r, Color c, float a)
        {
            if (r is SpriteRenderer sr) sr.color = new Color(c.r, c.g, c.b, c.a * a);
        }

        /// <summary>Beside the cursor on the side with more room, clamped to the cursor's bounds (the map view).</summary>
        private void Place()
        {
            if (_content == null) return;
            var m = _cursor.Menu;
            Vector2 c = _cursor.Cursor.localPosition;
            bool right = (m.placementCursorMaxX - c.x) >= (c.x - m.placementCursorMinX);
            float x = right ? c.x + Gap : c.x - Gap - Width;
            float top = Mathf.Clamp(c.y + _height * 0.5f, m.placementCursorMinY + _height, m.placementCursorMaxY);
            transform.localPosition = new Vector3(x, top, _cursor.Cursor.localPosition.z - 0.5f);
        }

        private void Clear()
        {
            if (_content != null) Destroy(_content.gameObject);
            _content = null;
            _sprites.Clear();
            _texts.Clear();
            _pulsing.Clear();
        }

        // ---- drawing -------------------------------------------------------------------------------------

        private void Draw(FishingMarker marker)
        {
            var content = new GameObject("Content");
            content.layer = gameObject.layer;
            content.transform.SetParent(transform, false);
            _content = content.transform;
            var m = _model;
            float y = -Pad;

            // Header: area name and the water or lava icon.
            var areaName = AreaName(marker);
            bool lava = marker.Spots[0].IsLava;
            Sprite(GameUi.FindSprite(lava ? GameUi.LavaMarker : GameUi.WaterMarker), new Vector2(Width - Pad - Icon * 0.5f, y - Row * 0.5f), Icon * 1.3f, Color.white);
            if (areaName != null) Text(true, areaName, new Vector2(Pad, y - Row * 0.5f), Width - 2 * Pad - Icon * 1.5f, false, TitleSize, Color.white);
            y -= Row * 1.15f;

            // Subheader: P(new) and the bite stock.
            Sprite(GameUi.FindSprite(GameUi.NewOrb), new Vector2(Pad + Icon * 0.4f, y - Row * 0.5f), Icon * 0.75f, GameUi.NewOrbColor);
            Text(false, Pct0(m.PNew), new Vector2(Pad + Icon, y - Row * 0.5f), 2f, false, BodySize, Color.white);
            string stock = m.NeverDepletes ? "∞" : m.BitesPerRest.HasValue ? "~" + m.BitesPerRest.Value.ToString(CultureInfo.InvariantCulture) : null;
            if (stock != null)
            {
                Text(false, stock, new Vector2(Width - Pad, y - Row * 0.5f), 1.6f, true, BodySize, Color.white);
                Sprite(GameUi.FindSprite(GameUi.Bench), new Vector2(Width - Pad - 1.0f - Icon * 0.5f, y - Row * 0.5f), Icon, Color.white);
            }
            y -= Row;

            foreach (var section in m.Sections)
            {
                y = Divider(section, y);
                float a = section.LureOwned ? 1f : GreyAlpha;
                foreach (var row in section.Rows)
                {
                    DrawRow(row, y, a);
                    y -= Row;
                }
            }

            if (m.NoData || m.Stale)
            {
                Text(false, "!", new Vector2(Width - Pad, y - Row * 0.5f), 1f, true, TitleSize, GameUi.NewOrbColor);
                y -= Row;
            }
            if (m.Unreachable != null && Plugin.Cfg.ShowUnreachableSpots.Value)
            {
                // Developer view only: the one English text the mod shows (spec: unreachable spots).
                var note = Text(false, m.Unreachable.Note, new Vector2(Pad, y - Row * 0.5f), Width - 2 * Pad, false, BodySize * 0.8f, Color.white);
                if (note != null)
                {
                    note.enableWordWrapping = true;
                    note.alignment = TextAlignmentOptions.TopLeft;
                    var tc = note.GetComponent<TextContainer>();
                    if (tc != null) { tc.height = Row * 3f; tc.pivot = new Vector2(0f, 1f); }
                    note.transform.localPosition = new Vector3(Pad, y, 0f);
                }
                y -= Row * 3f;
            }
            _height = -y + Pad;

            // Backboard: a plain dark fill (the game's black_solid is see-through), edged top and bottom with the
            // Journal divider.
            var b = Sprite(Fill, new Vector2(Width * 0.5f, -_height * 0.5f), 1f, BoardColor, Order - 2);
            b.transform.localScale = new Vector3(Width, _height, 1f);
            var edge = GameUi.FindSprite(GameUi.Divider);
            if (edge != null)
                foreach (var ey in new[] { 0f, -_height })
                {
                    var e = Sprite(edge, new Vector2(Width * 0.5f, ey), 1f, Color.white, Order - 1);
                    e.transform.localScale = new Vector3(Width / edge.bounds.size.x, 1.25f, 1f);
                }
            Place();
        }

        private float Divider(PanelSection s, float y)
        {
            float mid = y - Row * 0.5f;
            float a = s.LureOwned ? 1f : GreyAlpha;
            var line = GameUi.FindSprite(GameUi.Divider);
            if (line != null)
            {
                var d = Sprite(line, new Vector2(Width * 0.5f, mid), 1f, new Color(1f, 1f, 1f, a));
                d.transform.localScale = new Vector3((Width - 2 * Pad) / line.bounds.size.x, 1.25f, 1f);
            }
            var icon = Sprite(GameUi.FindSprite(LureSprite(s.Lure)), new Vector2(Width * 0.5f, mid), Icon * 1.3f, new Color(1f, 1f, 1f, a), Order + 1);
            if (s.Calculating && icon != null) _pulsing.Add(icon);
            if (s.RollsPerCatch.HasValue)
                Text(false, "×" + s.RollsPerCatch.Value.ToString("0.0", CultureInfo.InvariantCulture),
                    new Vector2(Width * 0.5f + Icon, mid), 2f, false, BodySize, new Color(1f, 1f, 1f, a));
            if (s.ConditionUnknown)
                Text(true, "?", new Vector2(Width * 0.5f - Icon, mid), 1f, true, TitleSize, new Color(1f, 1f, 1f, a));
            return y - Row * 1.1f;
        }

        private void DrawRow(PanelRow row, float y, float sectionAlpha)
        {
            float mid = y - Row * 0.5f;
            float a = sectionAlpha * (row.Caught ? CaughtAlpha : 1f);
            var white = new Color(1f, 1f, 1f, a);
            float pctRight = Width - Pad - Icon * 1.3f;
            switch (row.Kind)
            {
                case RowKind.Species:
                case RowKind.OneOff:
                {
                    Item(row.ReelbugId, out var name, out var icon);
                    Sprite(icon, new Vector2(Pad + Icon * 0.5f, mid), Icon, white);
                    if (name != null) Text(false, name, new Vector2(Pad + Icon * 1.3f, mid), pctRight - 2.2f - Pad - Icon * 1.3f, false, BodySize, white);
                    Text(false, row.Kind == RowKind.OneOff ? Pct0(row.Probability) : Pct1(row.Probability), new Vector2(pctRight, mid), 2.2f, true, BodySize, white);
                    if (row.Kind == RowKind.Species)
                    {
                        if (row.Caught) Sprite(GameUi.FindSprite(GameUi.CaughtDot), new Vector2(Width - Pad - Icon * 0.45f, mid), Icon * 0.45f, white);
                        else Sprite(GameUi.FindSprite(GameUi.NewOrb), new Vector2(Width - Pad - Icon * 0.45f, mid), Icon * 0.75f,
                            new Color(GameUi.NewOrbColor.r, GameUi.NewOrbColor.g, GameUi.NewOrbColor.b, a));
                    }
                    break;
                }
                case RowKind.Junk:
                {
                    Sprite icon = null;
                    foreach (var id in row.ReelbugIds ?? Array.Empty<string>())
                    {
                        Item(id, out _, out icon);
                        if (icon != null) break;
                    }
                    Sprite(icon ?? GameUi.FindSprite(GameUi.JunkFallback), new Vector2(Pad + Icon * 0.5f, mid), Icon, white);
                    Text(false, Pct1(row.Probability), new Vector2(pctRight, mid), 2.2f, true, BodySize, white);
                    break;
                }
            }
        }

        // ---- game lookups --------------------------------------------------------------------------------

        private string AreaName(FishingMarker marker)
        {
            var map = GameManager.instance != null ? GameManager.instance.gameMap : null;
            MapZone zone;
            bool ok = map != null ? MapGeometry.TryGetMapZone(map, marker.Spots[0], out zone) : MapGeometry.TryParseZone(_model.MapZone, out zone);
            if (!ok || zone == MapZone.NONE) return null;
            if (!TeamCherry.Localization.Language.Has(zone.ToString(), "Map Zones")) return null;
            return TeamCherry.Localization.Language.Get(zone.ToString(), "Map Zones").Replace("<br>", string.Empty);  // as GameMap does
        }

        /// <summary>Localised name and icon of a species or item outcome; for the Plasmidia boss catch (no
        /// item) its Hunter's Journal record.</summary>
        private static void Item(string reelbugId, out string name, out Sprite icon)
        {
            name = null;
            icon = null;
            if (reelbugId == null || !Plugin.Data.Reelbugs.TryGetValue(reelbugId, out var info)) return;
            if (info.Collectible != null)
            {
                var item = CollectableItemManager.GetItemByName(info.Collectible);
                if (item != null)
                {
                    name = item.GetDisplayName(CollectableItem.ReadSource.Inventory);
                    icon = item.GetIcon(CollectableItem.ReadSource.Inventory);
                }
                return;
            }
            if (info.Behaviour == "Boss")
            {
                var record = Resources.FindObjectsOfTypeAll<EnemyJournalRecord>().FirstOrDefault(r => r != null && r.name == GameUi.BossJournalRecord);
                if (record != null)
                {
                    name = record.DisplayName;
                    icon = record.IconSprite;
                }
            }
        }

        private static string LureSprite(Lure lure) =>
            lure == Lure.Lava ? GameUi.LavaMarker : lure == Lure.Lifeblood ? GameUi.LifebloodBadge : GameUi.WaterMarker;

        private static string Pct0(double p) =>
            p > 0 && p < 0.005 ? "<1%" : (p * 100).ToString("0", CultureInfo.InvariantCulture) + "%";

        private static string Pct1(double p) =>
            p > 0 && p < 0.0005 ? "<0.1%" : (p * 100).ToString("0.0", CultureInfo.InvariantCulture) + "%";

        // ---- primitives ----------------------------------------------------------------------------------

        private SpriteRenderer Sprite(Sprite sprite, Vector2 pos, float height, Color color, int order = Order)
        {
            if (sprite == null) return null;
            var go = new GameObject(sprite.name);
            go.layer = gameObject.layer;
            go.transform.SetParent(_content, false);
            go.transform.localPosition = new Vector3(pos.x, pos.y, 0f);
            float s = sprite.bounds.size.y > 0 ? height / sprite.bounds.size.y : 1f;
            go.transform.localScale = new Vector3(s, s, 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingLayerID = _sortingLayer;
            sr.sortingOrder = order;
            sr.color = color;
            _sprites.Add((sr, color));
            return sr;
        }

        /// <summary>A clone of the Journal's title or body text (its font, material and language font switch).
        /// pos is the left edge, or the right edge when alignRight, at the row's middle.</summary>
        private TextMeshPro Text(bool title, string text, Vector2 pos, float width, bool alignRight, float size, Color color)
        {
            var source = title ? _titleSource : _bodySource;
            if (source == null || string.IsNullOrEmpty(text)) return null;
            var go = Instantiate(source.gameObject, _content, false);
            go.name = title ? "Title" : "Text";
            foreach (var b in go.GetComponents<MonoBehaviour>())
                if (!(b is TMP_Text) && !(b is TextContainer) && !(b is ChangeFontByLanguage)) b.enabled = false;
            // The Journal's objects are inactive while its pane is closed: activate first, since activation
            // (Awake) resets text and size set before it.
            go.SetActive(true);
            go.transform.localPosition = new Vector3(pos.x, pos.y, 0f);
            go.transform.localScale = Vector3.one;
            go.transform.localRotation = Quaternion.identity;
            var tc = go.GetComponent<TextContainer>();
            if (tc != null)
            {
                tc.width = width;
                tc.height = Row * 1.6f;  // the Journal title font is taller than a row; overflow would hide it
                tc.pivot = new Vector2(alignRight ? 1f : 0f, 0.5f);
            }
            var t = go.GetComponent<TextMeshPro>();
            t.enableWordWrapping = false;
            t.OverflowMode = TextOverflowModes.Ellipsis;
            t.alignment = alignRight ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft;
            // Font size comes from the Journal object (ChangeFontByLanguage sets it per language).
            t.text = text;
            t.color = color;
            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.enabled = true;  // copied disabled from the hidden Journal pane
                mr.sortingLayerID = _sortingLayer;
                mr.sortingOrder = Order + 1;
            }
            t.ForceMeshUpdate();
            _texts.Add((t, color));
            return t;
        }
    }
}
