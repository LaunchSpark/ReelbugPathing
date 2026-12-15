// Harmony patches for fishing mode. Methods chosen from gamecode/decompiled and the map's
// "UI Control" FSM (gamecode/fsms/inventory/map_ui_control.txt):
//
//   InventoryMapManager.SuperButtonSelected   prefix: the S/Super cycle step (SuperCycle.Decide). On
//                                             keyboard the map's Super action is the Needolin key
//                                             (DreamNail, default D: Platform.GetMenuAction), not S.
//   InventoryMapManager.UpdateKeyPromptState  postfix: S prompt shows the fishing sprite when the next
//                                             press enters fishing mode; the game's keyShowText while
//                                             fishing; the map key stays hidden while fishing.
//   InventoryPaneInput.PressCancel            prefix: Back while fishing leaves fishing mode and is
//                                             swallowed, so the FSM's "Zoomed In" never gets UI CANCEL
//                                             (which would zoom out) and the inventory stays open.
//   InventoryPaneInput.PressSubmit            prefix: Confirm is swallowed while fishing, so "Zoomed In"
//                                             never reaches "Have Markers?" -> OpenMarkerMenu. Blocking
//                                             here instead of MapMarkerMenu.Open keeps the FSM out of
//                                             "Marker Select Menu", where a skipped Open would strand it.
//   InventoryMapManager.MoveSelection / MoveSelectionPage   prefix: no map selection moves while fishing.
//   MapPin.ApplyState                         prefix: any pin refresh while fishing applies None, so pins
//                                             re-shown by the game (MapPin.IsActive) stay hidden.
//   Exits: InventoryMapManager.ZoomOut (prefix), InventoryMapManager.OnDisable (pane change, inventory
//          close), InventoryPaneBase.PaneEnd (pane change), GameMap.SetIsZoomed(false).
//          FishingMode.Update also exits when the map is no longer active and zoomed.
using System;
using HarmonyLib;
using ReelbugFishing.Core;
using TMProOld;
using UnityEngine;

namespace ReelbugFishing.Fishing
{
    internal static class MapPatches
    {
        private static readonly Action<InventoryMapManager, bool> UpdateKeyPromptState =
            AccessTools.MethodDelegate<Action<InventoryMapManager, bool>>(AccessTools.Method(typeof(InventoryMapManager), "UpdateKeyPromptState"));
        private static readonly AccessTools.FieldRef<InventoryMapManager, TMP_Text> KeyText =
            AccessTools.FieldRefAccess<InventoryMapManager, TMP_Text>("keyText");
        private static readonly AccessTools.FieldRef<InventoryMapManager, GameObject> KeyParent =
            AccessTools.FieldRefAccess<InventoryMapManager, GameObject>("keyParent");
        private static readonly AccessTools.FieldRef<InventoryMapManager, TeamCherry.Localization.LocalisedString> KeyShowText =
            AccessTools.FieldRefAccess<InventoryMapManager, TeamCherry.Localization.LocalisedString>("keyShowText");

        /// <summary>The sprite the S prompt shows in place of its label when the next press enters
        /// fishing mode. Task 11 points this at the water marker sprite.</summary>
        internal static Func<Sprite> PromptSprite = PromptSprites.Fallback;

        private const string PromptIconName = "ReelbugFishing Prompt Icon";

        private static bool IsMapPane(Component c) => c != null && c.GetComponent<InventoryMapManager>() != null;

        internal static void RefreshKeyPrompt(InventoryMapManager map)
        {
            if (map != null && map.isActiveAndEnabled) UpdateKeyPromptState(map, false);
        }

