"""Golden odds for the C# engine's tests, computed by the reference implementation (pool_odds.py).

Usage: python -I export_golden.py <reelbug_data.json> <out.json> [--lifeblood-sims 1000000] [--seed 1]

Writes: exact Basic/Lava first-catch tables for every group the snapshot uses, Monte Carlo Lifeblood
tables and mean rolls per catch for groups with Lifeblood fish, pending one-off spot tables, and
random tie-heavy cases for the Mono IntroSort port.
"""
import argparse
import json
import os
import random
import sys
from multiprocessing import Pool

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import pool_odds  # noqa: E402

ROLLS_SIMS = 200000
SORT_CASES = 2000
SORT_WEIGHTS = [0.0, 0.5, 1.0, 1.4, 2.0, 5.0]


def lifeblood_job(args):
    group, entries, reelbugs, sims, seed = args
    dist = pool_odds.first_catch_distribution(entries, reelbugs, "Lifeblood", sims, random.Random(seed))
    rolls = pool_odds.mean_rolls_first_catch(entries, reelbugs, ROLLS_SIMS, random.Random(seed + 1))
    return group, {k: v for k, v in dist.items() if k is not None}, rolls


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("data")
    ap.add_argument("out")
    ap.add_argument("--lifeblood-sims", type=int, default=1000000)
    ap.add_argument("--seed", type=int, default=1)
    a = ap.parse_args()
    d = json.load(open(a.data, encoding="utf-8"))
    reelbugs, groups = d["reelbugs"], d["groups"]
    spots = [s for s in d["sources"] if s["castable"]]
    used = sorted({s["effectiveGroup"] for s in spots} | {s["oneOff"]["group"] for s in spots if s.get("oneOff")})

    out = {"lifebloodSims": a.lifeblood_sims, "rollsSims": ROLLS_SIMS, "groups": {}, "lifebloodRollsPerCatch": {},
           "oneOffSpots": {}, "sortCases": []}
    rng = random.Random(a.seed)
    for g in used:
        out["groups"][g] = {lure: pool_odds.first_catch_distribution(groups[g], reelbugs, lure, 0, rng)
                            for lure in ("Basic", "Lava")}
    lb = [g for g in used if any(reelbugs[e["reelbug"]]["requiredLure"] == "Lifeblood" for e in groups[g])]
    jobs = [(g, groups[g], reelbugs, a.lifeblood_sims, a.seed * 1000 + i) for i, g in enumerate(lb)]
    with Pool(max(1, os.cpu_count() - 1)) as pool:
        for g, dist, rolls in pool.imap_unordered(lifeblood_job, jobs):
            out["groups"][g]["Lifeblood"] = dist
            out["lifebloodRollsPerCatch"][g] = rolls
            print(f"lifeblood {g}: rolls/catch {rolls:.3f}", flush=True)
    for s in spots:
        o = s.get("oneOff")
        if o:
            lure = "Lava" if s["kind"] == "lava" else "Basic"
            out["oneOffSpots"][s["key"]] = {lure: pool_odds.spot_first_catch(
                groups[s["effectiveGroup"]], reelbugs, lure, groups[o["group"]], o["chance"], True, 0, rng)}
    for _ in range(SORT_CASES):
        w = [rng.choice(SORT_WEIGHTS) for _ in range(rng.randint(2, 40))]
        out["sortCases"].append({"weights": w, "lastIndex": pool_odds.mono_sort([(x, i) for i, x in enumerate(w)])[-1][1]})
    with open(a.out, "w", encoding="utf-8") as fh:
        json.dump(out, fh, indent=1, ensure_ascii=False)
    print(f"groups={len(out['groups'])} lifeblood={len(lb)} oneOffSpots={len(out['oneOffSpots'])} sortCases={SORT_CASES}")


if __name__ == "__main__":
    main()
