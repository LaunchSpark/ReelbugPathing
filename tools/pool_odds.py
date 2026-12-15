"""Per-pool odds of catching a reelbug species you have not caught yet.

Usage:
  python -I pool_odds.py <reelbug_data.json> [--save userN.dat] [--lures Basic,Lava,Lifeblood]
                         [--sims 20000] [--json out.json] [--oneoffs pending|done]

Model (each rule cites the game code it mirrors; see docs/reelbug-mechanics.md):
  * ReelbugGroup.GetReelbug: entries whose requiredLureType is set and != equipped lure get weight 0.
  * Probability.GetRandomItemRootByProbability: total = sum(w if |w|>1e-4 else 1); entries are
    sorted ascending (Mono IntroSort, unstable) and the LAST sorted entry also receives the
    "1 per zero-weight entry" slack, so zeroed entries inflate the top-weighted entry.
  * After every roll: chosen entry resets to its base weight, every other entry *= 1.4 (float32).
  * Lifeblood lure: Linecaster Lure FSM re-rolls (Locket Retry) until the roll is
    Lifeblood-attracted; every re-roll updates the 1.4x state.
  * Basic/Lifeblood lures only work in water, the Lava lure only in lava.
  * One-off items (ReelbugSource.reelbugGroupPersistent): while not yet rolled, each roll first takes the
    one-off with p = floor(chance)/99, skipping the main group; consumed at roll time. Per spot, from the
    save's SceneData persistent bools (or --oneoffs). Never lands with the Lifeblood lure (re-rolled away).
"""
import argparse
import json
import math
import os
import random
import struct
import sys
from collections import defaultdict

NOT_CHOSEN_MULTIPLIER = struct.unpack("<f", struct.pack("<f", 1.4))[0]  # 1.4f


def f32(x):
    return struct.unpack("<f", struct.pack("<f", x))[0]


# ---- exact port of Mono ArraySortHelper<T>.IntrospectiveSort (List<T>.Sort(Comparison<T>)) ----
def _swap_if_greater(keys, a, b):
    if a != b and keys[a][0] > keys[b][0]:
        keys[a], keys[b] = keys[b], keys[a]


def _insertion_sort(keys, lo, hi):
    for i in range(lo, hi):
        j = i
        t = keys[i + 1]
        while j >= lo and t[0] < keys[j][0]:
            keys[j + 1] = keys[j]
            j -= 1
        keys[j + 1] = t


def _down_heap(keys, i, n, lo):
    d = keys[lo + i - 1]
    while i <= n // 2:
        child = 2 * i
        if child < n and keys[lo + child - 1][0] < keys[lo + child][0]:
            child += 1
        if not d[0] < keys[lo + child - 1][0]:
            break
        keys[lo + i - 1] = keys[lo + child - 1]
        i = child
    keys[lo + i - 1] = d


