"""Validate and apply the hand-kept list before it can hide any fishing spot."""
import json
from pathlib import Path

LIST_PATH = Path(__file__).resolve().parent.parent / "data" / "unreachable_spots.json"
REASONS = {"obstructed", "hidden", "encounter", "other"}
STATUSES = {"confirmed", "suspected"}


def load_entries(path=LIST_PATH):
    with open(path, encoding="utf-8") as fh:
        return json.load(fh)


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
        if entry.get("scene") != src["sceneName"] or entry.get("go") != src["go"]:
            raise ValueError(f"{key}: unreachable scene/go drift; expected {src['sceneName']!r}/{src['go']!r}")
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
