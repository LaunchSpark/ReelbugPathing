"""Export the data the fishing-mode plugin embeds (mod/ReelbugFishing/Resources/snapshot.json).

Usage: python -I export_mod_snapshot.py <reelbug_data.json> <out.json>

Only castable sources become spots. Each spot is placed on the map by its base scene (sub-scenes share
their base scene's map piece and tilemap), at the centre of its BoxCollider2D (pos + colliderOffset * scale).
"""
import json
import sys


def main():
    src, out_path = sys.argv[1:3]
    d = json.load(open(src, encoding="utf-8"))
    spots, used_groups = [], set()
    for s in d["sources"]:
        if not s["castable"]:
            continue
        pos, off, scale = s["pos"], s["colliderOffset"], s["scale"]
        one = s.get("oneOff")
        spots.append({
            "key": s["key"],
            "scene": s["baseScene"],
            "sourceScene": s["sceneName"],
            "go": s["go"],
            "kind": s["kind"],
            "mapZone": s["sceneMapZoneName"],
            "group": s["effectiveGroup"],
            "groupIsZoneFallback": s["groupIsZoneFallback"],
            "anchor": [pos[0] + off[0] * scale[0], pos[1] + off[1] * scale[1]],
            "sceneSize": d["sceneSizes"][s["baseScene"]],
            "poolWidth": (s.get("corpseSplash") or {}).get("poolWidth"),
            "oneOff": one,
            "variant": s.get("variant"),
            "unreachable": s.get("unreachable"),
        })
        used_groups.add(s["effectiveGroup"])
        if one:
            used_groups.add(one["group"])
    used_reelbugs = {e["reelbug"] for g in used_groups for e in d["groups"][g]}
    snap = {
        "meta": {"gameBuild": d["meta"]["gameBuild"], "unityVersion": d["meta"]["unityVersion"], "dataVersion": 1},
        "reelbugs": {k: {"name": v["displayName"], "collectible": v["collectible"], "requiredLure": v["requiredLure"],
                         "behaviour": v["behaviour"], "isSpecies": v["isSpecies"]}
                     for k, v in sorted(d["reelbugs"].items()) if k in used_reelbugs},
        "groups": {g: d["groups"][g] for g in sorted(used_groups)},
        "spots": spots,
    }
    with open(out_path, "w", encoding="utf-8") as fh:
        json.dump(snap, fh, indent=1, ensure_ascii=False)
    print(f"spots={len(spots)} groups={len(snap['groups'])} reelbugs={len(snap['reelbugs'])}")


if __name__ == "__main__":
    main()
