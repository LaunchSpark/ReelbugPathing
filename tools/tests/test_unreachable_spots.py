"""Exclusions must never silently hide a different spot after a new scan."""
import copy
import json
from pathlib import Path
import subprocess
import sys

import pytest

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from unreachable_spots import apply_entries, validate_entries


def source():
    return {"key": "S#0", "sceneName": "S", "go": "Water", "castable": True}


def entry(status="confirmed"):
    return {"key": "S#0", "scene": "S", "go": "Water", "reason": "hidden",
            "note": "No surface", "status": status, "evidence": "Player checked in game"}


def test_only_confirmed_entries_exclude_and_removed_entries_clear_flags():
    src = source()
    apply_entries([src], [entry()])
    assert src["unreachable"] == {"reason": "hidden", "note": "No surface"}
    apply_entries([src], [entry("suspected")])
    assert src["unreachable"] is None
    apply_entries([src], [entry()])
    apply_entries([src], [])
    assert src["unreachable"] is None


@pytest.mark.parametrize("status", ["confirmed", "suspected"])
@pytest.mark.parametrize("field,value,message", [
    ("key", "S#1", "key not found"),
    ("scene", "Other", "scene/go drift"),
    ("go", "Other Water", "scene/go drift"),
    ("reason", "guess", "invalid unreachable reason"),
    ("status", "maybe", "invalid unreachable status"),
    ("note", "", "needs note"),
    ("evidence", "", "needs evidence"),
])
def test_bad_entry_is_rejected_before_mutating_sources(status, field, value, message):
    src = source()
    bad = entry(status)
    bad[field] = value
    original = copy.deepcopy(src)
    with pytest.raises(ValueError, match=message):
        apply_entries([src], [bad])
    assert src == original


def test_duplicate_and_noncastable_entries_are_rejected():
    with pytest.raises(ValueError, match="duplicate unreachable key"):
        validate_entries([source()], [entry(), entry()])
    with pytest.raises(ValueError, match="not castable"):
        validate_entries([dict(source(), castable=False)], [entry()])


def test_snapshot_keeps_confirmed_spots_and_their_notes(tmp_path):
    root = Path(__file__).resolve().parents[2]
    data = json.loads((root / "data/reelbug_data.json").read_text(encoding="utf-8"))
    src = next(s for s in data["sources"] if s["castable"])
    confirmed = dict(entry(), key=src["key"], scene=src["sceneName"], go=src["go"])
    apply_entries(data["sources"], [confirmed])
    input_path, output_path = tmp_path / "data.json", tmp_path / "snapshot.json"
    input_path.write_text(json.dumps(data), encoding="utf-8")
    subprocess.run([sys.executable, "-I", str(root / "tools/export_mod_snapshot.py"),
                    str(input_path), str(output_path)], check=True, capture_output=True, text=True)
    spots = json.loads(output_path.read_text(encoding="utf-8"))["spots"]
    assert len(spots) == 263
    flagged = [s for s in spots if s["unreachable"] is not None]
    assert len(flagged) == 1
    assert flagged[0]["key"] == src["key"]
    assert flagged[0]["unreachable"] == {"reason": "hidden", "note": "No surface"}
