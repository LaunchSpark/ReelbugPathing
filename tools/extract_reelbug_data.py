"""Extract reelbug catch data from a Silksong install into one JSON file.

Usage: python -I extract_reelbug_data.py <game _Data dir> <scan sources.json> <out.json>

Reads (all from the install, nothing from the web):
  - ReelbugGroup assets      (weighted catch tables)
  - Reelbug assets           (lure requirement, behaviour, difficulty, tools, collectible)
  - CollectableItemReelbug   (which catches count toward the 60-species collection)
  - Global Reelbug Settings  (per-MapZone fallback group)
  - EN localisation sheets   (display names)
and merges the per-scene ReelbugSource list produced by scan_scenes.py.
"""
import base64
import json
import os
import re
import sys
import warnings

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from unreachable_spots import apply_entries, load_entries

warnings.filterwarnings("ignore")
import UnityPy  # noqa: E402
from Crypto.Cipher import AES  # noqa: E402

UnityPy.config.FALLBACK_UNITY_VERSION = "6000.0.61f1"

LOC_KEY = b"UKu52ePUBwetZ9wNX88o54dnfKRu0T1l"  # TeamCherry.SharedUtils.Encryption
LURES = {-1: None, 0: "Basic", 1: "Lava", 2: "Lifeblood"}  # Reelbug.LureTypes
BEHAVIOUR = ["Flip", "Plop", "Flop", "Roll", "Coral", "Item", "Currency", "Junk", "Boss", "NoReelbugs", "SnaggedItem"]
DIFFICULTY = ["Junk", "Easy", "Normal", "Hard"]
REWARD_TIER = ["Common", "Uncommon", "Rare"]
MAP_ZONES = ["NONE", "TEST_AREA", "PATH_OF_BONE", "GREYMOOR", "SHELLWOOD_THICKET", "RED_CORAL_GORGE", "CITY_OF_SONG",
             "THE_SLAB", "GLOOM", "DUSTPENS", "BELLTOWN", "HUNTERS_NEST", "BONETOWN", "MOSS_CAVE", "PHARLOOM_BAY",
             "DOCKS", "WILDS", "WEAVER_SHRINE", "BONECHURCH", "MOSSTOWN", "LIBRARY", "CLOVER", "UNDERSTORE",
             "COG_CORE", "PEAK", "DUST_MAZE", "WARD", "HANG", "ARBORIUM", "CRADLE", "PILGRIMS_REST", "HALFWAY_HOUSE",
             "JUDGE_STEPS", "MEMORY", "CRAWLSPACE", "WISP", "SWAMP", "ABYSS", "AQUEDUCT", "SURFACE", "FRONT_GATE",
             "CORAL_CAVERNS", "KELP_FOREST", "BAY_FORT", "UNDERSEA"]  # GlobalEnums.MapZone


def load_localisation(resources_assets):
    env = UnityPy.load(resources_assets)
    table = {}
    for obj in env.objects:
        if obj.type.name != "TextAsset":
            continue
        d = obj.read()
        if not d.m_Name.startswith("EN_"):
            continue
        raw = d.m_Script
        raw = raw.encode("utf-8", "surrogateescape") if isinstance(raw, str) else raw
        dec = AES.new(LOC_KEY, AES.MODE_ECB).decrypt(base64.b64decode(raw))
        text = dec[:-dec[-1]].decode("utf-8")
        sheet = d.m_Name[3:]
        for key, val in re.findall(r'<entry name="([^"]+)">(.*?)</entry>', text, re.S):
            table[(sheet, key)] = re.sub(r"&#8217;", "'", val)
    return table


# WorldInfo.SubSceneNameSuffixes: additive sub-scenes share their base scene's map piece, tilemap and save keys.
SUB_SCENE_SUFFIXES = ["_boss_defeated", "_boss", "_preload", "_bellway", "_mapper", "_boss_golem", "_boss_golem_rest",
                      "_boss_beastfly", "_additive", "_pre", "_caravan", "_festival"]


def base_scene_name(name):
    """GameManager.InternalBaseSceneName: strip the first matching sub-scene suffix (case-insensitive)."""
    for suffix in SUB_SCENE_SUFFIXES:
        if name.lower().endswith(suffix):
            return name[:-len(suffix)]
    return name


def game_build():
    """Steam build id recorded when the game code was copied (gamecode/VERSION.txt)."""
    path = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "gamecode", "VERSION.txt")
    m = re.search(r"buildid (\d+)", open(path, encoding="utf-8").read())
    return m.group(1) if m else None


def one_off(s):
    """ReelbugSource one-off group and the PersistentBoolItem that saves caughtReelbugPersistent.
    PersistentItem.EnsureSaveData: empty ID -> GameObject name, empty SceneName -> base scene name."""
    if not s.get("persistentGroup"):
        return None
    bools = [p for p in s.get("persistentItems", []) if p.get("kind") == "bool" and p["go"] == s["go"]]
    assert len(bools) == 1, f"{s['key']}: {len(bools)} bool items on the source object"
    b = bools[0]
    return {"group": s["persistentGroup"], "chance": s["persistentChance"],
            "boolId": b["ID"] or s["go"], "boolScene": b["SceneName"] or s["baseScene"]}


