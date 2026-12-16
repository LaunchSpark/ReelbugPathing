"""Export the data the fishing-mode plugin embeds (mod/ReelbugFishing/Resources/snapshot.json).

Usage: python -I export_mod_snapshot.py <reelbug_data.json> <out.json>

Only castable sources become spots. Each spot is placed on the map by its base scene (sub-scenes share
their base scene's map piece and tilemap), at the centre of the part of its BoxCollider2D that lies inside the
room. Open-sea water on the islands is a box far wider than the room, centred off to one side; its marker goes
in the middle of the water the map shows.
"""
import json
import sys


def _span(source, scene_size, i):
    """The water box along axis i, clipped to the room: (lo, hi, centre); lo >= hi when none of it is inside."""
    pos, off, scale, size = source["pos"], source["colliderOffset"], source["scale"], source["colliderSize"]
    centre = pos[i] + off[i] * scale[i]
    half = abs(size[i] * scale[i]) / 2
    return max(centre - half, 0.0), min(centre + half, float(scene_size[i])), centre


def anchor(source, scene_size):
    """Marker position in room coordinates: the centre of the water box's overlap with the room, per axis.
    A box with no part inside the room keeps its own centre."""
    out = []
    for i in range(2):
        lo, hi, centre = _span(source, scene_size, i)
        out.append((lo + hi) / 2 if lo < hi else centre)
    return out


def water_x(source, scene_size):
    """[left, right] of the water inside the room, in room coordinates, or None. The plugin narrows it
    further to the part the map draws (an island's map picture is narrower than its room)."""
    lo, hi, _ = _span(source, scene_size, 0)
    return [lo, hi] if lo < hi else None


def main():
    src, out_path = sys.argv[1:3]
    d = json.load(open(src, encoding="utf-8"))
    spots, used_groups = [], set()
    for s in d["sources"]:
        if not s["castable"]:
            continue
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
            "anchor": anchor(s, d["sceneSizes"][s["baseScene"]]),
            "sceneSize": d["sceneSizes"][s["baseScene"]],
            "waterX": water_x(s, d["sceneSizes"][s["baseScene"]]),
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
