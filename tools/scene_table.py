"""Write every scene's real name, tilemap size and map zone, for the debug channel's map macros.

game_cmd.py expands `view <scene> [x y]` and `mark <scene> <x> <y> [type]` with this table (the game
needs a room's size to place a point in it). Re-run after a game patch.

Usage: python -I tools/scene_table.py [--game-dir DIR] [--out gamecode/scan/scene_table.json]
"""
import argparse
import glob
import json
import os
import sys
import warnings
from multiprocessing import Pool

warnings.filterwarnings("ignore")
import UnityPy  # noqa: E402

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from game_launch import GAME_DIR  # noqa: E402
from scan_scenes import scene_info  # noqa: E402

UnityPy.config.FALLBACK_UNITY_VERSION = "6000.0.61f1"
REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DEFAULT_OUT = os.path.join(REPO, "gamecode", "scan", "scene_table.json")
SCENES = os.path.join("Hollow Knight Silksong_Data", "StreamingAssets", "aa", "StandaloneWindows64",
                      "scenes_scenes_scenes")


def read_scene(path):
    """(name, size, zone) of one scene bundle; size None when it has no tilemap."""
    fallback = os.path.splitext(os.path.basename(path))[0]
    try:
        env = UnityPy.load(path)
    except Exception:  # noqa: BLE001
        return fallback, None, None
    objs_by_file = [getattr(sf, "objects", None) or {} for f in env.files.values()
                    for sf in getattr(f, "files", {f.name: f}).values()]
    name, size, _ = scene_info(env, objs_by_file, fallback)
    zone = None
    for objs in objs_by_file:
        for obj in objs.values():
            if obj.type.name != "MonoBehaviour":
                continue
            try:
                tt = obj.read_typetree()
            except Exception:  # noqa: BLE001
                continue
            if "mapZone" in tt and "sceneType" in tt:  # CustomSceneManager
                zone = tt["mapZone"]
    return name, size, zone


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--game-dir", default=GAME_DIR)
    ap.add_argument("--out", default=DEFAULT_OUT)
    args = ap.parse_args()
    paths = sorted(glob.glob(os.path.join(args.game_dir, SCENES, "*.bundle")))
    if not paths:
        print(f"No scene bundles under {os.path.join(args.game_dir, SCENES)}")
        return 1
    table = {}
    with Pool(max(1, os.cpu_count() - 1)) as pool:
        for name, size, zone in pool.imap_unordered(read_scene, paths, chunksize=4):
            if size:
                table[name] = {"size": size, "zone": zone}
    os.makedirs(os.path.dirname(args.out), exist_ok=True)
    with open(args.out, "w", encoding="utf-8") as f:
        json.dump(dict(sorted(table.items())), f, indent=1)
    print(f"{len(table)} scenes with a tilemap (of {len(paths)}) -> {args.out}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
