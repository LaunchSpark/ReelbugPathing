"""List castable spots that may not be fishable in practice, for checking by hand.

Prints one row per castable spot that matches any rule below. It never writes the unreachable list
(data/unreachable_spots.json); only the player confirms entries there.

Rules:
  lava-generic  a lava spot whose effective group is the generic "Lava" group
  inactive      the source is inactive in its scene and has no alternate-state variant
  scene-name    the scene name contains boss, arena, challenge, intro, festival or spa
  thin          the collider is under 0.6 units tall (scale applied)

    python tools/unreachable_candidates.py data/reelbug_data.json
"""
import argparse
import json
import re
import sys

SCENE_RE = re.compile(r"boss|arena|challenge|intro|festival|spa", re.IGNORECASE)
THIN = 0.6


def height(src):
    size = src.get("colliderSize") or [0, 0]
    scale = src.get("scale") or [1, 1]
    return abs(size[1] * scale[1])


def rules(src):
    hit = []
    if src.get("kind") == "lava" and src.get("effectiveGroup") == "Lava":
        hit.append("lava-generic")
    if not src.get("active", True) and not src.get("variant"):
        hit.append("inactive")
    if SCENE_RE.search(src.get("sceneName") or ""):
        hit.append("scene-name")
    if src.get("colliderSize") and height(src) < THIN:
        hit.append("thin")
    return hit


def candidates(data):
    out = []
    for src in data["sources"]:
        if not src.get("castable"):
            continue
        hit = rules(src)
        if hit:
            out.append((src, hit))
    return out


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("data")
    args = ap.parse_args()
    with open(args.data, encoding="utf-8") as f:
        data = json.load(f)
    rows = candidates(data)
    print(f"{'key':34} {'go':28} {'kind':6} {'zone':16} {'group':26} {'h':>5}  rules")
    for src, hit in rows:
        print(f"{src['key']:34} {src['go'][:28]:28} {src['kind']:6} {(src.get('sceneMapZoneName') or '')[:16]:16} "
              f"{(src.get('effectiveGroup') or '')[:26]:26} {height(src):5.2f}  {','.join(hit)}")
    print(f"{len(rows)} candidates of {sum(1 for s in data['sources'] if s.get('castable'))} castable spots")
    return 0


if __name__ == "__main__":
    sys.exit(main())