def _heapsort(keys, lo, hi):
    n = hi - lo + 1
    for i in range(n // 2, 0, -1):
        _down_heap(keys, i, n, lo)
    for i in range(n, 1, -1):
        keys[lo], keys[lo + i - 1] = keys[lo + i - 1], keys[lo]
        _down_heap(keys, 1, i - 1, lo)


def _partition(keys, lo, hi):
    mid = lo + (hi - lo) // 2
    _swap_if_greater(keys, lo, mid)
    _swap_if_greater(keys, lo, hi)
    _swap_if_greater(keys, mid, hi)
    pivot = keys[mid]
    keys[mid], keys[hi - 1] = keys[hi - 1], keys[mid]
    left, right = lo, hi - 1
    while left < right:
        left += 1
        while keys[left][0] < pivot[0]:
            left += 1
        right -= 1
        while pivot[0] < keys[right][0]:
            right -= 1
        if left >= right:
            break
        keys[left], keys[right] = keys[right], keys[left]
    keys[left], keys[hi - 1] = keys[hi - 1], keys[left]
    return left


def _intro_sort(keys, lo, hi, depth):
    while hi > lo:
        n = hi - lo + 1
        if n <= 16:
            if n == 2:
                _swap_if_greater(keys, lo, hi)
            elif n == 3:
                _swap_if_greater(keys, lo, hi - 1)
                _swap_if_greater(keys, lo, hi)
                _swap_if_greater(keys, hi - 1, hi)
            elif n > 3:
                _insertion_sort(keys, lo, hi)
            return
        if depth == 0:
            _heapsort(keys, lo, hi)
            return
        depth -= 1
        p = _partition(keys, lo, hi)
        _intro_sort(keys, p + 1, hi, depth)
        hi = p - 1


def mono_sort(keys):
    n = len(keys)
    if n >= 2:
        depth, m = 0, n
        while m >= 1:
            depth += 1
            m //= 2
        _intro_sort(keys, 0, n - 1, 2 * depth)
    return keys


# ---- one roll -------------------------------------------------------------------------------
def roll_distribution(eff):
    """Exact per-index probability of Probability.GetRandomItemRootByProbability for weights eff."""
    n = len(eff)
    if n <= 1:
        return [1.0] * n  # count <= 1 returns array[0] unconditionally
    total = sum(w if abs(w) > 0.0001 else 1.0 for w in eff)
    slack = total - sum(eff)
    probs = [w / total for w in eff]
    if slack > 1e-9:
        last_idx = mono_sort([(w, i) for i, w in enumerate(eff)])[-1][1]
        probs[last_idx] += slack / total
    return probs


class GroupState:
    def __init__(self, entries, reelbugs, lure):
        self.base = [f32(e["weight"]) for e in entries]
        self.w = list(self.base)
        self.ids = [e["reelbug"] for e in entries]
        req = [reelbugs[i]["requiredLure"] for i in self.ids]
        self.allowed = [r is None or r == lure for r in req]
        self.rolls = 0

    def effective(self):
        return [w if ok else 0.0 for w, ok in zip(self.w, self.allowed)]

    def roll(self, rng):
        self.rolls += 1
        probs = roll_distribution(self.effective())
        r = rng.random()
        acc = 0.0
        k = len(probs) - 1
        for i, p in enumerate(probs):
            acc += p
            if r < acc:
                k = i
                break
        self.w = [self.base[i] if i == k else f32(self.w[i] * NOT_CHOSEN_MULTIPLIER) for i in range(len(self.w))]
        return self.ids[k]


def catch(state, lure, reelbugs, rng, max_rerolls=500):
    """One successful cast: returns the caught reelbug id (Lifeblood re-rolls until attracted)."""
    for _ in range(max_rerolls):
        rb = state.roll(rng)
        if reelbugs[rb]["behaviour"] == "NoReelbugs":
            return None
        if lure != "Lifeblood" or reelbugs[rb]["requiredLure"] == "Lifeblood":
            return rb
    return None


def first_catch_distribution(entries, reelbugs, lure, sims, rng):
    if lure != "Lifeblood":
        st = GroupState(entries, reelbugs, lure)
        out = defaultdict(float)
        for rid, p in zip(st.ids, roll_distribution(st.effective())):
            out[rid] += p
        return dict(out)
    out = defaultdict(float)
    for _ in range(sims):
        rb = catch(GroupState(entries, reelbugs, lure), lure, reelbugs, rng)
        out[rb] += 1 / sims
    return dict(out)


def oneoff_p1(chance):
    """ReelbugSource.GetReelbug: Random.Range(1, 100) is an int 1..99; the one-off is taken when it is <= chance."""
    return math.floor(chance) / 99


def spot_first_catch(entries, reelbugs, lure, oneoff_entries, chance, pending, sims, rng):
    """First-catch distribution at one spot, including its one-off persistent group while that is pending.
    The one-off roll skips the main group (its 1.4x state does not move) and is consumed at roll time.
    With the Lifeblood lure the one-off is rolled, is not attracted and is re-rolled away, so it never lands."""
    base = first_catch_distribution(entries, reelbugs, lure, sims, rng)
    if lure == "Lifeblood" or not oneoff_entries or not pending:
        return base
    p1 = oneoff_p1(chance)
    st = GroupState(oneoff_entries, reelbugs, lure)
    out = defaultdict(float)
    for k, v in base.items():
        out[k] += (1 - p1) * v
    for rid, p in zip(st.ids, roll_distribution(st.effective())):
        out[rid] += p1 * p
    return {k: v for k, v in out.items() if v > 0}


def mean_rolls_first_catch(entries, reelbugs, sims, rng):
    """Lifeblood lure: mean rolls (each extra one a 0.5 s Locket Retry) until the first attracted catch."""
    total = 0
    for _ in range(sims):
        st = GroupState(entries, reelbugs, "Lifeblood")
        catch(st, "Lifeblood", reelbugs, rng)
        total += st.rolls
    return total / sims


def catches_to_first_new(entries, reelbugs, lure, missing, sims, rng, cap=200):
    total, hits = 0, 0
    for _ in range(sims):
        st = GroupState(entries, reelbugs, lure)
        for n in range(1, cap + 1):
            rb = catch(st, lure, reelbugs, rng)
            if rb in missing:
                total += n
                hits += 1
                break
    return (total / hits) if hits else None


def catches_to_complete(entries, reelbugs, lure, targets, sims, rng, cap=5000):
    """Stay-until-done: fish this group continuously (fresh 1.4x state, every cast a successful catch)
    until every species in `targets` has been caught. Returns mean / median / p90 catches, mean rolls
    (rolls > catches only with the Lifeblood lure, whose re-rolls each cost a 0.5 s retry), and the
    share of runs that hit the cap."""
    if not targets:
        return None
    catches, rolls, capped = [], [], 0
    for _ in range(sims):
        st = GroupState(entries, reelbugs, lure)
        need = set(targets)
        n = 0
        while need and n < cap:
            rb = catch(st, lure, reelbugs, rng)
            n += 1
            need.discard(rb)
        if need:
            capped += 1
        catches.append(n)
        rolls.append(st.rolls)
    catches.sort()
    return {
        "mean": sum(catches) / sims,
        "median": catches[sims // 2],
        "p90": catches[min(sims - 1, int(sims * 0.9))],
        "meanRolls": sum(rolls) / sims,
        "cappedRuns": capped,
    }


def expected_stock(width):
    """Corpse Splash FSM: round(clamp(width,5,100) * perTile * U(0.8,1.2)); usable while Value > 1."""
    if width is None:
        return None
    w = min(max(width, 5.0), 100.0)
    if w > 30:
        return float("inf")  # Large Pool: never reports Depleted
    per_tile = 0.25 * 0.3 + 0.5 * 0.7 + 0.25 * 1.0
    return max(w * per_tile - 1, 0)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("data")
    ap.add_argument("--save")
    ap.add_argument("--lures", help="owned lures, default: inferred from deposited count")
    ap.add_argument("--sims", type=int, default=20000)
    ap.add_argument("--seed", type=int, default=1)
    ap.add_argument("--json")
    ap.add_argument("--include-unreachable", action="store_true",
                    help="include player-confirmed unreachable spots (developer view)")
    ap.add_argument("--oneoffs", choices=("pending", "done"),
                    help="one-off items: default read per spot from --save, else pending")
    a = ap.parse_args()
    rng = random.Random(a.seed)

    d = json.load(open(a.data, encoding="utf-8"))
    reelbugs, groups = d["reelbugs"], d["groups"]
    species = {k for k, v in reelbugs.items() if v["isSpecies"]}
    coll_to_rb = {v["collectible"]: k for k, v in reelbugs.items() if v["isSpecies"]}

    caught, save_bools = set(), None
    if a.save:
        sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
        import save_reader
        root = save_reader.decode_save(open(a.save, "rb").read())
        c = save_reader.caught_reelbugs(save_reader.find_player_data(root))
        save_bools = save_reader.persistent_bools(root)
        caught = {coll_to_rb[n] for n in c["deposited"] + list(c["inBag"]) if n in coll_to_rb}
        save_lures = set(c["ownedLures"])
    else:
        save_lures = {"Basic", "Lava", "Lifeblood"}
    missing = species - caught
    if a.lures:
        owned = set(a.lures.split(","))
    else:  # PlayerData.hasLavaLure / HasLocketLure from the save (all lures if no save given)
        owned = save_lures

    pools = defaultdict(lambda: {"sources": [], "kinds": set()})
    for s in d["sources"]:
        if s.get("unreachable") is not None and not a.include_unreachable:
            continue
        if s["castable"] and s["effectiveGroup"]:
            p = pools[s["effectiveGroup"]]
            p["sources"].append(s)
            p["kinds"].add(s["kind"])

    rows = []
    for gname, p in pools.items():
        entries = groups[gname]
        for lure in ("Basic", "Lava", "Lifeblood"):
            if lure not in owned:
                continue
            body = "lava" if lure == "Lava" else "water"
            if body not in p["kinds"]:
                continue
            if lure == "Lifeblood" and not any(reelbugs[e["reelbug"]]["requiredLure"] == "Lifeblood" for e in entries):
                continue
            dist = first_catch_distribution(entries, reelbugs, lure, a.sims, rng)
            p_new = sum(v for k, v in dist.items() if k in missing)
            new_here = sorted(((reelbugs[k]["displayName"], round(100 * v, 2)) for k, v in dist.items()
                               if k in missing and v > 0), key=lambda x: -x[1])
            exp_n = catches_to_first_new(entries, reelbugs, lure, missing, max(2000, a.sims // 10), rng) if p_new > 0 or new_here else None
            if p_new == 0 and exp_n is None:
                # reachable only via anti-repeat growth? check whether any missing has weight>0
                pass
            srcs = [s for s in p["sources"] if s["kind"] == body]
            stocks = [expected_stock((s.get("corpseSplash") or {}).get("poolWidth")) for s in srcs]
            targets = {k for k, v in dist.items() if k in missing and v > 0}
            done = catches_to_complete(entries, reelbugs, lure, targets, max(2000, a.sims // 10), rng)
            finite = [x for x in stocks if x is not None and x != float("inf")]
            if done and finite and not any(x == float("inf") for x in stocks):
                per_visit = max(max(finite), 1)  # best hole of this pool; a bench rest restocks it
                done["benchRestsNeeded"] = max(0, math.ceil(done["mean"] / per_visit) - 1)
            one_offs = []
            for s in srcs:
                o = s.get("oneOff")
                if not o:
                    continue
                if a.oneoffs:
                    pending = a.oneoffs == "pending"
                else:
                    pending = not (save_bools or {}).get((o["boolScene"], o["boolId"]), False)
                p1 = oneoff_p1(o["chance"]) if pending and lure != "Lifeblood" else 0.0
                one_offs.append({"key": s["key"], "item": ", ".join(e["reelbug"] for e in groups[o["group"]]),
                                 "pending": pending, "pOneOff": round(100 * p1, 2),
                                 "pNextNewHere": round(100 * p_new * (1 - p1), 2)})
            rows.append({
                "pool": gname, "lure": lure,
                "zoneFallback": any(s["groupIsZoneFallback"] for s in srcs),
                "scenes": sorted({s["scene"] for s in srcs}),
                "pNextNew": round(100 * p_new, 2),
                "expCatchesToNew": round(exp_n, 2) if exp_n else None,
                "newSpeciesHere": new_here,
                "stayUntilDone": {k: (round(v, 2) if isinstance(v, float) else v) for k, v in done.items()} if done else None,
                "oneOffSpots": one_offs,
                "maxCastsPerVisit": "unlimited" if any(x == float("inf") for x in stocks) else
                                    (round(max(x for x in stocks if x is not None), 1) if any(x is not None for x in stocks) else None),
                "firstCatchDistribution": {reelbugs[k]["displayName"] or k: round(100 * v, 2)
                                           for k, v in sorted(dist.items(), key=lambda kv: -kv[1]) if v > 0},
            })
    rows.sort(key=lambda r: (-r["pNextNew"], r["expCatchesToNew"] or 1e9))

    print(f"caught {len(caught)}/{len(species)} species; owned lures: {sorted(owned)}; missing: "
          f"{sorted(reelbugs[m]['displayName'] for m in missing)}\n")
    print(f"{'pool':26} {'lure':9} {'P(new)':>7} {'E[->new]':>8} {'all here: mean/med/p90':>22} "
          f"{'rolls':>6} {'casts/visit':>11}  new species here (per-catch %)")
    for r in rows:
        if r["pNextNew"] <= 0 and not r["newSpeciesHere"]:
            continue
        sd = r["stayUntilDone"]
        all_here = f"{sd['mean']:.1f}/{sd['median']}/{sd['p90']}" if sd else "-"
        rolls = f"{sd['meanRolls']:.1f}" if sd else "-"
        cpv = str(r["maxCastsPerVisit"])
        if sd and sd.get("benchRestsNeeded"):
            cpv += f" (+{sd['benchRestsNeeded']} bench)"
        print(f"{r['pool'][:26]:26} {r['lure']:9} {r['pNextNew']:>6.1f}% {str(r['expCatchesToNew']):>8} {all_here:>22} "
              f"{rolls:>6} {cpv:>11}  " + ", ".join(f"{n} {p}%" for n, p in r["newSpeciesHere"]))
        for o in r["oneOffSpots"]:
            if o["pending"] and o["pOneOff"]:
                print(f"{'':26} {'':9} one-time item at {o['key']}: {o['item']} {o['pOneOff']}% of the first roll "
                      f"(P(new) there {o['pNextNewHere']}%)")
    print("\nP(new): next catch is an uncaught species (fresh state). E[->new]: mean catches until one is.\n"
          "all here: catches to collect EVERY uncaught species this pool can give, staying put (mean/median/p90).\n"
          "rolls: mean rolls for that run (> catches only with Lifeblood, each extra roll = a 0.5 s retry).")
    if a.json:
        with open(a.json, "w", encoding="utf-8") as fh:
            json.dump({"caught": sorted(caught), "missing": sorted(missing), "ownedLures": sorted(owned),
                       "pools": rows}, fh, indent=1, ensure_ascii=False)


if __name__ == "__main__":
    main()
