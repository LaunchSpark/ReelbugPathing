"""Invariants over data/reelbug_data.json that the mod snapshot relies on.

Usage: python -I check_data.py <reelbug_data.json>
Prints "OK <n> checks" or fails with an AssertionError naming the broken rule.
"""
import json
import sys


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
    print(f"OK {n} checks")


if __name__ == "__main__":
    main()
