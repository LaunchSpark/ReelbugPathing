"""Hand-kept lists (unreachable spots, alternate-state variants) must never silently hit a different
object after a re-scan, including when two objects in one scene share a name."""
from pathlib import Path
import sys

import pytest

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from unreachable_spots import apply_entries, apply_variants


def twins():
    # Bone_East_LavaChallenge: two "Lava Box" objects; scan order decides #0 and #1
    return [{"key": "S#0", "sceneName": "S", "go": "Lava Box", "pos": [32.37, 2.35], "castable": True},
            {"key": "S#1", "sceneName": "S", "go": "Lava Box", "pos": [17.5, 2.45], "castable": True}]


def unreachable(x=None):
    e = {"key": "S#0", "scene": "S", "go": "Lava Box", "reason": "other", "note": "n",
         "status": "confirmed", "evidence": "e"}
    if x is not None:
        e["x"] = x
    return e


def variant(**over):
    v = {"key": "S#1", "scene": "S", "go": "Lava Box", "x": 17.5, "set": "s", "label": "l",
         "condition": {"kind": "never"}, "source": "fsm"}
    v.update(over)
    return v


def test_same_named_unreachable_entry_needs_x():
    with pytest.raises(ValueError, match="same name"):
        apply_entries(twins(), [unreachable()])


def test_same_named_unreachable_entry_on_the_other_object_is_rejected():
    with pytest.raises(ValueError, match="position drift"):
        apply_entries(twins(), [unreachable(x=17.5)])


def test_same_named_unreachable_entry_with_its_x_applies():
    srcs = twins()
    apply_entries(srcs, [unreachable(x=32.4)])
    assert srcs[0]["unreachable"] == {"reason": "other", "note": "n"}
    assert srcs[1]["unreachable"] is None


def test_variant_applies_to_its_object():
    srcs = twins()
    apply_variants(srcs, [variant()])
    assert srcs[1]["variant"] == {"set": "s", "label": "l", "condition": {"kind": "never"}}
    assert srcs[0]["variant"] is None


def test_variant_after_a_swapped_scan_order_is_rejected():
    srcs = twins()
    srcs[0]["pos"], srcs[1]["pos"] = srcs[1]["pos"], srcs[0]["pos"]
    with pytest.raises(ValueError, match="position drift"):
        apply_variants(srcs, [variant()])


@pytest.mark.parametrize("field,value,message", [
    ("key", "S#9", "key not found"),
    ("scene", "Other", "scene/go drift"),
    ("go", "Water", "scene/go drift"),
])
def test_bad_variant_is_rejected(field, value, message):
    with pytest.raises(ValueError, match=message):
        apply_variants(twins(), [variant(**{field: value})])


def test_variant_without_identity_is_rejected():
    v = variant()
    del v["go"]
    with pytest.raises(ValueError, match="scene/go drift"):
        apply_variants(twins(), [v])