        [HarmonyPatch(typeof(InventoryMapManager), nameof(InventoryMapManager.SuperButtonSelected))]
        private static class SuperButton
        {
            private static bool Prefix(InventoryMapManager __instance, ref bool __result)
            {
                var mode = FishingMode.Instance;
                if (mode == null || !FishingMode.MapIsZoomed(__instance)) return true;
                mode.Map = __instance;
                switch (SuperCycle.Decide((int)MapPin.CurrentState, mode.Active, Plugin.Cfg.AddToSuperCycle.Value))
                {
                    case SuperAction.EnterFishing:
                        // If fishing mode can't start (player state not ready), the game's own step runs.
                        if (!mode.TryEnter()) return true;
                        UpdateKeyPromptState(__instance, true);
                        __result = true;
                        return false;
                    case SuperAction.ExitFishing:
                        mode.Exit("pin-cycle button");
                        if (MapPin.CurrentState == MapPin.PinVisibilityStates.None) MapPin.CycleState();
                        UpdateKeyPromptState(__instance, true);
                        __result = true;
                        return false;
                    default:
                        return true;
                }
            }
        }

        [HarmonyPatch(typeof(InventoryMapManager), "UpdateKeyPromptState")]
        private static class KeyPrompt
        {
            // Runs inside the game's ZoomEnd: an exception here would abort the zoom coroutine and leave
            // the map stuck "zooming", so nothing may escape.
            private static void Postfix(InventoryMapManager __instance)
            {
                try { Apply(__instance); }
                catch (Exception e) { LogErrorOnce("S prompt", e); }
            }

            private static void Apply(InventoryMapManager __instance)
            {
                var text = KeyText(__instance);
                if (text == null) return;
                bool fishing = FishingMode.IsActive;
                bool showIcon = !fishing && FishingMode.MapIsZoomed(__instance)
                    && SuperCycle.Decide((int)MapPin.CurrentState, false, Plugin.Cfg.AddToSuperCycle.Value) == SuperAction.EnterFishing;
                if (fishing)
                {
                    text.text = KeyShowText(__instance);  // the next press gives PinsAndKey
                    var key = KeyParent(__instance);
                    if (key != null) key.SetActive(false);
                }
                SetPromptIcon(text, showIcon);
            }
        }

        /// <summary>Hides the label and shows the sprite at its place, or the reverse.</summary>
        private static void SetPromptIcon(TMP_Text text, bool showIcon)
        {
            var iconTf = text.transform.parent != null ? text.transform.parent.Find(PromptIconName) : null;
            var sprite = showIcon ? PromptSprite() : null;
            if (showIcon && sprite == null) showIcon = false;  // no sprite found: keep the game's label
            LogPromptOnce(showIcon, sprite, text);
            text.enabled = !showIcon;
            if (!showIcon)
            {
                if (iconTf != null) iconTf.gameObject.SetActive(false);
                return;
            }
            SpriteRenderer sr;
            if (iconTf == null)
            {
                var go = new GameObject(PromptIconName);
                go.layer = text.gameObject.layer;
                go.transform.SetParent(text.transform.parent, false);
                sr = go.AddComponent<SpriteRenderer>();
                iconTf = go.transform;
            }
            else sr = iconTf.GetComponent<SpriteRenderer>();
            sr.sprite = sprite;
            var textRenderer = text.GetComponent<Renderer>();
            if (textRenderer != null)
            {
                sr.sortingLayerID = textRenderer.sortingLayerID;
                sr.sortingOrder = textRenderer.sortingOrder;
            }
            // Size and place it on the label's rendered bounds (the label text is still set, only hidden).
            // textBounds throws while the label has no generated characters (first zoom of a session).
            var b = new Bounds(Vector3.zero, Vector3.zero);
            try
            {
                text.ForceMeshUpdate();
                if (text.textInfo != null && text.textInfo.characterCount > 0) b = text.textBounds;
            }
            catch (Exception) { b = new Bounds(Vector3.zero, Vector3.zero); }
            float height = b.size.y > 0.0001f ? b.size.y * 1.4f : text.fontSize * 0.1f;
            var spriteH = sprite.bounds.size.y > 0 ? sprite.bounds.size.y : 1f;
            iconTf.localRotation = text.transform.localRotation;
            iconTf.localScale = Vector3.Scale(text.transform.localScale, Vector3.one * (height / spriteH));
            iconTf.localPosition = text.transform.localPosition + Vector3.Scale(text.transform.localScale, b.center);
            sr.color = text.color;
            iconTf.gameObject.SetActive(true);
        }

