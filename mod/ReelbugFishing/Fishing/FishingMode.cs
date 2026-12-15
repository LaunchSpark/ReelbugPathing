using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using ReelbugFishing.Core;
using ReelbugFishing.Game;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ReelbugFishing.Fishing
{
    /// <summary>Fishing mode of the zoomed-in inventory map: entered with the toggle key or the S cycle,
    /// hides the game's pins (without touching the saved pin state) and later hosts the markers,
    /// cursor and panel. Never writes player data.</summary>
    internal class FishingMode : MonoBehaviour
    {
        public static FishingMode Instance { get; private set; }

        public bool Active { get; private set; }
        /// <summary>Read on enter.</summary>
        public PlayerProgress Progress { get; private set; }
        public event Action Entered, Exited;

        private static readonly AccessTools.FieldRef<InventoryMapManager, bool> IsZoomed =
            AccessTools.FieldRefAccess<InventoryMapManager, bool>("isZoomed");
        private static readonly AccessTools.FieldRef<InventoryMapManager, Coroutine> ZoomRoutine =
            AccessTools.FieldRefAccess<InventoryMapManager, Coroutine>("zoomRoutine");
        private static readonly AccessTools.FieldRef<InventoryMapManager, PlayMakerFSM> ControlFsm =
            AccessTools.FieldRefAccess<InventoryMapManager, PlayMakerFSM>("controlFSM");
        private static readonly List<MapPin> ActivePins =
            (List<MapPin>)AccessTools.Field(typeof(MapPin), "_activePins").GetValue(null);
        private static readonly Action<MapPin, MapPin.PinVisibilityStates> ApplyState =
            AccessTools.MethodDelegate<Action<MapPin, MapPin.PinVisibilityStates>>(AccessTools.Method(typeof(MapPin), "ApplyState"));

        /// <summary>The map UI Control FSM state where the zoomed map is idle (no zoom animation,
        /// no marker menu): gamecode/fsms/inventory/map_ui_control.txt.</summary>
        private const string ZoomedInState = "Zoomed In";

        private InventoryMapManager _map;

        public static bool IsActive => Instance != null && Instance.Active;

        private void Awake() => Instance = this;

        /// <summary>The map manager is set by the patches whenever the game calls into it; found once
        /// otherwise (only on a key press).</summary>
        public InventoryMapManager Map
        {
            get
            {
                if (_map == null) _map = FindAnyObjectByType<InventoryMapManager>();
                return _map;
            }
            set => _map = value;
        }

        public static bool MapIsZoomed(InventoryMapManager map) => map != null && IsZoomed(map);

        /// <summary>Open, zoomed and with the map FSM in "Zoomed In" (not zooming out, no marker menu).</summary>
        internal static bool IsIdleZoomedIn(InventoryMapManager map) =>
            map != null && map.isActiveAndEnabled && IsZoomed(map) && ControlFsm(map)?.ActiveStateName == ZoomedInState;

        /// <summary>Zoomed, not animating, and the map FSM idle in "Zoomed In" (so the marker menu is closed).</summary>
        private bool MapIsIdleZoomed(InventoryMapManager map, out string why)
        {
            why = null;
            if (map == null || !map.isActiveAndEnabled) why = "map pane not open";
            else if (!IsZoomed(map)) why = "map not zoomed in";
            else if (ZoomRoutine(map) != null) why = "map still zooming";
            else
            {
                var fsm = ControlFsm(map);
                if (fsm != null && fsm.ActiveStateName != ZoomedInState) why = $"map busy ({fsm.ActiveStateName})";
            }
            return why == null;
        }

        public bool TryEnter()
        {
            if (Active) return true;
            if (!MapIsIdleZoomed(Map, out var why))
            {
                Plugin.Log.LogInfo($"Fishing mode not entered: {why}");
                return false;
            }
            var progress = GameStateReader.ReadProgress();
            if (progress == null)
            {
                Plugin.Log.LogInfo("Fishing mode not entered: player state not ready");
                return false;
            }
            Progress = progress;
            StaleDataMonitor.Check();
            Active = true;
            ApplyToPins(MapPin.PinVisibilityStates.None);
            MapPatches.RefreshKeyPrompt(Map);
            Plugin.Log.LogInfo($"Fishing mode on (pin state {(int)MapPin.CurrentState})");
            if (SafeEvents.Raise(Entered, e => MapPatches.LogErrorOnce("fishing mode enter", e))) return true;
            Exit("enter failed");  // roll back: pins back, no half-built markers, cursor or panel left behind
            return false;
        }

        /// <summary>Never throws: the exit patches call it from inside the game's own map methods, which
        /// must still run (a skipped ZoomOut would leave the map FSM stuck).</summary>
        public void Exit(string reason)
        {
            if (!Active) return;
            Active = false;
            try
            {
                ApplyToPins(MapPin.CurrentState);
                MapPatches.RefreshKeyPrompt(_map);
            }
            catch (Exception e) { MapPatches.LogErrorOnce("fishing mode exit", e); }
            Plugin.Log.LogInfo($"Fishing mode off: {reason} (MapPinVisibilityState {(int)MapPin.CurrentState})");
            SafeEvents.Raise(Exited, e => MapPatches.LogErrorOnce("fishing mode exit", e));
        }

        private static void ApplyToPins(MapPin.PinVisibilityStates state)
        {
            for (int i = ActivePins.Count - 1; i >= 0; i--)
                if (ActivePins[i] != null) ApplyState(ActivePins[i], state);
        }

        private void Update()
        {
            if (Active && (_map == null || !_map.isActiveAndEnabled || !IsZoomed(_map)))
            {
                Exit("map closed or zoomed out");  // safety net: the pane closed or the map zoomed out without a patched call
                return;
            }
            var kb = Keyboard.current;
            if (kb == null || !kb[Plugin.Cfg.ToggleKey.Value].wasPressedThisFrame) return;
            if (Active) Exit("toggle key");
            else if (MapIsZoomed(Map)) TryEnter();  // silent on the zoomed-out map and outside the inventory
        }
    }
}
