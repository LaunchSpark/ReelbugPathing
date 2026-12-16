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
    ///   lang [code]            print the game language; with a code (EN, DE, JA ...) switch to it at runtime.
    ///                          The game remembers the switch (M2H_lastLanguage): switch back when done.
    ///   sprites &lt;regex&gt; [max]  list loaded sprites whose name matches (case-insensitive); tex=&lt;regex&gt; matches the atlas name
    ///   sheet &lt;regex&gt; &lt;name&gt; [max]  contact sheet PNG of matching sprites; cell numbers listed in out.txt
    ///   tree &lt;name&gt; [depth]    hierarchy (layer, active, components) of loaded objects with that name; default depth 2
    ///   cams                   cameras with culling mask and target texture
    ///   used &lt;Component&gt;      distinct sprites of SpriteRenderers on objects that have that component type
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
                        case "sprites":
                            ListSprites(parts[1], parts.Length > 2 ? int.Parse(parts[2]) : 200);
                            break;
                        case "sheet":
                            step = Sheet(parts[1], parts[2], parts.Length > 3 ? int.Parse(parts[3]) : 64);
                            break;
                        case "tree":
                            Tree(line.Substring(4).Trim());
                            break;
                        case "used":
                            Used(parts[1]);
                            break;
                        case "drawn":
                            Drawn(parts[1], parts);
                            break;
                        case "cams":
                            Cams();
                            break;
                        case "pd":
                            foreach (var f in parts.Skip(1))
                            {
                                var fi = typeof(PlayerData).GetField(f, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                                Write($"PD {f}={(fi == null ? "(no field)" : fi.GetValue(PlayerData.instance)?.ToString() ?? "null")}");
                            }
                            break;
                        case "text":
                            foreach (var t in Resources.FindObjectsOfTypeAll<TMProOld.TMP_Text>().Where(t => t != null && t.name == parts[1].Replace('_', ' ') && t.gameObject.scene.IsValid()).Take(int.Parse(parts.Length > 2 ? parts[2] : "5")))
                            {
                                var r = t.GetComponent<Renderer>();
                                Write($"TEXT {PathOf(t.transform)} '{t.text}' size={t.fontSize} color={t.color} bounds={t.textBounds.size} "
                                      + $"renderer={(r != null ? (r.enabled ? "on" : "off") + " " + r.sortingLayerName + "/" + r.sortingOrder + " mat=" + (r.sharedMaterial != null ? r.sharedMaterial.name : "-") : "-")}");
                            }
                            break;
                        case "glyphs":
                            Glyphs(parts[1], parts.Length > 2 ? parts[2] : "\u221e\u00d7%?!~0123456789.");
                            break;
                        case "items":
                            Items(parts[1]);
                            break;
                        case "goto":
                        {
                            var target = MarkerLayer.Current?.Markers.FirstOrDefault(m => m.Keys.Contains(parts[1]));
                            if (target == null || FishingCursor.Current == null) Write($"GOTO no marker {parts[1]} (fishing off, hidden or merged under another key)");
                            else { FishingCursor.Current.JumpTo(target); Write($"GOTO {string.Join(",", target.Keys)}"); }
                            break;
                        }
                        case "markers":
                            Markers(parts.Length > 1 ? parts[1] : ".");
                            break;
                        case "mapmark":
                            step = MapMark(parts);
                            break;
                        case "mapview":
                            step = MapView(parts);
                            break;
                        case "mapunmark":
                            step = MapUnmark(parts);
                            break;
                        case "mapmarks":
                            MapMarks();
                            break;
                        case "lang":
                            if (parts.Length > 1)
                            {
                                var ok = TeamCherry.Localization.Language.SwitchLanguage(parts[1]);
                                GameManager.instance.RefreshLocalization();
                                Write($"LANG switch {parts[1]} {(ok ? "ok" : "FAILED")}");
                            }
                            Write($"LANG current={TeamCherry.Localization.Language.CurrentLanguage()} available={string.Join(",", TeamCherry.Localization.Language.GetLanguages())}");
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
                   + $"pinState={(int)MapPin.CurrentState} pinsShown={shown}/{ActivePins.Count} fishing={FishingMode.IsActive}"
                   + (FishingCursor.Current != null ? $" lock={(FishingCursor.Current.LockedMarker != null ? string.Join(",", FishingCursor.Current.LockedMarker.Keys) : "-")}" : "");
        }

        private static IEnumerable<Sprite> MatchingSprites(string pattern, int max)
        {
            // "tex=<regex>" matches the sprite's texture (atlas) name instead of the sprite name.
            bool byTex = pattern.StartsWith("tex=", StringComparison.OrdinalIgnoreCase);
            var re = new System.Text.RegularExpressions.Regex(byTex ? pattern.Substring(4) : pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            return Resources.FindObjectsOfTypeAll<Sprite>().Where(sp => sp != null
                    && re.IsMatch(byTex ? (sp.texture != null ? sp.texture.name : "") : sp.name))
                .GroupBy(sp => sp.name + "|" + sp.textureRect).Select(g => g.First())
                .OrderBy(sp => sp.name, StringComparer.Ordinal).Take(max);
        }

        private static void ListSprites(string pattern, int max)
        {
            int n = 0;
            foreach (var sp in MatchingSprites(pattern, max))
            {
                Write($"SPRITE {sp.name} rect={sp.rect.width}x{sp.rect.height} ppu={sp.pixelsPerUnit} tex={(sp.texture != null ? sp.texture.name : "-")}");
                n++;
            }
            Write($"SPRITES {n} matching '{pattern}'");
        }

        /// <summary>Copies a (usually unreadable) texture into a readable one via a render texture.</summary>
        private static Texture2D Readable(Texture2D src, Dictionary<Texture2D, Texture2D> cache)
        {
            if (cache.TryGetValue(src, out var r)) return r;
            var rt = RenderTexture.GetTemporary(src.width, src.height, 0, RenderTextureFormat.ARGB32);
            var prev = RenderTexture.active;
            Graphics.Blit(src, rt);
            RenderTexture.active = rt;
            r = new Texture2D(src.width, src.height, TextureFormat.RGBA32, false);
            r.ReadPixels(new Rect(0, 0, src.width, src.height), 0, 0);
            r.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            cache[src] = r;
            return r;
        }

        private IEnumerator Sheet(string pattern, string name, int max)
        {
            yield return new WaitForEndOfFrame();
            const int cell = 128, cols = 8;
            var sprites = MatchingSprites(pattern, max).Where(sp => sp.texture != null).ToList();
            int rows = Math.Max(1, (sprites.Count + cols - 1) / cols);
            var sheet = new Texture2D(cols * cell, rows * cell, TextureFormat.RGBA32, false);
            var bg = Enumerable.Repeat(new Color(0.15f, 0.15f, 0.2f, 1f), sheet.width * sheet.height).ToArray();
            sheet.SetPixels(bg);
            var cache = new Dictionary<Texture2D, Texture2D>();
            try
            {
                for (int i = 0; i < sprites.Count; i++)
                {
                    var sp = sprites[i];
                    var tex = Readable(sp.texture, cache);
                    var tr = sp.textureRect;
                    float scale = Math.Min((cell - 8) / tr.width, (cell - 8) / tr.height);
                    int w = Math.Max(1, (int)(tr.width * scale)), h = Math.Max(1, (int)(tr.height * scale));
                    int cx = (i % cols) * cell + (cell - w) / 2, cy = (rows - 1 - i / cols) * cell + (cell - h) / 2;
                    for (int y = 0; y < h; y++)
                        for (int x = 0; x < w; x++)
                        {
                            var c = tex.GetPixel((int)(tr.x + x / scale), (int)(tr.y + y / scale));
                            if (c.a <= 0.02f) continue;
                            var under = sheet.GetPixel(cx + x, cy + y);
                            sheet.SetPixel(cx + x, cy + y, Color.Lerp(under, new Color(c.r, c.g, c.b, 1f), c.a));
                        }
                    Write($"CELL {i} (row {i / cols}, col {i % cols}) {sp.name} {tr.width}x{tr.height}");
                }
                sheet.Apply();
                string path = Path.Combine(Dir, name + ".png");
                File.WriteAllBytes(path, sheet.EncodeToPNG());
                Write($"SHEET {path} ({sprites.Count} sprites, {cols} per row)");
            }
            finally
            {
                Destroy(sheet);
                foreach (var t in cache.Values) Destroy(t);
            }
        }

        /// <summary>A map room's picture in GameMap local x: renderer bounds and the sprite mesh's extent.</summary>
        private static void Drawn(string scene, string[] parts)
        {
            var map = GameManager.instance != null ? GameManager.instance.gameMap : null;
            if (map == null) { Write("DRAWN no map"); return; }
            foreach (var gs in map.GetComponentsInChildren<GameMapScene>(true).Where(g => g.name == scene))
            {
                var sr = gs.GetComponent<SpriteRenderer>();
                if (sr == null || sr.sprite == null)
                {
                    Write($"DRAWN {scene} no picture");
                    continue;
                }
                var bd = sr.bounds;
                float bMin = map.transform.InverseTransformPoint(bd.min).x, bMax = map.transform.InverseTransformPoint(bd.max).x;
                float vMin = float.MaxValue, vMax = float.MinValue;
                foreach (var v in sr.sprite.vertices)
                {
                    float x = map.transform.InverseTransformPoint(sr.transform.TransformPoint(v)).x;
                    vMin = Mathf.Min(vMin, x);
                    vMax = Mathf.Max(vMax, x);
                }
                float atY = parts.Length > 2 ? float.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture) : 0f;
                bool drawn = ReelbugFishing.Game.MapGeometry.TryGetDrawnX(map, gs, atY, out float dMin, out float dMax);
                Write($"DRAWN {scene} at y={atY:0.00} drawnX={(drawn ? $"({dMin:0.00},{dMax:0.00})" : "-")}");
                Write($"DRAWN {scene} on={gs.gameObject.activeInHierarchy} bounds=({bMin:0.00},{bMax:0.00}) mesh=({vMin:0.00},{vMax:0.00}) verts={sr.sprite.vertices.Length} rect={sr.sprite.rect} ppu={sr.sprite.pixelsPerUnit}");
            }
        }

        private static void Tree(string args)
        {
            var parts = args.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            int depth = 2;
            string name = args;
            if (parts.Length > 1 && int.TryParse(parts[parts.Length - 1], out var d))
            {
                depth = d;
                name = string.Join(" ", parts.Take(parts.Length - 1));
            }
            var roots = Resources.FindObjectsOfTypeAll<Transform>().Where(t => t != null && t.name == name && t.gameObject.scene.IsValid()).Take(5).ToList();
            if (roots.Count == 0) Write($"TREE no loaded object named '{name}'");
            foreach (var r in roots) Dump(r, 0, depth, PathOf(r));
        }

        private static string PathOf(Transform t) => t.parent == null ? t.name : PathOf(t.parent) + "/" + t.name;

        private static void Dump(Transform t, int level, int depth, string label)
        {
            var comps = t.GetComponents<Component>().Where(c => c != null && !(c is Transform)).Select(c => c.GetType().Name);
            var sr = t.GetComponent<SpriteRenderer>();
            string extra = sr != null ? $" sprite={(sr.sprite != null ? sr.sprite.name : "-")} sort={sr.sortingLayerName}/{sr.sortingOrder} color={sr.color}" : "";
            Write($"TREE {new string(' ', level * 2)}{label} [layer {t.gameObject.layer} {LayerMask.LayerToName(t.gameObject.layer)}] "
                  + $"{(t.gameObject.activeInHierarchy ? "on" : "off")} lpos={t.localPosition} lscale={t.localScale} {{{string.Join(",", comps)}}}{extra}");
            if (level >= depth) return;
            for (int i = 0; i < t.childCount && i < 40; i++) Dump(t.GetChild(i), level + 1, depth, t.GetChild(i).name);
            if (t.childCount > 40) Write($"TREE {new string(' ', (level + 1) * 2)}... {t.childCount - 40} more children");
        }

        private static void Used(string typeName)
        {
            var counts = new Dictionary<string, int>();
            foreach (var c in Resources.FindObjectsOfTypeAll<Component>())
            {
                if (c == null || c.GetType().Name != typeName || !c.gameObject.scene.IsValid()) continue;
                foreach (var sr in c.GetComponentsInChildren<SpriteRenderer>(true))
                {
                    if (sr.sprite == null) continue;
                    counts.TryGetValue(sr.sprite.name, out var n);
                    counts[sr.sprite.name] = n + 1;
                }
            }
            foreach (var kv in counts.OrderBy(kv => kv.Key, StringComparer.Ordinal))
                Write($"USED {kv.Key} x{kv.Value}");
            Write($"USED {counts.Count} distinct sprites under {typeName}");
        }

        private static void Cams()
        {
            foreach (var c in Resources.FindObjectsOfTypeAll<Camera>().Where(c => c != null && c.gameObject.scene.IsValid()))
            {
                var layers = Enumerable.Range(0, 32).Where(i => (c.cullingMask & (1 << i)) != 0).Select(i => $"{i}:{LayerMask.LayerToName(i)}");
                Write($"CAM {PathOf(c.transform)} {(c.isActiveAndEnabled ? "on" : "off")} depth={c.depth} ortho={c.orthographic} size={c.orthographicSize} "
                      + $"target={(c.targetTexture != null ? c.targetTexture.name : "screen")} mask=[{string.Join(" ", layers)}]");
            }
        }

        /// <summary>For the TextMeshPro objects with this name: their font, size, and which of the characters
        /// the font (with fallbacks) can draw.</summary>
        private static void Glyphs(string objectName, string chars)
        {
            foreach (var t in Resources.FindObjectsOfTypeAll<TMProOld.TMP_Text>().Where(t => t != null && t.name == objectName.Replace('_', ' ')).Take(3))
            {
                var f = t.font;
                string missing = f == null ? chars : new string(chars.Where(c => !f.HasCharacter(c, true)).ToArray());
                Write($"GLYPHS {PathOf(t.transform)} font={(f != null ? f.name : "-")} size={t.fontSize} color={t.color} missing='{missing}'");
            }
            Write("GLYPHS done");
        }

        /// <summary>Loaded CollectableItems and ToolItems whose asset name or display name matches a regex:
        /// asset name, localised display name, icon sprite.</summary>
        private static void Items(string pattern)
        {
            var rx = new System.Text.RegularExpressions.Regex(pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            foreach (var it in Resources.FindObjectsOfTypeAll<CollectableItem>())
            {
                string dn = null;
                Sprite icon = null;
                try { dn = it.GetDisplayName(CollectableItem.ReadSource.Inventory); icon = it.GetIcon(CollectableItem.ReadSource.Inventory); } catch { }
                if (!rx.IsMatch(it.name) && !(dn != null && rx.IsMatch(dn))) continue;
                Write($"ITEM collectable {it.name} [{it.GetType().Name}] name='{dn}' icon={(icon != null ? icon.name : "-")}");
            }
            foreach (var t in Resources.FindObjectsOfTypeAll<ToolItem>())
            {
                string dn = null;
                Sprite icon = null;
                try { dn = t.DisplayName; icon = t.InventorySpriteBase; } catch { }
                if (!rx.IsMatch(t.name) && !(dn != null && rx.IsMatch(dn))) continue;
                Write($"ITEM tool {t.name} [{t.GetType().Name}] name='{dn}' icon={(icon != null ? icon.name : "-")}");
            }
            foreach (var r in Resources.FindObjectsOfTypeAll<EnemyJournalRecord>())
            {
                string dn = null;
                try { dn = r.DisplayName; } catch { }
                if (!rx.IsMatch(r.name) && !(dn != null && rx.IsMatch(dn))) continue;
                Write($"ITEM journal {r.name} name='{dn}' icon={(r.IconSprite != null ? r.IconSprite.name : "-")}");
            }
            Write("ITEMS done");
        }

        private static readonly AccessTools.FieldRef<MapMarkerMenu, bool> InPlacementMode =
            AccessTools.FieldRefAccess<MapMarkerMenu, bool>("inPlacementMode");
        private static readonly AccessTools.FieldRef<MapMarkerMenu, int> SelectedMarker =
            AccessTools.FieldRefAccess<MapMarkerMenu, int>("selectedIndex");
        private static readonly System.Reflection.MethodInfo PlaceMarkerMethod =
            AccessTools.Method(typeof(MapMarkerMenu), "PlaceMarker");

        /// <summary>A scene position from the arguments &lt;zone&gt; &lt;scene&gt; &lt;x&gt; &lt;y&gt; &lt;sceneW&gt; &lt;sceneH&gt;
        /// (from index 1), in GameMap local space. The zone may be a MapZone name or number; the game's own
        /// scene-to-zone lookup is tried first.</summary>
        private static bool TryMapTarget(string[] p, string label, out Vector2 local)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var spot = new ReelbugFishing.Core.Spot
            {
                MapZone = p[1], Scene = p[2],
                Anchor = new[] { float.Parse(p[3], inv), float.Parse(p[4], inv) },
                SceneSize = new[] { float.Parse(p[5], inv), float.Parse(p[6], inv) },
            };
            if (ReelbugFishing.Game.MapGeometry.TryGetMapPosition(GameManager.instance.gameMap, spot, out local)) return true;
            Write($"{label} {p[2]}: no map room for this scene");
            return false;
        }

        private static InventoryMapManager OpenMap() => FindAnyObjectByType<InventoryMapManager>();

        private static bool MapZoomedIn(InventoryMapManager m) =>
            m != null && IsZoomed(m) && ZoomRoutine(m) == null && ControlFsm(m)?.ActiveStateName == "Zoomed In";

        private static MapMarkerMenu OpenMarkerMenu()
        {
            var menu = FindAnyObjectByType<MapMarkerMenu>();
            return menu != null && InPlacementMode(menu) ? menu : null;
        }

        /// <summary>Waits up to the timeout for the condition; ok[0] says whether it held.</summary>
        private static IEnumerator WaitFor(Func<bool> condition, float timeout, bool[] ok)
        {
            float end = Time.unscaledTime + timeout;
            while (Time.unscaledTime < end && !condition()) yield return null;
            ok[0] = condition();
        }

        /// <summary>Gets to the zoomed-in map from gameplay, the map pane or the wide map, with the player's own
        /// keys (M opens the map, Z zooms in). ok[0] says whether it got there.</summary>
        private IEnumerator ToZoomedMap(string label, bool[] ok)
        {
            ok[0] = MapZoomedIn(OpenMap());
            if (ok[0] || OpenMarkerMenu() != null) { ok[0] = true; yield break; }
            if (OpenMap() == null)
            {
                yield return Press(Key.M, 3);
                yield return WaitFor(() => OpenMap() != null && ControlFsm(OpenMap())?.ActiveStateName == "Wide Map"
                                           || MapZoomedIn(OpenMap()), 3f, ok);
                if (!ok[0]) { Write($"{label} could not open the map: {State()}"); yield break; }
                yield return Wait(0.5f);  // presses made while the pane fades in are lost
            }
            if (!MapZoomedIn(OpenMap()))
            {
                yield return Press(Key.Z, 3);
                yield return WaitFor(() => MapZoomedIn(OpenMap()), 3f, ok);
                if (!ok[0]) Write($"{label} could not zoom the map in: {State()}");
            }
        }

        /// <summary>Pans the map so a GameMap-local point sits where the marker-placement cursor starts (the
        /// view's centre), as far as the map's bounds allow.</summary>
        private static void CentreMapOn(Vector2 local)
        {
            var map = GameManager.instance.gameMap;
            var menu = Resources.FindObjectsOfTypeAll<MapMarkerMenu>().FirstOrDefault(m => m.gameObject.scene.IsValid());
            Vector3 centre = menu != null
                ? menu.placementCursor.transform.parent.TransformPoint(menu.placementCursorOrigin) + map.transform.parent.position
                : map.transform.parent.position;
            Vector3 shift = centre - map.transform.TransformPoint(new Vector3(local.x, local.y, 0f));
            map.transform.position += new Vector3(shift.x, shift.y, 0f);
            map.KeepWithinBounds(map.transform.localScale);
        }

        /// <summary>mapview &lt;zone&gt; &lt;scene&gt; &lt;x&gt; &lt;y&gt; &lt;sceneW&gt; &lt;sceneH&gt;: open the zoomed map (from gameplay
        /// too) and centre it on that scene position.</summary>
        private IEnumerator MapView(string[] p)
        {
            var ok = new bool[1];
            yield return ToZoomedMap("MAPVIEW", ok);
            if (!ok[0] || !TryMapTarget(p, "MAPVIEW", out var local)) yield break;
            CentreMapOn(local);
            yield return null;
            Write($"MAPVIEW {p[2]} ({p[3]},{p[4]}) at map {local}");
        }

        /// <summary>mapmark &lt;zone&gt; &lt;scene&gt; &lt;x&gt; &lt;y&gt; &lt;sceneW&gt; &lt;sceneH&gt; &lt;markerType&gt;: open the zoomed map
        /// and the marker menu as needed, put the placement box on that scene position and run the game's own
        /// PlaceMarker, as if Submit was pressed there. Refuses when a placed marker is already that close,
        /// since Submit on a marker would remove it. A marker menu this command opened is closed again.</summary>
        private IEnumerator MapMark(string[] p)
        {
            int type = int.Parse(p[7]);
            var ok = new bool[1];
            yield return ToZoomedMap("MAPMARK", ok);
            if (!ok[0] || !TryMapTarget(p, "MAPMARK", out var local)) yield break;
            var placed = PlayerData.instance.GetPlacedMarkers(null);
            foreach (var list in placed)
                foreach (var v in list.List)
                    if ((v - local).magnitude < 0.25f) { Write($"MAPMARK {p[2]}: a marker is already at {v} (target {local})"); yield break; }
            if (type < 0 || type >= placed.Length || placed[type].List.Count >= 9) { Write($"MAPMARK {p[2]}: marker type {type} is used up or does not exist"); yield break; }

            bool opened = false;
            if (OpenMarkerMenu() == null)
            {
                yield return Press(Key.Z, 3);
                yield return WaitFor(() => OpenMarkerMenu() != null && ZoomRoutine(OpenMap()) == null, 3f, ok);
                if (!ok[0]) { Write($"MAPMARK could not open the marker menu (are markers bought?): {State()}"); yield break; }
                opened = true;
            }
            var menu = OpenMarkerMenu();
            var map = GameManager.instance.gameMap;
            // Pan the map so the target sits under the cursor, then move the cursor the rest of the way.
            CentreMapOn(local);
            Vector3 target = map.transform.TransformPoint(new Vector3(local.x, local.y, 0f));
            Vector3 off = target - menu.placementBox.transform.position;
            menu.placementCursor.transform.position += new Vector3(off.x, off.y, 0f);

            SelectedMarker(menu) = type;
            int before = placed[type].List.Count;
            PlaceMarkerMethod.Invoke(menu, null);
            var after = PlayerData.instance.GetPlacedMarkers(null)[type].List;
            Write(after.Count > before
                ? $"MAPMARK {p[2]} type={type} at {after[after.Count - 1]} (target {local})"
                : $"MAPMARK {p[2]}: the game did not place it");
            if (opened)
            {
                yield return Wait(0.4f);
                yield return Press(Key.Escape, 3);
                yield return WaitFor(() => MapZoomedIn(OpenMap()), 3f, ok);
                CentreMapOn(local);
            }
        }

        private static readonly AccessTools.FieldRef<MapMarkerMenu, List<GameObject>> CollidingMarkers =
            AccessTools.FieldRefAccess<MapMarkerMenu, List<GameObject>>("collidingMarkers");
        private static readonly System.Reflection.MethodInfo RemoveMarkerMethod =
            AccessTools.Method(typeof(MapMarkerMenu), "RemoveMarker");

        /// <summary>mapunmark &lt;zone&gt; &lt;scene&gt; &lt;x&gt; &lt;y&gt; &lt;sceneW&gt; &lt;sceneH&gt;: remove the placed marker at that
        /// scene position with the game's own RemoveMarker, as if Submit was pressed on it. Only a marker within
        /// the same distance mapmark refuses to place at.</summary>
        private IEnumerator MapUnmark(string[] p)
        {
            var ok = new bool[1];
            yield return ToZoomedMap("MAPUNMARK", ok);
            if (!ok[0] || !TryMapTarget(p, "MAPUNMARK", out var local)) yield break;
            var lists = PlayerData.instance.GetPlacedMarkers(null);
            var hit = lists.SelectMany(l => l.List).Where(v => (v - local).magnitude < 0.25f).ToList();
            if (hit.Count == 0) { Write($"MAPUNMARK {p[2]}: no marker at {local}"); yield break; }
            int before = lists.Sum(l => l.List.Count);

            bool opened = false;
            if (OpenMarkerMenu() == null)
            {
                yield return Press(Key.Z, 3);
                yield return WaitFor(() => OpenMarkerMenu() != null && ZoomRoutine(OpenMap()) == null, 3f, ok);
                if (!ok[0]) { Write($"MAPUNMARK could not open the marker menu: {State()}"); yield break; }
                opened = true;
            }
            var menu = OpenMarkerMenu();
            var map = GameManager.instance.gameMap;
            CentreMapOn(local);
            Vector3 target = map.transform.TransformPoint(new Vector3(local.x, local.y, 0f));
            Vector3 off = target - menu.placementBox.transform.position;
            menu.placementCursor.transform.position += new Vector3(off.x, off.y, 0f);
            // The placement box finds the marker through its trigger: give physics a moment.
            yield return WaitFor(() => CollidingMarkers(menu).Count > 0, 1f, ok);
            if (ok[0]) RemoveMarkerMethod.Invoke(menu, null);
            int after = PlayerData.instance.GetPlacedMarkers(null).Sum(l => l.List.Count);
            Write(after < before ? $"MAPUNMARK {p[2]} removed {hit[0]}" : $"MAPUNMARK {p[2]}: the cursor did not reach the marker");
            if (opened)
            {
                yield return Wait(0.4f);
                yield return Press(Key.Escape, 3);
                yield return WaitFor(() => MapZoomedIn(OpenMap()), 3f, ok);
            }
        }

        private static void MapMarks()
        {
            var placed = PlayerData.instance.GetPlacedMarkers(null);
            for (int i = 0; i < placed.Length; i++)
                Write($"MAPMARKS type {i}: {string.Join(" ", placed[i].List.Select(v => $"({v.x:0.00},{v.y:0.00})"))}");
        }

        /// <summary>The fishing markers whose spot keys or scene match a regex: keys, status, GameMap local position.</summary>
        private static void Markers(string pattern)
        {
            var layer = Fishing.MarkerLayer.Current;
            if (layer == null) { Write("MARKERS none (fishing mode off)"); return; }
            var rx = new System.Text.RegularExpressions.Regex(pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            int n = 0;
            foreach (var m in layer.Markers)
            {
                if (!m.Keys.Any(k => rx.IsMatch(k)) && !rx.IsMatch(m.Spots[0].Scene)) continue;
                n++;
                var st = m.Status;
                Write($"MARKER {string.Join(",", m.Keys)} scene={m.Spots[0].Scene} group={m.Spots[0].Group} pnew={st.PNew:0.000} "
                      + $"dull={st.Dull} badge={st.BadgeLure?.ToString() ?? "-"} pending={st.Pending} unreachable={m.Unreachable} "
                      + $"pos=({m.LocalPos.x:0.00},{m.LocalPos.y:0.00})");
            }
            Write($"MARKERS {n} of {layer.Markers.Count}");
        }

        private static void Write(string line)
        {
            try { File.AppendAllText(OutFile, $"{DateTime.Now:HH:mm:ss.fff} {line}{Environment.NewLine}"); }
            catch (IOException) { }
            Plugin.Log.LogInfo("[debug] " + line);
        }
    }
}
