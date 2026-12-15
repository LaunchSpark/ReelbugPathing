using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using HarmonyLib;
using ReelbugFishing.Fishing;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ReelbugFishing.Testing
{
    /// <summary>Developer-only test driver (config Testing.DebugCommands, off by default). Reads a
    /// command file, runs it inside the game and writes results, so changes can be checked without
    /// a person at the keyboard. Key presses are injected into Unity's Input System, which the game's
    /// InControl keyboard provider reads. While on, the game keeps running and reading input when its
    /// window is in the background.
    ///
    /// Folder: BepInEx/reelbug_debug/. Write commands to cmd.txt (one per line); the file is deleted
    /// when read, results are appended to out.txt. Commands:
    ///   key &lt;Key&gt; [frames]   press and release a key (UnityEngine.InputSystem.Key name: F, D, Escape, M, X, UpArrow ...)
    ///   hold &lt;Key&gt; &lt;seconds&gt; hold a key down
    ///   wait &lt;seconds&gt;         wait (unscaled time)
    ///   until &lt;text&gt; [seconds] wait until the state line contains text (default timeout 30 s)
    ///   shot &lt;name&gt;            screenshot to reelbug_debug/&lt;name&gt;.png
    ///   state                  one line of map, pin and fishing state
    ///   echo &lt;text&gt;            write text to out.txt
    /// Each batch ends with "END &lt;n&gt;" in out.txt.</summary>
    internal class DebugCommands : MonoBehaviour
    {
        private static readonly string Dir = Path.Combine(Paths.BepInExRootPath, "reelbug_debug");
        private static readonly string CmdFile = Path.Combine(Dir, "cmd.txt");
        private static readonly string OutFile = Path.Combine(Dir, "out.txt");

        private static readonly AccessTools.FieldRef<InventoryMapManager, bool> IsZoomed =
            AccessTools.FieldRefAccess<InventoryMapManager, bool>("isZoomed");
        private static readonly AccessTools.FieldRef<InventoryMapManager, Coroutine> ZoomRoutine =
            AccessTools.FieldRefAccess<InventoryMapManager, Coroutine>("zoomRoutine");
        private static readonly AccessTools.FieldRef<InventoryMapManager, PlayMakerFSM> ControlFsm =
            AccessTools.FieldRefAccess<InventoryMapManager, PlayMakerFSM>("controlFSM");
        private static readonly List<MapPin> ActivePins =
            (List<MapPin>)AccessTools.Field(typeof(MapPin), "_activePins").GetValue(null);

        private float _nextPoll;
        private bool _running;
        private int _batch;
        private readonly HashSet<Key> _held = new HashSet<Key>();

        private void Start()
        {
            Directory.CreateDirectory(Dir);
            Application.runInBackground = true;
            InControl.InputManager.SuspendInBackground = false;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            Write($"READY {DateTime.Now:HH:mm:ss}");
            Plugin.Log.LogWarning($"Debug commands are on: reading {CmdFile}");
        }

        private void Update()
        {
            if (_running || Time.unscaledTime < _nextPoll) return;
            _nextPoll = Time.unscaledTime + 0.2f;
            if (!File.Exists(CmdFile)) return;
            string[] lines;
            try
            {
                lines = File.ReadAllLines(CmdFile);
                File.Delete(CmdFile);
            }
            catch (IOException) { return; }  // still being written
            StartCoroutine(Run(lines));
        }

        private IEnumerator Run(string[] lines)
        {
            _running = true;
            int n = ++_batch;
            foreach (var raw in lines)
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                var parts = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                IEnumerator step = null;
                try
                {
                    switch (parts[0].ToLowerInvariant())
                    {
                        case "key":
                            step = Press(ParseKey(parts[1]), parts.Length > 2 ? int.Parse(parts[2]) : 3);
                            break;
                        case "hold":
                            step = Hold(ParseKey(parts[1]), float.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture));
                            break;
                        case "wait":
                            step = Wait(float.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture));
                            break;
                        case "shot":
                            step = Shot(parts.Length > 1 ? parts[1] : $"shot{n}");
                            break;
                        case "until":
                            step = Until(parts[1], parts.Length > 2 ? float.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture) : 30f);
                            break;
                        case "state":
                            Write("STATE " + State());
                            break;
                        case "echo":
                            Write(line.Substring(4).Trim());
                            break;
                        default:
                            Write($"ERROR unknown command: {line}");
                            break;
                    }
                }
                catch (Exception e)
                {
                    Write($"ERROR {line}: {e.Message}");
                }
                if (step != null) yield return step;
            }
            ReleaseAll();
            Write($"END {n}");
            _running = false;
        }

        private static Key ParseKey(string name) => (Key)Enum.Parse(typeof(Key), name, true);

        private IEnumerator Press(Key key, int frames)
        {
            SetKey(key, true);
            for (int i = 0; i < Math.Max(frames, 1); i++) yield return null;
            SetKey(key, false);
            yield return null;
            yield return null;
        }

        private IEnumerator Hold(Key key, float seconds)
        {
            SetKey(key, true);
            yield return Wait(seconds);
            SetKey(key, false);
            yield return null;
        }

        /// <summary>Waits until the state line contains the text (e.g. game=PLAYING, fsm=Zoomed In uses
        /// fsm=Zoomed), or the timeout passes.</summary>
        private IEnumerator Until(string text, float timeout)
        {
            float end = Time.unscaledTime + timeout;
            while (Time.unscaledTime < end)
            {
                if (State().Contains(text))
                {
                    Write($"UNTIL ok {text}");
                    yield break;
                }
                yield return null;
            }
            Write($"UNTIL TIMEOUT {text}: {State()}");
        }

        private static IEnumerator Wait(float seconds)
        {
            float end = Time.unscaledTime + seconds;
            while (Time.unscaledTime < end) yield return null;
        }

        private void SetKey(Key key, bool down)
        {
            if (down) _held.Add(key); else _held.Remove(key);
            var kb = Keyboard.current;
            if (kb == null) { Write("ERROR no keyboard device"); return; }
            InputSystem.QueueStateEvent(kb, new KeyboardState(_held.ToArray()));
        }

        private void ReleaseAll()
        {
            if (_held.Count == 0) return;
            _held.Clear();
            if (Keyboard.current != null) InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
        }

        private IEnumerator Shot(string name)
        {
            string path = Path.Combine(Dir, name + ".png");
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            try { File.WriteAllBytes(path, tex.EncodeToPNG()); }
            finally { Destroy(tex); }
            Write($"SHOT {path}");
        }

        private static string State()
        {
            var gm = GameManager.UnsafeInstance;
            var map = FishingMode.Instance != null ? FindAnyObjectByType<InventoryMapManager>() : null;
            string mapState = "map pane closed";
            if (map != null)
            {
                var fsm = ControlFsm(map);
                mapState = $"map zoomed={IsZoomed(map)} zooming={ZoomRoutine(map) != null} fsm={(fsm != null ? fsm.ActiveStateName : "?")}";
            }
            int shown = ActivePins.Count(p => p != null && p.gameObject.activeSelf);
            var ui = UIManager.instance;
            string uiState = ui != null ? $"ui={ui.uiState}/{ui.menuState}" : "ui=none";
            return $"game={(gm != null ? gm.GameState.ToString() : "none")} {uiState} scene={(gm != null ? gm.sceneName : "-")} {mapState} "
                   + $"pinState={(int)MapPin.CurrentState} pinsShown={shown}/{ActivePins.Count} fishing={FishingMode.IsActive}";
        }

        private static void Write(string line)
        {
            try { File.AppendAllText(OutFile, $"{DateTime.Now:HH:mm:ss.fff} {line}{Environment.NewLine}"); }
            catch (IOException) { }
            Plugin.Log.LogInfo("[debug] " + line);
        }
    }
}
