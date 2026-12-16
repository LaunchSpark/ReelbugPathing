"""Invariants over data/reelbug_data.json that the mod snapshot relies on.

Usage: python -I check_data.py <reelbug_data.json>
Prints the castable/reachable counts and "OK <n> checks", or raises an error naming the broken rule.
"""
import json
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from unreachable_spots import load_entries, validate_entries, validate_variants


def main():
    d = json.load(open(sys.argv[1], encoding="utf-8"))
    n = 0

    def check(cond, msg):
        nonlocal n
        assert cond, msg
        n += 1

    meta = d["meta"]
    check(meta.get("gameBuild") == "27374781", f"meta.gameBuild: {meta.get('gameBuild')!r}")
    check(meta.get("unityVersion") == "6000.0.61f1", f"meta.unityVersion: {meta.get('unityVersion')!r}")

    sources = d["sources"]
    sizes = d.get("sceneSizes", {})
    castable = [s for s in sources if s["castable"]]
    check(len(castable) == 263, f"castable count {len(castable)} != 263")
    for s in castable:
        check(s.get("sceneName"), f"{s['scene']}/{s['go']}: no sceneName")
        check(s.get("key") == f"{s['sceneName']}#{s['index']}", f"{s['scene']}/{s['go']}: bad key {s.get('key')!r}")
        sz = sizes.get(s["baseScene"])  # sub-scenes use their base scene's tilemap
        check(sz and sz[0] > 0 and sz[1] > 0, f"{s['baseScene']}: no scene size")
    keys = [s.get("key") for s in sources]
    check(len(set(keys)) == len(keys), "source keys are not unique")

    oneoffs = [s for s in sources if s.get("oneOff")]
    check(len(oneoffs) == 11, f"{len(oneoffs)} one-off sources, expected 11")
    for s in oneoffs:
        o = s["oneOff"]
        check(o["boolId"] and o["boolScene"], f"{s['key']}: empty one-off bool id/scene")
        check(o["group"] == s["persistentGroup"] and o["chance"] == s["persistentChance"], f"{s['key']}: oneOff mismatch")
    ids = [(s["oneOff"]["boolScene"], s["oneOff"]["boolId"]) for s in oneoffs]
    check(len(set(ids)) == len(ids), f"one-off bool ids collide: {ids}")
    # Alternate-state water (data/alt_states.json)
    by_key = {s["key"]: s for s in sources}
    variants = {s["key"]: s["variant"] for s in sources if s.get("variant")}
    alt_path = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "data", "alt_states.json")
    check(validate_variants(sources, json.load(open(alt_path, encoding="utf-8"))["variants"]) == variants,
          "data/alt_states.json differs from the extracted variants: re-run extract_reelbug_data.py")
    check(sorted(variants) == ["Aqueduct_05#1", "Aqueduct_05_festival#0", "Bay_Cave_10#0", "Belltown_Room_Spare#0",
                               "Bone_East_LavaChallenge#1", "Shadow_20#5", "Shadow_20#6", "Under_07b#1", "Under_07b#2"],
          f"variant sources: {sorted(variants)}")

    def fields_named(c):
        k = c["kind"]
        if k in ("unknown", "never"):
            return True
        if k == "all":
            return all(fields_named(x) for x in c["conditions"])
        if k == "not":
            return fields_named(c["condition"])
        if k in ("playerDataBool", "playerDataInt"):
            return bool(c.get("field"))
        if k == "sceneBool":
            return bool(c.get("scene") and c.get("id"))
        return False

    for key, v in variants.items():
        check(v.get("set") and v.get("label"), f"{key}: variant needs set and label")
        check(fields_named(v["condition"]), f"{key}: condition without field: {v['condition']}")
        if v.get("attachTo"):
            check(v["attachTo"] in by_key and by_key[v["attachTo"]]["baseScene"] == by_key[key]["baseScene"],
                  f"{key}: attachTo {v['attachTo']} missing or in another scene")
            check(v.get("lure") in ("Basic", "Lava", "Lifeblood"), f"{key}: attached variant needs a lure")
    nf, fest = variants["Aqueduct_05#1"]["condition"], variants["Aqueduct_05_festival#0"]["condition"]
    check(nf == {"kind": "not", "condition": fest}, "aqueduct_05 variants must be exact opposites")
    confirmed = validate_entries(sources, load_entries())
    for s in sources:
        check("unreachable" in s and s["unreachable"] == confirmed.get(s["key"]),
              f"{s['key']}: unreachable flag differs from the hand-kept list; re-run the extractor")
    print(f"{len(castable)} castable, {sum(s['unreachable'] is None for s in castable)} reachable")
    print(f"OK {n} checks")


if __name__ == "__main__":
    main()
