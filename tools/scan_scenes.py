"""Scan Silksong scene bundles for reelbug sources (SurfaceWaterRegion / LavaBox).

Usage: python -I scan_scenes.py <scenes_dir> <reelbuggroups.bundle> <out_dir> [scene_glob]

Writes <out_dir>/sources.json (one entry per ReelbugSource component) and
<out_dir>/fsm_samples/<fsm name>.json (first full typetree of each FSM found
on or under a source's GameObject).
"""
import glob
import hashlib
import json
import os
import re
import sys
import warnings
from multiprocessing import Pool

warnings.filterwarnings("ignore")
import UnityPy  # noqa: E402

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "research"))
import fsm_dump  # noqa: E402

UnityPy.config.FALLBACK_UNITY_VERSION = "6000.0.61f1"

GROUP_NAMES = {}


def load_group_names(path):
    env = UnityPy.load(path)
    names = {}
    for obj in env.objects:
        if obj.type.name == "MonoBehaviour":
            tt = obj.read_typetree()
            if "reelbugGroup" in tt:
                names[obj.path_id] = tt["m_Name"]
    return names


def init_worker(groups_path):
    global GROUP_NAMES
    GROUP_NAMES = load_group_names(groups_path)


def pptr_name(p):
    if not p or p.get("m_PathID", 0) == 0:
        return None
    return GROUP_NAMES.get(p["m_PathID"], f"?{p['m_PathID']}")


def world_pos(objs, transform_pid):
    """Approximate world position: sum of parent-scaled local positions (rotation ignored)."""
    x = y = 0.0
    sx = sy = 1.0
    chain = []
    pid = transform_pid
    while pid and pid in objs:
        t = objs[pid].read_typetree()
        chain.append(t)
        pid = t["m_Father"]["m_PathID"]
    for t in reversed(chain):
        lp, ls = t["m_LocalPosition"], t["m_LocalScale"]
        x += lp["x"] * sx
        y += lp["y"] * sy
        sx *= ls["x"]
        sy *= ls["y"]
    return x, y, sx, sy


TILEMAP_TAG = 20000  # first custom tag; GameManager.RefreshTilemapInfo looks for a root GameObject tagged "TileMap"


def value_type(obj, path=("itemData", "Value")):
    """Typetree type name of a nested field (UInt8 for PersistentBoolItem, int for PersistentIntItem)."""
    def find(n, rest):
        if n.m_Name != rest[0]:
            return None
        if len(rest) == 1:
            return n.m_Type
        for c in n.m_Children or []:
            r = find(c, rest[1:])
            if r:
                return r
        return None
    for c in obj.serialized_type.node.m_Children:
        r = find(c, path)
        if r:
            return r
    return None


def scene_info(env, objs_by_file, fallback):
    """Real-case scene name from the bundle's AssetBundle container, and the scene tilemap size
    (the tk2dTileMap the game picks: root GameObject tagged TileMap, else any tagged, else any)."""
    name, candidates = fallback, []
    for objs in objs_by_file:
        for obj in objs.values():
            if obj.type.name == "AssetBundle":
                for path, _ in obj.read_typetree().get("m_Container", []):
                    if path.endswith(".unity"):
                        name = os.path.splitext(os.path.basename(path))[0]
            elif obj.type.name == "MonoBehaviour":
                try:
                    tt = obj.read_typetree()
                except Exception:  # noqa: BLE001
                    continue
                if "partitionSizeX" in tt and "width" in tt and "height" in tt:
                    go, comps = go_info(objs, tt["m_GameObject"]["m_PathID"])
                    root = any(objs[c].type.name == "Transform" and objs[c].read_typetree()["m_Father"]["m_PathID"] == 0
                               for c in comps if c in objs)
                    rank = 0 if (root and go["m_Tag"] == TILEMAP_TAG) else 1 if go["m_Tag"] == TILEMAP_TAG else 2
                    candidates.append((rank, go["m_Name"], tt["width"], tt["height"]))
    candidates.sort(key=lambda c: c[0])
    size = [candidates[0][2], candidates[0][3]] if candidates else None
    return name, size, len([c for c in candidates if c[0] == 0])


def go_info(objs, go_pid):
    go = objs[go_pid].read_typetree()
    comps = [c["component"]["m_PathID"] for c in go["m_Component"]]
    return go, comps