        private static string _lastPromptLog;
        private static readonly System.Collections.Generic.HashSet<string> LoggedErrors = new System.Collections.Generic.HashSet<string>();

        internal static void LogErrorOnce(string where, Exception e)
        {
            if (LoggedErrors.Add(where + e.GetType().Name)) Plugin.Log.LogError($"{where}: {e}");
        }

        private static void LogPromptOnce(bool showIcon, Sprite sprite, TMP_Text text)
        {
            string msg = showIcon
                ? $"S prompt: icon '{sprite.name}' in place of the label (prompt visible: {text.gameObject.activeInHierarchy})"
                : (sprite == null && PromptSprite() == null ? "S prompt: game label (no icon sprite found)" : "S prompt: game label");
            if (msg == _lastPromptLog) return;
            _lastPromptLog = msg;
            Plugin.Log.LogInfo(msg);
        }

        [HarmonyPatch(typeof(InventoryPaneInput), "PressCancel")]
        private static class Cancel
        {
            private static bool Prefix(InventoryPaneInput __instance)
            {
                if (!FishingMode.IsActive || !IsMapPane(__instance)) return true;
                FishingMode.Instance.Exit("Back");
                return false;
            }
        }

        [HarmonyPatch(typeof(InventoryPaneInput), "PressSubmit")]
        private static class Submit
        {
            private static bool Prefix(InventoryPaneInput __instance) => !(FishingMode.IsActive && IsMapPane(__instance));
        }

        [HarmonyPatch(typeof(InventoryMapManager), nameof(InventoryMapManager.MoveSelection))]
        private static class MoveSelection
        {
            private static bool Prefix(ref bool __result)
            {
                if (!FishingMode.IsActive) return true;
                __result = true;
                return false;
            }
        }

        [HarmonyPatch(typeof(InventoryMapManager), nameof(InventoryMapManager.MoveSelectionPage))]
        private static class MoveSelectionPage
        {
            private static bool Prefix(ref bool __result)
            {
                if (!FishingMode.IsActive) return true;
                __result = true;
                return false;
            }
        }

        [HarmonyPatch(typeof(MapPin), "ApplyState")]
        private static class PinState
        {
            private static void Prefix(ref MapPin.PinVisibilityStates state)
            {
                if (FishingMode.IsActive) state = MapPin.PinVisibilityStates.None;
            }
        }

        [HarmonyPatch(typeof(InventoryMapManager), nameof(InventoryMapManager.ZoomOut))]
        private static class ZoomOutExit
        {
            private static void Prefix() => FishingMode.Instance?.Exit("zoom out");
        }

        [HarmonyPatch(typeof(InventoryMapManager), "OnDisable")]
        private static class DisableExit
        {
            private static void Prefix() => FishingMode.Instance?.Exit("map pane disabled");
        }

        [HarmonyPatch(typeof(InventoryPaneBase), nameof(InventoryPaneBase.PaneEnd))]
        private static class PaneEndExit
        {
            private static void Prefix(InventoryPaneBase __instance)
            {
                if (IsMapPane(__instance)) FishingMode.Instance?.Exit("pane end");
            }
        }

        [HarmonyPatch(typeof(GameMap), nameof(GameMap.SetIsZoomed))]
        private static class SetIsZoomedExit
        {
            private static void Postfix(bool isZoomed)
            {
                if (!isZoomed) FishingMode.Instance?.Exit("map unzoomed");
            }
        }
    }

    /// <summary>Stand-in prompt sprite until Task 11 adds the water marker: a reelbug species icon.</summary>
    internal static class PromptSprites
    {
        private static Sprite _cached;

        internal static Sprite Fallback()
        {
            if (_cached != null) return _cached;
            foreach (var item in Resources.FindObjectsOfTypeAll<CollectableItemReelbug>())
            {
                Sprite s = null;
                try { s = item.GetIcon(CollectableItem.ReadSource.Inventory); } catch (Exception) { }
                if (s == null) continue;
                if (_cached == null || string.CompareOrdinal(item.name, _cachedName) < 0)
                {
                    _cached = s;
                    _cachedName = item.name;
                }
            }
            return _cached;
        }

        private static string _cachedName;
    }
}
