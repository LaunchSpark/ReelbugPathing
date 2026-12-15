"""Validate and apply the hand-kept lists (unreachable spots, alternate-state variants) before they can
hide or change any fishing spot. Both name a spot by its scan-order key, so each entry also carries the
object's identity: scene and GameObject name, plus its x position where two objects in one scene share
a name (a re-scan can swap their order)."""
import json
from pathlib import Path

LIST_PATH = Path(__file__).resolve().parent.parent / "data" / "unreachable_spots.json"
REASONS = {"obstructed", "hidden", "encounter", "other"}
STATUSES = {"confirmed", "suspected"}


def load_entries(path=LIST_PATH):
    with open(path, encoding="utf-8") as fh:
        return json.load(fh)


X_TOLERANCE = 0.5


def check_identity(entry, src, sources, label):
    """The entry must still name the object it was written for."""
    key = src["key"]
    if entry.get("scene") != src["sceneName"] or entry.get("go") != src["go"]:
        raise ValueError(f"{key}: {label} scene/go drift; expected {src['sceneName']!r}/{src['go']!r}")
    twins = [s for s in sources if s is not src and s["sceneName"] == src["sceneName"] and s["go"] == src["go"]]
    if not twins and "x" not in entry:
        return
    x = entry.get("x")
    if not isinstance(x, (int, float)):
        raise ValueError(f"{key}: {label} entry needs x: {len(twins) + 1} objects in {src['sceneName']} have the same name "
                         f"{src['go']!r}; this one is at x = {src['pos'][0]:.1f}")
    if abs(x - src["pos"][0]) > X_TOLERANCE:
        raise ValueError(f"{key}: {label} position drift; entry x = {x}, object at x = {src['pos'][0]:.1f}")


def validate_entries(sources, entries):
    """Reject stale keys/object identities, including entries still only suspected."""
    if not isinstance(entries, list):
        raise ValueError("unreachable list must be an array")
    by_key = {s["key"]: s for s in sources}
    seen = set()
    for entry in entries:
        if not isinstance(entry, dict):
            raise ValueError("unreachable entry must be an object")
        key = entry.get("key")
        if not isinstance(key, str) or key not in by_key:
            raise ValueError(f"unreachable key not found: {key!r}")
        if key in seen:
            raise ValueError(f"duplicate unreachable key: {key}")
        seen.add(key)
        src = by_key[key]
        check_identity(entry, src, sources, "unreachable")
        if not src.get("castable"):
            raise ValueError(f"{key}: unreachable source is not castable")
        if entry.get("reason") not in REASONS:
            raise ValueError(f"{key}: invalid unreachable reason {entry.get('reason')!r}")
        if entry.get("status") not in STATUSES:
            raise ValueError(f"{key}: invalid unreachable status {entry.get('status')!r}")
        for field in ("note", "evidence"):
            if not isinstance(entry.get(field), str) or not entry[field].strip():
                raise ValueError(f"{key}: unreachable entry needs {field}")
    return {e["key"]: {"reason": e["reason"], "note": e["note"]}
            for e in entries if e["status"] == "confirmed"}


def apply_entries(sources, entries):
    confirmed = validate_entries(sources, entries)
    for src in sources:
        src["unreachable"] = confirmed.get(src["key"])


def validate_variants(sources, variants):
    """data/alt_states.json variants by key, without their key, identity and source fields."""
    by_key = {s["key"]: s for s in sources}
    found = {}
    for v in variants:
        key = v.get("key")
        if key not in by_key:
            raise ValueError(f"alt_states key not found: {key!r}")
        check_identity(v, by_key[key], sources, "alt_states")
        found[key] = {k: x for k, x in v.items() if k not in ("key", "scene", "go", "x", "source")}
    return found


def apply_variants(sources, variants):
    found = validate_variants(sources, variants)
    for src in sources:
        src["variant"] = found.get(src["key"])