def scan_bundle(path):
    scene = os.path.splitext(os.path.basename(path))[0]
    out, fsms = [], {}
    scene_map_zone = None
    try:
        env = UnityPy.load(path)
    except Exception as e:  # noqa: BLE001
        return scene, [], {}, f"load error: {e}"
    objs_by_file = [getattr(sf, "objects", None) or {} for f in env.files.values()
                    for sf in getattr(f, "files", {f.name: f}).values()]
    scene_name, scene_size, root_tilemaps = scene_info(env, objs_by_file, scene)
    for f in env.files.values():
        files = getattr(f, "files", {f.name: f})
        for sf in files.values():
            objs = getattr(sf, "objects", None)
            if not objs:
                continue
            for obj in list(objs.values()):
                if obj.type.name != "MonoBehaviour":
                    continue
                try:
                    tt = obj.read_typetree()
                except Exception:  # noqa: BLE001
                    continue
                if "mapZone" in tt and "sceneType" in tt:  # CustomSceneManager
                    scene_map_zone = tt["mapZone"]
                if "reelbugGroupPersistent" not in tt:
                    continue
                go_pid = tt["m_GameObject"]["m_PathID"]
                go, comps = go_info(objs, go_pid)
                entry = {
                    "scene": scene,
                    "go": go["m_Name"],
                    "active": bool(go.get("m_IsActive", 1)),
                    "kind": "lava" if "lavaSplashSmallPrefab" in tt else "water",
                    "group": pptr_name(tt["reelbugGroup"]),
                    "persistentGroup": pptr_name(tt["reelbugGroupPersistent"]),
                    "persistentChance": tt["reelbugGroupPersistentChance"],
                    "rejectLure": bool(tt["rejectReelbugLure"]),
                    "isFlowHazard": bool(tt.get("isFlowHazard", 0)),
                    "isLavaFall": bool(tt.get("isLavaFall", 0)),
                    "componentEnabled": bool(tt.get("m_Enabled", 1)),
                    "fsms": [],
                }
                transform_pid = None
                for cpid in comps:
                    c = objs.get(cpid)
                    if c is None:
                        continue
                    if c.type.name == "Transform":
                        transform_pid = cpid
                    elif c.type.name == "BoxCollider2D":
                        bc = c.read_typetree()
                        entry["colliderSize"] = [bc["m_Size"]["x"], bc["m_Size"]["y"]]
                        entry["colliderOffset"] = [bc["m_Offset"]["x"], bc["m_Offset"]["y"]]
                if transform_pid:
                    x, y, sx, sy = world_pos(objs, transform_pid)
                    entry["pos"] = [x, y]
                    entry["scale"] = [sx, sy]
                    if "colliderSize" in entry:
                        entry["width"] = abs(entry["colliderSize"][0] * sx)
                    # FSMs on this GO and its descendants
                    stack = [transform_pid]
                    while stack:
                        tpid = stack.pop()
                        t = objs[tpid].read_typetree()
                        stack.extend(ch["m_PathID"] for ch in t["m_Children"])
                        g, gcomps = go_info(objs, t["m_GameObject"]["m_PathID"])
                        for cpid in gcomps:
                            c = objs.get(cpid)
                            if c is None or c.type.name != "MonoBehaviour":
                                continue
                            try:
                                ct = c.read_typetree()
                            except Exception:  # noqa: BLE001
                                continue
                            if "fsm" in ct and isinstance(ct["fsm"], dict):
                                name = ct["fsm"].get("name")
                                entry["fsms"].append({"go": g["m_Name"], "fsm": name})
                                fsms.setdefault(name, ct)
                                if name == "Corpse Splash":
                                    v = ct["fsm"]["variables"]
                                    logic = re.sub(r"<obj -?\d+>", "<obj>", fsm_dump.dump(ct["fsm"]))
                                    logic_hash = hashlib.md5(logic.encode()).hexdigest()[:10]
                                    entry["corpseSplash"] = {
                                        "go": g["m_Name"],
                                        "bools": {b["name"]: bool(b["value"]) for b in v.get("boolVariables", [])},
                                        "ints": {b["name"]: b["value"] for b in v.get("intVariables", [])},
                                        "logicHash": logic_hash,
                                    }
                                    # BoundsBoxCollider on the FSM owner -> world AABB width = "Pool Width"
                                    for bpid in gcomps:
                                        bc = objs.get(bpid)
                                        if bc is not None and bc.type.name == "BoxCollider2D":
                                            bt = bc.read_typetree()
                                            _, _, wsx, _ = world_pos(objs, tpid)
                                            entry["corpseSplash"]["poolWidth"] = abs(bt["m_Size"]["x"] * wsx)
                                            break
                                    fsms.setdefault(f"Corpse Splash {logic_hash}", {"logic": logic})
                            elif "itemData" in ct and isinstance(ct["itemData"], dict) and "IsSemiPersistent" in ct["itemData"]:
                                vt = value_type(c)
                                entry.setdefault("persistentItems", []).append(
                                    {"go": g["m_Name"], "kind": {"UInt8": "bool", "bool": "bool", "int": "int"}.get(vt, vt),
                                     **{k: ct["itemData"].get(k) for k in ("ID", "SceneName", "IsSemiPersistent", "Value")}})
                out.append(entry)
    for entry in out:
        entry["sceneMapZone"] = scene_map_zone
        entry["sceneName"] = scene_name
        entry["sceneSize"] = scene_size
        entry["rootTilemaps"] = root_tilemaps
    return scene, out, fsms, None


def main():
    scenes_dir, groups_path, out_dir = sys.argv[1:4]
    pattern = sys.argv[4] if len(sys.argv) > 4 else "*.bundle"
    paths = sorted(glob.glob(os.path.join(scenes_dir, pattern)))
    os.makedirs(os.path.join(out_dir, "fsm_samples"), exist_ok=True)
    sources, errors, fsm_seen = [], {}, set()
    with Pool(max(1, os.cpu_count() - 1), initializer=init_worker, initargs=(groups_path,)) as pool:
        for i, (scene, out, fsms, err) in enumerate(pool.imap_unordered(scan_bundle, paths), 1):
            if err:
                errors[scene] = err
            sources.extend(out)
            for name, ct in fsms.items():
                if name in fsm_seen:
                    continue
                fsm_seen.add(name)
                safe = "".join(ch if ch.isalnum() or ch in " -_" else "_" for ch in str(name))
                with open(os.path.join(out_dir, "fsm_samples", f"{safe}.json"), "w", encoding="utf-8") as fh:
                    json.dump({"scene": scene, "typetree": ct}, fh, default=str, indent=1)
            if i % 50 == 0:
                print(f"{i}/{len(paths)} bundles, {len(sources)} sources", flush=True)
    sources.sort(key=lambda s: (s["scene"], s["go"]))
    with open(os.path.join(out_dir, "sources.json"), "w", encoding="utf-8") as fh:
        json.dump({"sources": sources, "errors": errors}, fh, indent=1)
    print(f"done: {len(paths)} bundles, {len(sources)} sources, {len(errors)} errors, fsms: {sorted(map(str, fsm_seen))}")


if __name__ == "__main__":
    main()