def main():
    data_dir, sources_path, out_path = sys.argv[1:4]
    aa = os.path.join(data_dir, "StreamingAssets", "aa", "StandaloneWindows64")
    da = os.path.join(aa, "dataassets_assets_assets", "dataassets")
    env = UnityPy.load(
        os.path.join(da, "reelbuggroups.bundle"),
        os.path.join(da, "reelbugreferences.bundle"),
        os.path.join(da, "reelbugregions.bundle"),
        os.path.join(da, "collectables", "reelbugs.bundle"),
        os.path.join(da, "collectables", "collectableitems.bundle"),
        os.path.join(da, "tools", "toolitems.bundle"),
        os.path.join(aa, "globalsettings_assets_all.bundle"),
    )
    by_pid = {}
    for obj in env.objects:
        if obj.type.name == "MonoBehaviour":
            try:
                by_pid[obj.path_id] = obj.read_typetree()
            except Exception:  # noqa: BLE001
                pass
    loc = load_localisation(os.path.join(data_dir, "resources.assets"))

    def name_of(pptr):
        if not pptr or not pptr.get("m_PathID"):
            return None
        t = by_pid.get(pptr["m_PathID"])
        return t["m_Name"] if t else f"?{pptr['m_PathID']}"

    def text(ls):
        return loc.get((ls.get("Sheet"), ls.get("Key"))) if ls and ls.get("Key") else None

    reelbugs, groups = {}, {}
    for pid, t in by_pid.items():
        if "requiredLureType" in t and "behaviour" in t:  # Reelbug
            coll = by_pid.get((t.get("collectibleItem") or {}).get("m_PathID"))
            is_species = bool(coll and "rewardTier" in coll)  # CollectableItemReelbug
            region = by_pid.get((coll or {}).get("region", {}).get("m_PathID")) if is_species else None
            reelbugs[t["m_Name"]] = {
                "displayName": text(coll.get("displayName")) if coll else None,
                "requiredLure": LURES[t["requiredLureType"]],
                "behaviour": BEHAVIOUR[t["behaviour"]],
                "catchDifficulty": DIFFICULTY[t["catchDifficulty"]],
                "isSpecies": is_species and bool(t.get("showInCollection", 1)),
                "collectible": coll["m_Name"] if coll else None,
                "rewardTier": REWARD_TIER[coll["rewardTier"]] if is_species else None,
                "region": region["m_Name"] if region else None,
                "regionHint": text(region.get("hintDescription")) if region else None,
                "affinityTools": [name_of(p) for p in t.get("affinityTools", [])],
                "disaffinityTools": [name_of(p) for p in t.get("disaffinityTools", [])],
            }
        elif "reelbugGroup" in t and isinstance(t["reelbugGroup"], list):  # ReelbugGroup
            groups[t["m_Name"]] = [{"reelbug": name_of(e["Reelbug"]), "weight": e["Probability"]}
                                   for e in t["reelbugGroup"]]
        elif "mapZoneDefaultGroups" in t:
            zone_defaults = {MAP_ZONES[i]: name_of(p) for i, p in enumerate(t["mapZoneDefaultGroups"])}

    scan = json.load(open(sources_path, encoding="utf-8"))["sources"]
    sources, scene_sizes, per_scene = [], {}, {}
    for s in scan:
        s = dict(s)
        scene_name = s.get("sceneName") or s["scene"]
        size = s.pop("sceneSize", None)
        s.pop("rootTilemaps", None)
        if size:
            scene_sizes[scene_name] = size
        index = per_scene.get(scene_name, 0)
        per_scene[scene_name] = index + 1
        s["sceneName"], s["index"], s["key"] = scene_name, index, f"{scene_name}#{index}"
        s["baseScene"] = base_scene_name(scene_name)
        s["oneOff"] = one_off(s)
        zone = MAP_ZONES[s["sceneMapZone"]] if s.get("sceneMapZone") is not None else None
        effective = s["group"] or (zone_defaults.get(zone) if zone else None)
        # ReelbugSource.CanCatchReelbug (rejectLure / flow hazard / lavafall) and the Linecaster Lure
        # FSM "Water Enter" state: CheckCurrentMapZone ABYSS -> Abyss Fail.
        castable = not (s["rejectLure"] or s["isFlowHazard"] or s["isLavaFall"] or zone == "ABYSS")
        cs = s.get("corpseSplash") or {}
        sources.append({**s, "sceneMapZoneName": zone, "effectiveGroup": effective,
                        "groupIsZoneFallback": s["group"] is None, "castable": castable,
                        "hasStock": bool(cs)})

    # Alternate-state water decoded from the scene FSMs (data/alt_states.json)
    alt_path = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "data", "alt_states.json")
    alt = {v["key"]: v for v in json.load(open(alt_path, encoding="utf-8"))["variants"]}
    keys = {s["key"] for s in sources}
    assert set(alt) <= keys, f"alt_states keys not found: {set(alt) - keys}"
    for s in sources:
        v = alt.get(s["key"])
        s["variant"] = {k: x for k, x in v.items() if k not in ("key", "source")} if v else None

    apply_entries(sources, load_entries())

    out = {
        "meta": {
            "source": "Extracted from the local game install by tools/extract_reelbug_data.py",
            "gameBuild": game_build(),
            "unityVersion": UnityPy.config.FALLBACK_UNITY_VERSION,
            "notes": "weights are raw ReelbugGroup.Probability values (not normalised)",
        },
        "reelbugs": dict(sorted(reelbugs.items())),
        "groups": dict(sorted(groups.items())),
        "mapZoneDefaultGroups": zone_defaults,
        "sceneSizes": dict(sorted(scene_sizes.items())),
        "sources": sources,
    }
    os.makedirs(os.path.dirname(os.path.abspath(out_path)), exist_ok=True)
    with open(out_path, "w", encoding="utf-8") as fh:
        json.dump(out, fh, indent=1, ensure_ascii=False)
    species = [k for k, v in reelbugs.items() if v["isSpecies"]]
    print(f"reelbugs={len(reelbugs)} species={len(species)} groups={len(groups)} sources={len(sources)}")


if __name__ == "__main__":
    main()
