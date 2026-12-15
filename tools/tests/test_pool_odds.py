"""Tests for the reference odds tool (run: python -m pytest tools/tests -q)."""
import os
import random
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
import pool_odds  # noqa: E402
import save_reader  # noqa: E402


def sp(lure=None):
    return {"requiredLure": lure, "behaviour": "Flop", "isSpecies": True}


def junk():
    return {"requiredLure": None, "behaviour": "Junk", "isSpecies": False}


def item():
    return {"requiredLure": None, "behaviour": "Item", "isSpecies": False}


RB = {"A": sp(), "B": sp(), "J": junk(), "Item": item(), "L": sp("Lifeblood")}
MAIN = [{"reelbug": "A", "weight": 3}, {"reelbug": "B", "weight": 1}]
ONE = [{"reelbug": "Item", "weight": 1}]
LB_MAIN = [{"reelbug": "J", "weight": 3}, {"reelbug": "L", "weight": 1}]


def test_oneoff_p1_uses_floor_over_99():
    assert pool_odds.oneoff_p1(20.0) == 20 / 99
    assert pool_odds.oneoff_p1(20.9) == 20 / 99


def test_spot_first_catch_mixes_pending_oneoff():
    d = pool_odds.spot_first_catch(MAIN, RB, "Basic", ONE, 20.0, True, 0, random.Random(1))
    p1 = 20 / 99
    assert abs(d["Item"] - p1) < 1e-12
    assert abs(d["A"] - (1 - p1) * 0.75) < 1e-12
    assert abs(d["B"] - (1 - p1) * 0.25) < 1e-12
    assert abs(sum(d.values()) - 1) < 1e-12


def test_spot_first_catch_done_oneoff_is_plain():
    d = pool_odds.spot_first_catch(MAIN, RB, "Basic", ONE, 20.0, False, 0, random.Random(1))
    assert "Item" not in d
    assert abs(d["A"] - 0.75) < 1e-12


def test_spot_first_catch_without_oneoff_is_plain():
    d = pool_odds.spot_first_catch(MAIN, RB, "Basic", None, 0.0, True, 0, random.Random(1))
    assert d == pool_odds.first_catch_distribution(MAIN, RB, "Basic", 0, random.Random(1))


def test_lifeblood_ignores_oneoff():
    d = pool_odds.spot_first_catch(LB_MAIN, RB, "Lifeblood", ONE, 99.0, True, 2000, random.Random(1))
    assert "Item" not in d
    assert abs(sum(d.values()) - 1) < 1e-9
    assert d == {"L": 1.0} or abs(d["L"] - 1.0) < 1e-9


def test_mean_rolls_first_catch_counts_rerolls():
    # J 3 : L 1 -> the first roll lands L with p = 1/4; re-rolls raise L via the 1.4x state, so 1 < mean < 4
    m = pool_odds.mean_rolls_first_catch(LB_MAIN, RB, 20000, random.Random(1))
    assert 1.0 < m < 4.0


def test_zero_weight_slack_goes_to_last_sorted():
    assert pool_odds.roll_distribution([0.0, 2.0, 1.0]) == [0.0, 3 / 4, 1 / 4]


def test_persistent_bools_reads_serialized_list():
    root = {"sceneData": {"persistentBools": {"serializedList": [
        {"SceneName": "Bone_East_14b", "ID": "Lava Box (1)", "Value": True, "Mutator": 0}]}}}
    assert save_reader.persistent_bools(root) == {("Bone_East_14b", "Lava Box (1)"): True}


def _unreachable_data(unreachable):
    rb = {k: dict(v, displayName=k, collectible=k) for k, v in RB.items()}
    src = {"key": "S#0", "scene": "s", "sceneName": "S", "go": "Water", "kind": "water", "castable": True,
           "effectiveGroup": "G", "groupIsZoneFallback": False, "oneOff": None,
           "corpseSplash": {"poolWidth": 40.0}, "unreachable": unreachable}
    return {"reelbugs": rb, "groups": {"G": MAIN}, "sources": [src]}


def _run_pools(tmp_path, monkeypatch, data, *flags):
    import json
    path = tmp_path / "data.json"
    out = tmp_path / "out.json"
    path.write_text(json.dumps(data), encoding="utf-8")
    monkeypatch.setattr(sys, "argv", ["pool_odds.py", str(path), "--sims", "200", "--json", str(out), *flags])
    pool_odds.main()
    return [r["pool"] for r in json.loads(out.read_text(encoding="utf-8"))["pools"]]


def test_unreachable_source_is_not_pooled(tmp_path, monkeypatch):
    data = _unreachable_data({"reason": "hidden", "note": "no surface"})
    assert _run_pools(tmp_path, monkeypatch, data) == []
    assert _run_pools(tmp_path, monkeypatch, data, "--include-unreachable") == ["G"]
    assert _run_pools(tmp_path, monkeypatch, _unreachable_data(None)) == ["G"]


def test_unreachable_lava_does_not_enable_lava_lure_for_shared_water_group(tmp_path, monkeypatch):
    import json
    data = _unreachable_data(None)
    data["sources"].append(dict(data["sources"][0], key="L#0", kind="lava",
                                unreachable={"reason": "hidden", "note": "No surface"}))
    assert _run_pools(tmp_path, monkeypatch, data, "--lures", "Basic,Lava") == ["G"]
    assert [r["lure"] for r in json.loads((tmp_path / "out.json").read_text(encoding="utf-8"))["pools"]] == ["Basic"]
    assert _run_pools(tmp_path, monkeypatch, data, "--lures", "Lava") == []
    assert _run_pools(tmp_path, monkeypatch, data, "--lures", "Lava", "--include-unreachable") == ["G"]


def test_legacy_source_without_unreachable_field_stays_pooled(tmp_path, monkeypatch):
    data = _unreachable_data(None)
    del data["sources"][0]["unreachable"]
    assert _run_pools(tmp_path, monkeypatch, data) == ["G"]
