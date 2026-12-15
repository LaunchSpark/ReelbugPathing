# Map Fishing Mode Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A BepInEx 5 plugin for Hollow Knight: Silksong that adds a fishing mode to the zoomed-in inventory map: a marker on every fishable body of water, a lock-on cursor, and a Hunter's-Journal-style panel with per-catch odds computed exactly as `tools/pool_odds.py` does.

**Architecture:** Python tools (the reference implementation) export a JSON snapshot of spots, groups and reelbugs plus a golden-odds file. A UI-free C# library (`ReelbugFishing.Core`) ports the odds rules and the view logic and is unit-tested against the golden file. A thin plugin (`ReelbugFishing`) reads live player state, patches the map with Harmony and draws markers, cursor and panel from cloned game UI.

**Tech Stack:** Python 3.12 (venv at `gamecode/.venv`, UnityPy 1.25.4, pytest), C# (LangVersion 9, no records), `netstandard2.1` libraries, xUnit on `net8.0`, Newtonsoft.Json 13 (the game ships `Newtonsoft.Json.dll`), BepInEx 5.4.23.4 via `silksong_modding/BepInExPack_Silksong` 1.0.3, HarmonyX (bundled with BepInEx), Unity Input System.

**Spec:** [docs/superpowers/specs/2026-12-15-map-fishing-mode-design.md](../specs/2026-12-15-map-fishing-mode-design.md). Mechanics: [docs/reelbug-mechanics.md](../../reelbug-mechanics.md).

## Global Constraints

- Game: Silksong PC (Steam), Unity 6000.0.61f1, Mono. Verified against Steam build 27374781 with the Sea of Sorrow day-one patch. Install: `D:\SteamLibrary\steamapps\common\Hollow Knight Silksong`.
- `gamecode/` stays git-ignored. Never commit game assemblies, decompiled code or bundles. Reference game DLLs from the install path with `Private=false`.
- The mod never writes player data and never adds or removes the player's placed markers. The save is only ever read from a copy.
- Normal map behaviour with fishing mode off is unchanged: pins, the S cycle's three states, and marker placement and removal.
- The persisted `MapPinVisibilityState` is always one of the game's three states (0 PinsAndKey, 1 Pins, 2 None), never Fishing.
- Every percentage in the panel is a share of all outcomes at that spot; each lure section sums to 100%.
- Panel numbers equal `tools/pool_odds.py`: exact for the Linecaster (Basic) and Lava lures (to 1e-9), within 0.5 percentage points for the Lifeblood lure.
- Python is run as `./gamecode/.venv/Scripts/python -I ...` from the repo root (Git Bash). Print only ASCII (the console is cp1252).
- Config keys: `ToggleKey` (default `F`), `AddToSuperCycle` (default `true`), `Enabled` (default `true`), `ShowUnreachableSpots` (default `false`, added in Task 10b).
- **No new player-facing text** (player's rule, 2026-12-15). Everything the player sees is the game's own localised text (species, item, lure and area names, the map's key-prompt strings), a number or percentage, or a game sprite. Core view models carry data (ids, flags, numbers), never display sentences. Developer-only text stays in English: BepInEx log lines, config descriptions, and the unreachable note shown only with `ShowUnreachableSpots` on.
- Stale data: a warning sprite in the panel footer; the log line, verbatim: `Fishing data may be out of date: re-run the extractor`, followed by the details.
- Commit messages end with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.

## Review Focus

1. **Duplicate GameObject names in one scene** (5 scenes): two spots with the same `go` must stay two markers with their own keys and odds, and a one-off flag lookup must not read the other object's bool. Test: `check_data.py` asserts spot keys are unique and every one-off `boolId` is unique within its scene (Task 2); `SnapshotTests.SpotKeysAreUnique` (Task 5).
2. **A spot whose group is the map-zone fallback, or whose effective group is missing from `groups`**: the panel must use the zone default, and a missing group must give "no data" rather than a crash. Test: `PanelModelTests.MissingGroupGivesNoDataPanel` (Task 8).
3. **Zero-weight entries under a lure filter** (Chask in Lava Fields Right/Mid, Bay groups with Linecaster): a weight-0 species must show as 0% and must not count as "catchable" for the dull rule, while its slack lands on the last sorted entry. Test: `OddsEngineTests.LavaFieldsRightChaskIsZero` and `CatchStatusTests.ZeroWeightSpeciesDoesNotKeepMarkerLit` (Tasks 6, 7).
4. **Player state not available** (`PlayerData.instance` or `SceneData.instance` null, e.g. map opened during a scene transition): fishing mode must not enter, and must log once instead of throwing every frame. Test: `GameStateReader.ReadProgress` returns `null` (Task 9) and `FishingMode.TryEnter` returns false with one log line; checked in Task 10's in-game checklist.
5. **Lifeblood odds when the Lifeblood precompute is still running** (background thread at load): the panel must show the Basic table and a calculating indicator (a sprite, not a word), never a half-filled table or an exception. Test: `OddsEngineTests.LifebloodNotReadyReturnsNull` (Task 6).
6. **Unreachable-list drift after a re-scan**: spot keys are `scene#index` in scan order, so a game patch can shift an index and make an entry hide a different, fishable spot. An entry whose `scene` + `go` no longer match its key must fail `check_data.py`, never silently hide a spot. Test: `check_data.py` (Task 10b).
7. **English text reaching the player**: any hard-coded string in a panel, marker or prompt is a translation the player has to maintain. Core view models must expose no display text, and the plugin may set a `TMP_Text` only from a game lookup (localised name, existing prompt string) or a formatted number. Test: `PanelModelTests.ModelHasNoDisplayText` (Task 8b); review every `.text =` in `mod/ReelbugFishing/Fishing/`; Task 13's language check.

---

## File structure

```
mod/
  Directory.Build.props            SilksongDir, GameManaged, ProfileDir, LangVersion, shared props
  ReelbugFishing.sln
  ReelbugFishing.Core/             netstandard2.1, no Unity references
    ReelbugFishing.Core.csproj     Newtonsoft.Json 13.0.3
    Lure.cs                        enum Lure { Basic, Lava, Lifeblood } + LureNames
    Snapshot.cs                    snapshot model + Snapshot.Parse(json)
    IReelbugDataSource.cs          the data-source seam + EmbeddedSnapshotSource
    Rng.cs                         SplitMix64 deterministic RNG (same stream on Mono and CoreCLR)
    MonoIntroSort.cs               exact port of tools/pool_odds.py mono_sort
    GroupState.cs                  roll distribution, float32 x1.4f state, one roll
    OddsEngine.cs                  fresh first-catch odds per group/lure, one-off mixing, rolls per catch
    CatchStatus.cs                 PlayerProgress, P(new), dull rule, lure badge
    PanelModel.cs                  rows, sections, stock and flags; data only, no display text (UI-free)
    SuperCycle.cs                  S-cycle decision
    StaleCheck.cs                  snapshot-vs-live group comparison
  ReelbugFishing.Core.Tests/       net8.0 xUnit
    golden.json                    generated by tools/export_golden.py
    *Tests.cs
  ReelbugFishing/                  the BepInEx plugin, netstandard2.1
    ReelbugFishing.csproj          refs BepInEx, 0Harmony, game DLLs; embeds Resources/snapshot.json; Deploy target
    Plugin.cs, PluginConfig.cs
    Resources/snapshot.json        generated by tools/export_mod_snapshot.py
    Game/GameStateReader.cs, Game/MapGeometry.cs, Game/StaleDataMonitor.cs, Game/GameUi.cs
    Fishing/FishingMode.cs, Fishing/MapPatches.cs, Fishing/MarkerLayer.cs, Fishing/FishingCursor.cs, Fishing/FishingPanel.cs
  README.md                        build, deploy, profile setup
tools/
  scan_scenes.py                   (modify) real scene names, tilemap sizes, persistent item kinds
  extract_reelbug_data.py          (modify) sceneSizes, oneOff ids, variants
  save_reader.py                   (modify) persistent_bools()
  pool_odds.py                     (modify) one-off mixing, --oneoffs
  export_mod_snapshot.py           (new)
  export_golden.py                 (new)
  check_data.py                    (new) invariants over data/reelbug_data.json
  unreachable_candidates.py        (new) prints spots that may not be fishable, for checking in game
  tests/test_pool_odds.py          (new) pytest
data/
  alt_states.json                  (new) decoded alternate-state conditions
  unreachable_spots.json           (new) hand-kept list of castable spots that can't actually be fished
  reelbug_data.json                (regenerated)
```

---

### Task 1: Spike: BepInEx profile and hello-world plugin

This task gates everything else. If the pack does not load a `netstandard2.1` BepInEx 5 plugin on this build, stop and report back; the spec's Packaging section must be revisited.

**Files:**
- Create: `mod/Directory.Build.props`, `mod/ReelbugFishing.sln`, `mod/ReelbugFishing/ReelbugFishing.csproj`, `mod/ReelbugFishing/Plugin.cs`, `mod/README.md`

**Interfaces:**
- Produces: MSBuild properties `SilksongDir` (default `D:\SteamLibrary\steamapps\common\Hollow Knight Silksong`), `GameManaged` (`$(SilksongDir)\Hollow Knight Silksong_Data\Managed`), `ProfileDir` (the Thunderstore profile root found in Step 1), `BepInExCore` (`$(ProfileDir)\BepInEx\core`); a `Deploy` target that runs after Build and copies `ReelbugFishing*.dll` to `$(ProfileDir)\BepInEx\plugins\ReelbugFishing\`. Plugin GUID `launchspark.reelbugfishing`, name `Reelbug Fishing`, version `0.1.0`.

- [ ] **Step 1: Create the Silksong profile (player-run).** In Thunderstore Mod Manager, select Hollow Knight: Silksong, create a profile named `ReelbugFishing`, install `silksong_modding-BepInExPack_Silksong` 1.0.3, click "Start modded" once and quit at the title screen. Record the profile path (expected under `%APPDATA%\Thunderstore Mod Manager\DataFolder\HollowKnightSilksong\profiles\ReelbugFishing`) in `mod/README.md` and as the `ProfileDir` default.
  Expected: `<profile>\BepInEx\core\BepInEx.dll`, `0Harmony.dll` and `<profile>\BepInEx\LogOutput.log` exist; the log shows `BepInEx 5.4.23.4` and Unity `6000.0.61f1`.

- [ ] **Step 2: Check the game's Newtonsoft version.** Run `powershell -c "[Reflection.AssemblyName]::GetAssemblyName('D:\SteamLibrary\steamapps\common\Hollow Knight Silksong\Hollow Knight Silksong_Data\Managed\Newtonsoft.Json.dll').Version"`.
  Expected: `13.0.0.0`. If it differs, pin the Core package to the matching major and note it in the README.

- [ ] **Step 3: Write the plugin.** `ReelbugFishing.csproj`: `netstandard2.1`, references `BepInEx.dll`, `0Harmony.dll` from `$(BepInExCore)` and `Assembly-CSharp.dll`, `UnityEngine.dll`, `UnityEngine.CoreModule.dll`, `Unity.InputSystem.dll` from `$(GameManaged)`, all `Private=false`. `Plugin : BaseUnityPlugin` with `[BepInPlugin("launchspark.reelbugfishing", "Reelbug Fishing", "0.1.0")]`, logs `Reelbug Fishing loaded` in `Awake`, and applies a Harmony postfix on `InventoryMapManager.ZoomIn(MapZone, bool)` that logs `ZoomIn <mapZone>`.

- [ ] **Step 4: Build and deploy.** Run `dotnet build mod/ReelbugFishing.sln -c Debug`.
  Expected: build succeeds and `ReelbugFishing.dll` is in the profile's `BepInEx\plugins\ReelbugFishing\`.

- [ ] **Step 5: In-game check (player-run).** Start modded, load a save, open the map, zoom into any area.
  Expected in `LogOutput.log`: `Reelbug Fishing loaded` and `ZoomIn <ZONE>`. Also install UnityExplorer for Silksong from Thunderstore in this profile if available (used in Tasks 10 to 13 to inspect the UI hierarchy).

- [ ] **Step 6: Commit**

```bash
git add mod/Directory.Build.props mod/ReelbugFishing.sln mod/ReelbugFishing mod/README.md
git commit -m "Add BepInEx plugin skeleton for the map fishing mode"
```

---

### Task 2: Scan and extract the fields the mod needs

**Files:**
- Modify: `tools/scan_scenes.py`, `tools/extract_reelbug_data.py`
- Create: `tools/check_data.py`
- Regenerate: `data/reelbug_data.json`

**Interfaces:**
- Consumes: existing scan output (`gamecode/scan/sources.json`) and `extract_reelbug_data.py` CLI.
- Produces, in `data/reelbug_data.json`:
  - each source gains `sceneName` (real case, e.g. `Bone_East_14b`), `index` (0-based position among sources of the same scene, in scan order), and `key` = `"<sceneName>#<index>"`.
  - each `persistentItems[]` entry gains `kind`: `"bool"` or `"int"` (from the MonoBehaviour's script class `PersistentBoolItem` / `PersistentIntItem`).
  - each source with a `persistentGroup` gains `oneOff`: `{"group", "chance", "boolId", "boolScene"}`, where `boolId` = the bool item's `ID` or, if empty, the GameObject name, and `boolScene` = its `SceneName` or, if empty, `sceneName` (rule from `PersistentItem.EnsureSaveData`: empty ID → `base.name`, empty SceneName → `GameManager.GetBaseSceneName(scene.name)`).
  - top-level `sceneSizes`: `{"<sceneName>": [width, height]}` from the scene's `tk2dTileMap` `width`/`height` ints (the value the game stores as `HeroDeathSceneSize`).
  - `meta` gains `gameBuild` (`"27374781"`, from `gamecode/VERSION.txt`) and `unityVersion` (`"6000.0.61f1"`).

- [ ] **Step 1: Write `tools/check_data.py`** taking the data path and asserting, printing `OK <n> checks` on success:
  - every castable source has `sceneName`, `key`, and `sceneSizes[sceneName]` with both values > 0;
  - `key` is unique across all sources;
  - exactly 11 sources have `oneOff`, every `oneOff.boolId` is non-empty, and `(boolScene, boolId)` is unique;
  - castable count is 263.

- [ ] **Step 2: Run it to see it fail.** `./gamecode/.venv/Scripts/python -I tools/check_data.py data/reelbug_data.json`
  Expected: AssertionError on the missing `sceneName`.

- [ ] **Step 3: Extend `scan_scenes.py`.** Real scene name: from the bundle's `AssetBundle` object `m_Container` / scene path (`Assets/.../<Name>.unity`); fall back to the file stem. Tilemap size: the MonoBehaviour whose typetree has `width`, `height` and `partitionSizeX`. Persistent item kind: resolve `m_Script` to its `MonoScript.m_ClassName`.

- [ ] **Step 4: Extend `extract_reelbug_data.py`** to emit `sceneName`, `index`, `key`, `oneOff`, `sceneSizes` as specified above.

- [ ] **Step 5: Re-run scan and extract** (commands as in `docs/reelbug-mechanics.md`; scan output goes to `gamecode/scan/`), then the check.
  Expected: `OK ... checks`; source count still 420, castable 263.

- [ ] **Step 6: Confirm nothing else moved.** `git diff --stat data/reelbug_data.json` plus `./gamecode/.venv/Scripts/python -I tools/pool_odds.py data/reelbug_data.json --sims 2000 > NUL` runs; compare its top 10 rows with `gamecode/pool_odds_out.json` (same pools and P(new)).

- [ ] **Step 7: Commit**

```bash
git add tools/scan_scenes.py tools/extract_reelbug_data.py tools/check_data.py data/reelbug_data.json
git commit -m "Record scene names, tilemap sizes and one-off bool ids in the reelbug data"
```

---

### Task 3: Decode the alternate-state water conditions

**Files:**
- Create: `data/alt_states.json`
- Modify: `tools/extract_reelbug_data.py`, `tools/check_data.py`, `docs/reelbug-mechanics.md` (one short section with the findings)

**Interfaces:**
- Produces: `data/alt_states.json`, a list of variant records keyed by source `key`:

```json
[
  {"key": "Bay_Cave_10#0", "set": "bay_cave_10", "label": "Before Plasmidia is defeated",
   "condition": {"kind": "playerDataBool", "field": "<field>", "equals": false}},
  {"key": "Bay_Cave_10#1", "set": "bay_cave_10", "label": "After Plasmidia is defeated",
   "condition": {"kind": "playerDataBool", "field": "<field>", "equals": true}}
]
```

  Condition kinds: `playerDataBool` (`field`, `equals`), `playerDataInt` (`field`, `op` one of `==`,`>=`,`<`, `value`), `sceneBool` (`scene`, `id`, `equals`), `unknown` (no further fields). Each source in `reelbug_data.json` gains `variant` (the record without `key`) or `null`.
  Sets: `bay_cave_10` (Normal and Boss sources), `aqueduct_05` (NoFleaGames source alone), `bone_east_lavachallenge` (second Lava Box alone). A single-member set means "water that only exists sometimes".

- [ ] **Step 1: Add checks** to `check_data.py`: exactly 4 sources carry `variant`; the two `bay_cave_10` variants have opposite conditions or are both `unknown`; every non-`unknown` condition names a field.

- [ ] **Step 2: Run the check to see it fail.** Expected: AssertionError on the variant count.

- [ ] **Step 3: Decode the logic.** Use `tools/find_fsms.py` and `tools/fsm_dump.py` on the three scene bundles to find what activates each inactive object: in `bay_cave_10` the FSM or `PlayerDataTest`/`TestGameObjectActivator` that swaps "Normal"/"Boss"; in `aqueduct_05` the `Caravan_States` FSM state that enables "NoFleaGames"; in `bone_east_lavachallenge` what enables the second Lava Box. Also grep `gamecode/decompiled` for `TestGameObjectActivator`/`DeactivateIfPlayerdataTrue` style components on those objects. Record each condition in `data/alt_states.json`; use `unknown` where it cannot be pinned, with a label describing the situation.

- [ ] **Step 4: Merge in `extract_reelbug_data.py`**, re-run extract and the check.
  Expected: `OK ... checks`.

- [ ] **Step 5: Commit**

```bash
git add data/alt_states.json data/reelbug_data.json tools/extract_reelbug_data.py tools/check_data.py docs/reelbug-mechanics.md
git commit -m "Decode alternate-state water conditions"
```

---

### Task 4: One-off items in the Python reference

**Files:**
- Modify: `tools/pool_odds.py`, `tools/save_reader.py`
- Create: `tools/tests/test_pool_odds.py`

**Interfaces:**
- Produces in `pool_odds.py`:
  - `oneoff_p1(chance: float) -> float` = `math.floor(chance) / 99` (`Random.Range(1, 100)` is an int 1..99, taken when `<= chance`).
  - `spot_first_catch(entries, reelbugs, lure, oneoff_entries, chance, pending, sims, rng) -> dict[str, float]`: for Basic/Lava with `pending` and `oneoff_entries`: `(1 - p1) * main + p1 * roll_distribution(persistent group, same lure filter)`, summing probabilities of equal ids; otherwise the plain `first_catch_distribution`. For Lifeblood the one-off is ignored (it is rolled, not attracted, re-rolled away).
  - `mean_rolls_first_catch(entries, reelbugs, sims, rng) -> float` for the Lifeblood lure: mean `GroupState.rolls` after one `catch()` from a fresh state.
  - CLI `--oneoffs pending|done`; default: from the save when `--save` is given (a spot is pending unless its `(boolScene, boolId)` bool is `true`), else `pending`. Each pool row gains `oneOffSpots: [{"key", "item", "pOneOff", "pending"}]`.
- Produces in `save_reader.py`: `persistent_bools(root: dict) -> dict[tuple[str, str], bool]` from `root["sceneData"]["persistentBools"]["serializedList"]` entries `{SceneName, ID, Value}`.

- [ ] **Step 1: Install pytest in the venv.** `./gamecode/.venv/Scripts/python -m pip install pytest`

- [ ] **Step 2: Write the failing tests** in `tools/tests/test_pool_odds.py` (import `pool_odds` via `sys.path`):

```python
def test_oneoff_p1_uses_floor_over_99():
    assert pool_odds.oneoff_p1(20.0) == 20 / 99
    assert pool_odds.oneoff_p1(20.9) == 20 / 99

def test_spot_first_catch_mixes_pending_oneoff():
    rb = {"A": sp(), "B": sp(), "J": junk(), "Item": item()}
    main = [{"reelbug": "A", "weight": 3}, {"reelbug": "B", "weight": 1}]
    one = [{"reelbug": "Item", "weight": 1}]
    d = pool_odds.spot_first_catch(main, rb, "Basic", one, 20.0, True, 0, random.Random(1))
    p1 = 20 / 99
    assert abs(d["Item"] - p1) < 1e-12
    assert abs(d["A"] - (1 - p1) * 0.75) < 1e-12
    assert abs(sum(d.values()) - 1) < 1e-12

def test_spot_first_catch_done_oneoff_is_plain():
    d = pool_odds.spot_first_catch(main, rb, "Basic", one, 20.0, False, 0, random.Random(1))
    assert "Item" not in d and abs(d["A"] - 0.75) < 1e-12

def test_lifeblood_ignores_oneoff():  # Lifeblood-only species L, junk J
    d = pool_odds.spot_first_catch(lb_main, rb_lb, "Lifeblood", one, 99.0, True, 20000, random.Random(1))
    assert "Item" not in d and abs(sum(d.values()) - 1) < 1e-9

def test_zero_weight_slack_goes_to_last_sorted():
    assert pool_odds.roll_distribution([0.0, 2.0, 1.0]) == [0.0, 3 / 4, 1 / 4]

def test_persistent_bools_reads_serialized_list():
    root = {"sceneData": {"persistentBools": {"serializedList": [
        {"SceneName": "Bone_East_14b", "ID": "Lava Box (1)", "Value": True}]}}}
    assert save_reader.persistent_bools(root) == {("Bone_East_14b", "Lava Box (1)"): True}
```

  (`sp()`, `junk()`, `item()` are small helpers returning reelbug dicts with `requiredLure`, `behaviour`, `isSpecies`.)

- [ ] **Step 3: Run them.** `./gamecode/.venv/Scripts/python -m pytest tools/tests -q`
  Expected: FAIL, `oneoff_p1` not defined (the slack test passes already; it pins existing behaviour).

- [ ] **Step 4: Implement** the functions, the CLI option and the `oneOffSpots` row field as specified.

- [ ] **Step 5: Run tests and the tool.** pytest PASS; `pool_odds.py data/reelbug_data.json --sims 2000 --oneoffs pending` runs and pools with one-off spots list them.

- [ ] **Step 6: Commit**

```bash
git add tools/pool_odds.py tools/save_reader.py tools/tests/test_pool_odds.py
git commit -m "Model one-off persistent groups in pool_odds"
```

---

### Task 5: Snapshot and golden exporters, Core snapshot model, Mono sort port

**Files:**
- Create: `tools/export_mod_snapshot.py`, `tools/export_golden.py`, `mod/ReelbugFishing/Resources/snapshot.json`, `mod/ReelbugFishing.Core.Tests/golden.json`
- Create: `mod/ReelbugFishing.Core/ReelbugFishing.Core.csproj`, `Lure.cs`, `Snapshot.cs`, `IReelbugDataSource.cs`, `Rng.cs`, `MonoIntroSort.cs`
- Create: `mod/ReelbugFishing.Core.Tests/ReelbugFishing.Core.Tests.csproj`, `SnapshotTests.cs`, `MonoIntroSortTests.cs`
- Modify: `mod/ReelbugFishing.sln`

**Interfaces:**
- Snapshot JSON (written by `export_mod_snapshot.py <reelbug_data.json> <out.json>`), castable sources only:

```json
{
  "meta": {"gameBuild": "27374781", "unityVersion": "6000.0.61f1", "dataVersion": 1},
  "reelbugs": {"<id>": {"name": "Engel", "collectible": "Reelbug Angel", "requiredLure": null,
                        "behaviour": "Flop", "isSpecies": true}},
  "groups": {"<group>": [{"reelbug": "<id>", "weight": 1.0}]},
  "spots": [{"key": "Bone_East_14b#0", "scene": "Bone_East_14b", "go": "Lava Box (1)", "kind": "lava",
             "mapZone": "WILDS", "group": "Lava Fields Right", "groupIsZoneFallback": false,
             "anchor": [x, y], "sceneSize": [w, h], "poolWidth": 385.36,
             "oneOff": {"group": "Item Beast Shard", "chance": 20.0, "boolId": "Lava Box (1)", "boolScene": "Bone_East_14b"},
             "variant": null}]
}
```

  `anchor` = `pos + colliderOffset * scale` (component-wise). `group` = `effectiveGroup`. `groups` includes every group referenced by a spot or a one-off. `gameBuild` and `unityVersion` come from `data/reelbug_data.json` `meta` (added in Task 2).
- Golden JSON (written by `export_golden.py <reelbug_data.json> <out.json> --lifeblood-sims 1000000 --seed 1`):

```json
{
  "lifebloodSims": 1000000,
  "groups": {"<group>": {"Basic": {"<id>": p}, "Lava": {"<id>": p}, "Lifeblood": {"<id>": p}}},
  "lifebloodRollsPerCatch": {"<group>": 4.21},
  "oneOffSpots": {"<key>": {"Basic": {"<id>": p}}},
  "sortCases": [{"weights": [1.0, 0.0, 1.0], "lastIndex": 2}]
}
```

  `groups` covers every group in the snapshot for Basic and Lava; Lifeblood only for groups with a Lifeblood-required entry. `oneOffSpots` uses the spot's lure (Basic for water, Lava for lava), pending. `sortCases`: 2000 cases, lengths 2 to 40, weights drawn from `{0, 0.5, 1, 1.4, 2, 5}` (ties are the point), `lastIndex` = original index of the last element after `mono_sort`.
- C# (namespace `ReelbugFishing.Core`):
  - `enum Lure { Basic, Lava, Lifeblood }`; `static class LureNames { static Lure? Parse(string s); }` (`null`/missing → `null`).
  - `class Snapshot { SnapshotMeta Meta; Dictionary<string, ReelbugInfo> Reelbugs; Dictionary<string, List<GroupEntry>> Groups; List<Spot> Spots; static Snapshot Parse(string json); }`
  - `class ReelbugInfo { string Name, Collectible, Behaviour; Lure? RequiredLure; bool IsSpecies; }`, `class GroupEntry { string Reelbug; float Weight; }`
  - `class Spot { string Key, Scene, Go, Kind, MapZone, Group; bool GroupIsZoneFallback; float[] Anchor, SceneSize; float? PoolWidth; OneOff OneOff; Variant Variant; bool IsLava => Kind == "lava"; }`
  - `class OneOff { string Group, BoolId, BoolScene; float Chance; }`, `class Variant { string Set, Label; VariantCondition Condition; }`, `class VariantCondition { string Kind, Field, Op, Scene, Id; bool? EqualsValue; int? Value; }` (JSON `equals` → `EqualsValue`).
  - `interface IReelbugDataSource { SnapshotMeta Meta { get; } IReadOnlyList<Spot> Spots { get; } IReadOnlyDictionary<string, List<GroupEntry>> Groups { get; } IReadOnlyDictionary<string, ReelbugInfo> Reelbugs { get; } }`; `class EmbeddedSnapshotSource : IReelbugDataSource { EmbeddedSnapshotSource(string json); }`.
  - `class Rng { Rng(ulong seed); double NextDouble(); }` SplitMix64, `NextDouble` = top 53 bits / 2^53.
  - `static class MonoIntroSort { static void Sort((float Weight, int Index)[] keys); static int LastSortedIndex(float[] weights); }`, comparing `Weight` only, an exact port of `mono_sort` in `tools/pool_odds.py` (insertion sort at n ≤ 16, the n==2/n==3 special cases, median-of-three partition, heapsort at depth 0, depth limit `2 * FloorLog2PlusOne(n)`).

- [ ] **Step 1: Write both exporters** and run them.
  Run: `./gamecode/.venv/Scripts/python -I tools/export_mod_snapshot.py data/reelbug_data.json mod/ReelbugFishing/Resources/snapshot.json` and `./gamecode/.venv/Scripts/python -I tools/export_golden.py data/reelbug_data.json mod/ReelbugFishing.Core.Tests/golden.json --lifeblood-sims 1000000 --seed 1`
  Expected: snapshot with 263 spots; golden with 2000 sort cases. `export_golden.py` imports `pool_odds` and calls `first_catch_distribution`, `spot_first_catch`, `mean_rolls_first_catch`, `mono_sort`: it must not reimplement them.

- [ ] **Step 2: Create the Core and Tests projects**, add both to the solution. Tests copy `golden.json` and `../ReelbugFishing/Resources/snapshot.json` to the output directory. Add a `TestData` helper with `static Snapshot Snapshot`, `static IReelbugDataSource Source` (an `EmbeddedSnapshotSource` over the same file) and `static JObject Golden`, loaded once.

- [ ] **Step 3: Write the failing tests.**

```csharp
[Fact] public void SnapshotLoads() {
    var s = TestData.Snapshot;
    Assert.Equal(263, s.Spots.Count);
    Assert.All(s.Spots, sp => Assert.True(s.Groups.ContainsKey(sp.Group)));
    Assert.All(s.Spots, sp => Assert.True(sp.SceneSize[0] > 0 && sp.SceneSize[1] > 0));
}
[Fact] public void SpotKeysAreUnique() =>
    Assert.Equal(TestData.Snapshot.Spots.Count, TestData.Snapshot.Spots.Select(s => s.Key).Distinct().Count());
[Fact] public void ElevenOneOffSpots() => Assert.Equal(11, TestData.Snapshot.Spots.Count(s => s.OneOff != null));
[Fact] public void RequiredLureParsesNull() =>
    Assert.Null(TestData.Snapshot.Reelbugs.Values.First(r => r.Name == "Engel").RequiredLure);

[Fact] public void LastSortedIndexMatchesPythonOnAllCases() {
    foreach (var c in TestData.Golden["sortCases"])
        Assert.Equal((int)c["lastIndex"], MonoIntroSort.LastSortedIndex(c["weights"].ToObject<float[]>()));
}
[Fact] public void SortIsAscendingPermutation() { /* 1000 random arrays from Rng(7): output ascending by Weight, same multiset of Index */ }
```

- [ ] **Step 4: Run to see them fail.** `dotnet test mod/ReelbugFishing.Core.Tests` → compile errors for missing types.

- [ ] **Step 5: Implement** the model, `Snapshot.Parse` (Newtonsoft, camelCase JSON), `EmbeddedSnapshotSource`, `Rng`, `MonoIntroSort`.

- [ ] **Step 6: Run tests.** Expected: all PASS.

- [ ] **Step 7: Commit**

```bash
git add tools/export_mod_snapshot.py tools/export_golden.py mod
git commit -m "Add mod snapshot, golden odds and the Core snapshot model with the Mono sort port"
```

---

### Task 6: Odds engine

**Files:**
- Create: `mod/ReelbugFishing.Core/GroupState.cs`, `mod/ReelbugFishing.Core/OddsEngine.cs`, `mod/ReelbugFishing.Core.Tests/OddsEngineTests.cs`

**Interfaces:**
- Consumes: Task 5 types.
- Produces:
  - `static class Roll { static double[] Distribution(float[] effective); }` port of `roll_distribution`: n ≤ 1 → `[1]*n`; `total = Σ(|w| > 0.0001 ? w : 1)` in double; slack to `MonoIntroSort.LastSortedIndex`.
  - `class GroupState { GroupState(IReadOnlyList<GroupEntry> entries, IReadOnlyDictionary<string, ReelbugInfo> reelbugs, Lure lure); int Rolls { get; } float[] Effective(); string Roll(Rng rng); }` with weights as `float` and the not-chosen update `w = (float)(w * 1.4f)`; chosen resets to base.
  - `class OddsEngine`:
    - `OddsEngine(IReelbugDataSource data, int lifebloodSims = 200000, ulong seed = 1)`
    - `IReadOnlyDictionary<string, double> FirstCatch(string group, Lure lure)`: exact for Basic/Lava; for Lifeblood returns the precomputed Monte Carlo result or `null` if not ready.
    - `IReadOnlyDictionary<string, double> SpotOdds(Spot spot, Lure lure, bool oneOffPending)`: `FirstCatch` mixed with the one-off as in `spot_first_catch` (Basic/Lava only; Lifeblood ignores it); `null` when the group is missing or Lifeblood is not ready.
    - `double? OneOffChance(Spot spot)` = `floor(chance) / 99` or `null`.
    - `double? LifebloodRollsPerCatch(string group)`
    - `bool HasLifebloodFish(string group)`
    - `bool NothingBites(string group)`: every entry has behaviour `NoReelbugs`.
    - `void PrecomputeLifeblood()`: runs the Monte Carlo for every Lifeblood group (safe to call on a worker thread; results published atomically per group). Each simulation: fresh `GroupState`, roll until the result is `NoReelbugs` (→ outcome `null`, dropped and renormalised exactly as Python counts it) or Lifeblood-required, max 500 rolls.
    - Results are cached; the class is thread-safe for readers.

- [ ] **Step 1: Write the failing tests.**

```csharp
[Fact] public void BasicAndLavaMatchGoldenExactly() {
    var e = new OddsEngine(TestData.Source);
    foreach (var g in Golden groups) foreach (lure in Basic, Lava)
        foreach (id, p) Assert.Equal(p, e.FirstCatch(g, lure)[id] (missing → 0), 9);
}
[Fact] public void LifebloodWithinHalfPoint() {
    var e = new OddsEngine(TestData.Source); e.PrecomputeLifeblood();
    // every id in golden Lifeblood tables: |c# - py| <= 0.005
}
[Fact] public void LifebloodRollsPerCatchWithinTenth() { /* |c# - golden| <= 0.1 */ }
[Fact] public void OneOffSpotsMatchGolden() { /* SpotOdds(spot, spot lure, true) vs oneOffSpots, 1e-9 */ }
[Fact] public void OneOffDoneIsPlainGroup() { /* SpotOdds(spot, lure, false) == FirstCatch(group, lure) */ }
[Fact] public void LavaFieldsRightChaskIsZero() {
    var d = new OddsEngine(TestData.Source).FirstCatch("Lava Fields Right", Lure.Lava);
    Assert.Equal(0.0, d.GetValueOrDefault(ChaskId));         // id looked up by Name == "Chask"
    Assert.Equal(0.385, d[ShardfinId], 3);
}
[Fact] public void BayKelpEastBasicLaomaGetsSlack() =>
    Assert.Equal(0.469, new OddsEngine(TestData.Source).FirstCatch("Bay Kelp East", Lure.Basic)[LaomaId], 3);
[Fact] public void SingleEntryGroupIsCertain() { /* a synthetic 1-entry group with weight 0 → that entry 1.0 */ }
[Fact] public void EveryTableSumsToOne() { /* all groups × Basic/Lava, and SpotOdds for one-off spots: |Σ - 1| < 1e-9 */ }
[Fact] public void LifebloodNotReadyReturnsNull() =>
    Assert.Null(new OddsEngine(TestData.Source).FirstCatch(AnyLifebloodGroup, Lure.Lifeblood));
[Fact] public void NoReelbugsGroupsNothingBites() { /* the group used by belltown_room_spare / mosstown_02c spots */ }
```

  Look up group names and ids from the snapshot by `Name`; use the exact group names in `data/reelbug_data.json` (check "Bay Kelp East" spelling there; the mechanics doc quotes Laoma 46.9% and Shardfin 38.5%).

- [ ] **Step 2: Run to see them fail.** `dotnet test mod/ReelbugFishing.Core.Tests --filter OddsEngineTests` → compile errors.

- [ ] **Step 3: Implement** `Roll`, `GroupState`, `OddsEngine`.

- [ ] **Step 4: Run tests.** Expected: PASS. If `LifebloodWithinHalfPoint` fails, raise the default `lifebloodSims` (not the tolerance) and note the timing; `PrecomputeLifeblood` should finish under ~3 s on this machine (log it in the test output).

- [ ] **Step 5: Commit**

```bash
git add mod/ReelbugFishing.Core mod/ReelbugFishing.Core.Tests
git commit -m "Port the fresh-odds engine to C# with golden tests"
```

---

### Task 7: Catch status: P(new), dull rule and lure badge

**Files:**
- Create: `mod/ReelbugFishing.Core/CatchStatus.cs`, `mod/ReelbugFishing.Core.Tests/CatchStatusTests.cs`

**Interfaces:**
- Produces:
  - `class PlayerProgress { PlayerProgress(ISet<string> caughtCollectibles, ISet<Lure> ownedLures, Func<Spot, bool> oneOffPending); }` (`Basic` is always added to owned lures by the constructor.)
  - `static IReadOnlyList<Lure> CatchStatus.ApplicableLures(Spot spot, OddsEngine e)`: lava → `[Lava]`; water → `[Basic]`, plus `Lifeblood` when `e.HasLifebloodFish(spot.Group)`.
  - `class SpotStatus { double PNew; bool Dull; Lure? BadgeLure; bool NothingBites; bool Pending; }` (`Pending` = some owned applicable lure's odds are still `null`).
  - `static SpotStatus CatchStatus.Evaluate(Spot spot, OddsEngine e, PlayerProgress p)`:
    - `PNew` = max over owned applicable lures of Σ `SpotOdds` over species whose `Collectible` is not caught.
    - `Dull` = `NothingBites` or `PNew == 0` (no owned applicable lure gives an uncaught species with p > 0).
    - `BadgeLure` = when `Dull`, the first unowned applicable lure (order Lava, Lifeblood) under which some uncaught species has p > 0; else `null`.

- [ ] **Step 1: Write the failing tests** with a synthetic `EmbeddedSnapshotSource` built from a small JSON string (two species A, B; Lifeblood species L; junk J; one water spot with group `[A 3, B 1, J 1, L 1(Lifeblood)]`; one lava spot):

```csharp
[Fact] public void PNewIsShareOfUncaughtSpecies()      // nothing caught, Basic only → odds(A) + odds(B); L is filtered to 0 and its slack lands on A
[Fact] public void CaughtSpeciesDropOut()              // A caught → PNew == odds of B
[Fact] public void DullWhenAllOwnedLureSpeciesCaught() // A,B caught, Lifeblood not owned → Dull, BadgeLure == Lifeblood
[Fact] public void LifebloodCountsWhenOwned()          // A,B caught, Lifeblood owned + precomputed → !Dull, PNew == 1 (L is the only Lifeblood catch)
[Fact] public void LavaSpotWithoutLavaLureIsDullWithBadge()
[Fact] public void ZeroWeightSpeciesDoesNotKeepMarkerLit() // spot whose only uncaught species has weight 0 under its lure → Dull
[Fact] public void NothingBitesIsDull()
```

  Write the expected values in the test as computed from `Roll.Distribution` of the stated weights, not by hand-copying the engine.

- [ ] **Step 2: Run to see them fail.** `dotnet test --filter CatchStatusTests` → compile errors.

- [ ] **Step 3: Implement.**

- [ ] **Step 4: Run tests.** Expected: PASS.

- [ ] **Step 5: Commit**

```bash
git add mod/ReelbugFishing.Core/CatchStatus.cs mod/ReelbugFishing.Core.Tests/CatchStatusTests.cs
git commit -m "Add P(new), dull rule and lure badge"
```

---

### Task 8: Panel model, S-cycle decision, stale check

**Files:**
- Create: `mod/ReelbugFishing.Core/PanelModel.cs`, `SuperCycle.cs`, `StaleCheck.cs`
- Test: `mod/ReelbugFishing.Core.Tests/PanelModelTests.cs`, `SuperCycleTests.cs`, `StaleCheckTests.cs`

**Interfaces:**
- Produces:
  - `enum RowKind { Species, Junk, OneOff }`; `class PanelRow { RowKind Kind; string ReelbugId; string Name; double Probability; bool Caught; }`
  - `class PanelSection { Lure Lure; bool LureOwned; string ConditionLabel; IReadOnlyList<PanelRow> Rows; double? RollsPerCatch; bool Calculating; }`
  - `class PanelModel { string Title; double PNew; string StockLine; IReadOnlyList<PanelSection> Sections; IReadOnlyList<string> Footer; bool NothingBites; bool NoData; }`
  - `static PanelModel PanelModel.Build(IReadOnlyList<Spot> spots, OddsEngine e, PlayerProgress p, string staleWarning)`; `spots` has one element, or the two members of a variant set whose live state is unknown (each becomes its own sections with `ConditionLabel` = `Variant.Label`).
  - Rules:
    - Sections: water → Basic, then Lifeblood if the group has Lifeblood fish; lava → Lava. `LureOwned` from progress. Lifeblood section: `RollsPerCatch` from the engine; `Calculating` when its odds are `null`.
    - Rows: uncaught species by probability descending; then caught species by probability descending (`Caught = true`); then one `Junk` row summing every non-species outcome that is not the one-off group's item; then the `OneOff` row when pending (Basic/Lava only). Rows with probability 0 are omitted. Σ rows = 1 within 1e-9.
    - `StockLine`: `poolWidth` clamped to [5, 100]; `> 30` → `"never depletes"`; else `"about N bites per bench rest"`, N = `Math.Round(Math.Max(w * 0.675 - 1, 0))`; `null` poolWidth → `null`.
    - Footer, in order: `"No Lifeblood-attracted fish here"` for water without Lifeblood fish; `"Lifeblood Lure ignores the one-time item"` when a Lifeblood section exists and the spot has a pending one-off; `"≈N rolls per catch (0.5 s each + wait)"` with N to 1 decimal when `RollsPerCatch` is set; `staleWarning` when non-null.
    - `NothingBites` → no sections, `Footer = ["Nothing bites here"]`. Missing group → `NoData = true`, no sections, no exception.
    - `Title` = `"<MapZone title-cased> - <Group>"` (the plugin may replace the zone part with a localised name).
  - `enum SuperAction { RunOriginal, EnterFishing, ExitFishing }`; `static SuperAction SuperCycle.Decide(int persistedState, bool fishingActive, bool addToCycle)`: fishing active → `ExitFishing`; `persistedState == 2` (None) and `addToCycle` → `EnterFishing`; else `RunOriginal`.
  - `static IReadOnlyList<string> StaleCheck.Compare(IReadOnlyList<GroupEntry> snapshot, IReadOnlyList<(string Reelbug, float Weight)> live)`: empty when equal (same count, same reelbug at each index, weights equal within 1e-6); otherwise one human-readable difference per mismatch. `static bool StaleCheck.VersionDiffers(SnapshotMeta meta, string unityVersion, string gameBuild)` (`gameBuild` null → compare Unity version only).

- [ ] **Step 1: Write the failing tests.**

```csharp
// SuperCycleTests
[Theory]
[InlineData(0, false, true, SuperAction.RunOriginal)]
[InlineData(1, false, true, SuperAction.RunOriginal)]
[InlineData(2, false, true, SuperAction.EnterFishing)]
[InlineData(2, false, false, SuperAction.RunOriginal)]
[InlineData(2, true, true, SuperAction.ExitFishing)]
[InlineData(0, true, false, SuperAction.ExitFishing)]
public void Decide(int state, bool active, bool cycle, SuperAction expected) => ...

// PanelModelTests (real snapshot + synthetic progress)
[Fact] public void RowsSumToOneForEverySpotAndLure()
[Fact] public void UncaughtFirstThenCaughtThenJunkThenOneOff()
[Fact] public void PendingOneOffRowEqualsOneOffChance()      // row prob == OneOffChance(spot)
[Fact] public void LargePoolNeverDepletes()                   // poolWidth 385 → "never depletes"
[Fact] public void SmallPoolStock()                           // synthetic poolWidth 10 → "about 6 bites per bench rest"
[Fact] public void NothingBitesPanel()                        // Footer == ["Nothing bites here"]
[Fact] public void MissingGroupGivesNoDataPanel()
[Fact] public void LifebloodNotReadyShowsCalculating()
[Fact] public void UnknownVariantPairGivesLabelledSections()  // two spots in → sections carry both labels
[Fact] public void StaleWarningIsLastFooterLine()

// StaleCheckTests
[Fact] public void EqualGroupsHaveNoDifferences()
[Fact] public void ChangedWeightIsReported()
[Fact] public void ReorderedOrRenamedEntryIsReported()
[Fact] public void VersionDiffersOnUnityVersion()
```

- [ ] **Step 2: Run to see them fail.** Expected: compile errors.

- [ ] **Step 3: Implement.**

- [ ] **Step 4: Run all Core tests.** `dotnet test mod/ReelbugFishing.Core.Tests` → all PASS.

- [ ] **Step 5: Commit**

```bash
git add mod/ReelbugFishing.Core mod/ReelbugFishing.Core.Tests
git commit -m "Add panel model, S-cycle decision and stale-data comparison"
```

---

### Task 8b: Panel model without display text

Added after Task 8 was built, for the "no new player-facing text" rule. Task 8's `PanelModel` returns English sentences: the title, stock line, footer lines, "Junk" and the condition labels. This task makes it return data the plugin draws as game strings, sprites and numbers.

**Files:**
- Modify: `mod/ReelbugFishing.Core/PanelModel.cs`, `mod/ReelbugFishing.Core.Tests/PanelModelTests.cs`

**Interfaces:**
- Remove: `PanelModel.Title`, `StockLine`, `Footer`, `NothingBitesText`, `NoLifebloodText`, `LifebloodOneOffText`, `FormatStock`, `TitleCase`; `PanelSection.ConditionLabel`; `PanelRow.Name`.
- `PanelModel` gains:
  - `string MapZone` (the plugin looks up the localised area name);
  - `string Group` (for the log only, never displayed);
  - `bool NeverDepletes` and `int? BitesPerRest`, from `static (bool Never, int? Bites) PanelModel.Stock(float? poolWidth)` with the same rule as the old `FormatStock` (`null` poolWidth → `(false, null)`);
  - `bool Stale` (`Build` takes `bool stale` in place of `string staleWarning`).
  - It keeps `PNew`, `Sections`, `NothingBites` and `NoData`.
- `PanelSection` gains `bool ConditionUnknown`: true for the sections of a variant pair whose live state is unknown, drawn with a `?` sprite. Attached variants (the Plasmidia section) set it false, because the plugin passes them only while live.
- `PanelRow`: `ReelbugId` is the only name source; the plugin maps it to `Collectible` and the game's display name and icon. A `Junk` row gets `IReadOnlyList<string> ReelbugIds`, its outcomes ordered by probability descending, so the plugin can pick an icon.
- Dropped outright, with no flag: the "no Lifeblood fish" footer (the missing Lifeblood section says it) and the "Lifeblood ignores the one-off" footer (the one-off row only appears under Basic/Lava). `RollsPerCatch` stays on the section; the plugin draws it as `×N.N`.

- [ ] **Step 1: Rewrite the string assertions as field assertions**, and add one test:
  - `LargePoolNeverDepletes` → `NeverDepletes`; `SmallPoolStock` → `BitesPerRest == 6`, `null`, `2`;
  - `NothingBitesPanel` → `NothingBites` and no sections;
  - `LifebloodSectionHasRollsPerCatchAndFooter` → `RollsPerCatch` set only;
  - the two dropped-footer tests become `NoLifebloodFishMeansNoLifebloodSection` and `LifebloodSectionHasNoOneOffRow`;
  - `UnknownVariantPairGivesLabelledSections` → every section `ConditionUnknown`; the attached-variant test → `ConditionUnknown == false`;
  - `StaleWarningIsLastFooterLine` → `Stale`;
  - `TitleUsesZoneAndGroup` → `MapZone` and `Group`;
  - new `ModelHasNoDisplayText`: by reflection, the public string fields and properties of `PanelModel`, `PanelSection` and `PanelRow` are exactly `MapZone`, `Group` and `ReelbugId`, and `PanelModel` declares no public string constants.

- [ ] **Step 2: Run to see them fail.** `dotnet test mod/ReelbugFishing.Core.Tests --filter PanelModelTests` → compile errors.

- [ ] **Step 3: Implement.** The odds, row order and sums stay as they are. `RowsSumToOneForEverySpotAndLure` and the order tests must pass unchanged apart from `Name`.

- [ ] **Step 4: Run all Core tests.** `dotnet test mod/ReelbugFishing.Core.Tests` → all PASS. Also update Task 9's `StaleDataMonitor` if it has been built (`Warning` becomes `bool Stale`; the log line is unchanged).

- [ ] **Step 5: Commit**

```bash
git add mod/ReelbugFishing.Core mod/ReelbugFishing.Core.Tests mod/ReelbugFishing/Game/StaleDataMonitor.cs
git commit -m "Return data instead of display text from the panel model"
```

---

### Task 9: Plugin wiring: data, game-state readers, stale monitor

**Files:**
- Create: `mod/ReelbugFishing/PluginConfig.cs`, `Game/GameStateReader.cs`, `Game/MapGeometry.cs`, `Game/StaleDataMonitor.cs`
- Modify: `mod/ReelbugFishing/Plugin.cs`, `mod/ReelbugFishing/ReelbugFishing.csproj` (embed `Resources/snapshot.json`, reference `ReelbugFishing.Core`, deploy both DLLs)

**Interfaces:**
- Consumes: Core `EmbeddedSnapshotSource`, `OddsEngine`, `PlayerProgress`, `StaleCheck`.
- Produces:
  - `PluginConfig`: `ConfigEntry<UnityEngine.InputSystem.Key> ToggleKey` (default `Key.F`), `ConfigEntry<bool> AddToSuperCycle` (true), `ConfigEntry<bool> Enabled` (true), section `General`.
  - `Plugin.Instance`, `Plugin.Data` (`IReelbugDataSource`), `Plugin.Odds` (`OddsEngine`), `Plugin.Log`. In `Awake`: read the embedded snapshot, construct the engine, start `Task.Run(Odds.PrecomputeLifeblood)`, apply Harmony patches. If `Enabled` is false, do nothing after logging.
  - `static class GameStateReader`:
    - `static PlayerProgress ReadProgress()` → `null` when `PlayerData.instance` or `SceneData.instance` is null, when `GameManager.UnsafeInstance` is null or `IsInSceneTransition`, when its `GameState` is neither playing nor paused, or when `PlayerData.Collectables` or `ReelbugsDeposited` is null. Caught = `PlayerData.instance.ReelbugsDeposited.GetData(collectible).IsDeposited` or `PlayerData.instance.Collectables.GetData(collectible).Amount > 0` (match `tools/save_reader.py`); owned = Basic, plus Lava if `PlayerData.instance.hasLavaLure`, plus Lifeblood if `PlayerData.instance.HasLocketLure`. `oneOffPending(spot)` = not (`SceneData.instance.PersistentBools.TryGetValue(boolScene, boolId, out d) && d.Value`).
    - `static bool? IsVariantLive(Spot spot)`: evaluates `VariantCondition` (`playerDataBool`/`playerDataInt` through `PlayerData.instance.GetBool/GetInt(field)`, `sceneBool` through `SceneData.instance.PersistentBools`); `unknown` → `null`; no variant → `true`.
  - `static class MapGeometry`:
    - `static bool TryGetMapPosition(GameMap map, Spot spot, out Vector2 local)`: `GameMap.GetSceneInfo(string sceneName, MapZone mapZone, out GameMapScene, out GameObject, out Vector2)` then `GameMap.GetMapPosition(Vector2 positionInScene, GameMapScene, GameObject, Vector2 scenePos, Vector2 sceneSize)`, both private, via cached `AccessTools.Method` delegates; `positionInScene` = `spot.Anchor`, `sceneSize` = `spot.SceneSize`, `mapZone` parsed from `spot.MapZone`. Returns false when the result is `(-1000, -1000)` or the scene object is null.
    - `static bool IsSceneMapped(GameMap map, string sceneName)`: the `GameMapScene` with that name (case-insensitive, cached per map instance) has `IsMapped`; if none is found, fall back to `PlayerData.instance` map-zone unlock for `spot.MapZone` (`GameMap` `unlockedMapZones` or the zone's `PlayerData` "has map" bool, whichever the decompiled `GameMap` uses).
  - `StaleDataMonitor`: `static bool Stale` (Task 8b; built first as `static string Warning`, null or `StaleCheck.Warning`, which Task 8b turns into the flag); `static void Check()` runs on map open: `Resources.FindObjectsOfTypeAll<ReelbugGroup>()`, read each one's private `reelbugGroup` array (`Reelbug` and the probability field of `Probability.ProbabilityBase<Reelbug>`, via `AccessTools`), compare with `StaleCheck.Compare` for groups present in the snapshot; also `StaleCheck.VersionDiffers(meta, Application.unityVersion, null)`. Log each difference once at Warning level.

- [ ] **Step 1: Implement** the files above and a temporary diagnostic: on `InventoryMapManager.ZoomIn` postfix, log `progress: <caught>/60 caught, lures <list>`, the number of spots with `TryGetMapPosition` true and `IsSceneMapped` true, `IsVariantLive` for the 4 variant spots, and `StaleDataMonitor.Warning`.

- [ ] **Step 2: Build.** `dotnet build mod/ReelbugFishing.sln` → succeeds, both DLLs deployed.

- [ ] **Step 3: In-game check (player-run).** Load the main save, open the map, zoom into Bay.
  Expected log: `37/60 caught, lures Basic,Lava,Lifeblood` (or the current numbers), a positive mapped-spot count, variant results that match the save (Plasmidia state), and no stale warning. Exceptions: none.

- [ ] **Step 4: Commit**

```bash
git add mod/ReelbugFishing
git commit -m "Read player progress, map positions and stale data in the plugin"
```

---

### Task 10: Fishing mode state, F toggle and the S cycle

**Files:**
- Create: `mod/ReelbugFishing/Fishing/FishingMode.cs`, `mod/ReelbugFishing/Fishing/MapPatches.cs`
- Modify: `mod/ReelbugFishing/Plugin.cs` (remove the Task 9 diagnostic, add the `FishingMode` component)

**Interfaces:**
- Consumes: `SuperCycle.Decide`, `GameStateReader.ReadProgress`, `PluginConfig`.
- Produces, in `MapPatches`, the S key prompt: a postfix on `InventoryMapManager.UpdateKeyPromptState`. When the next press would enter fishing mode (`SuperCycle.Decide` gives `EnterFishing`), it hides `keyText` and shows the water marker sprite in its place, with no new word. Otherwise it restores `keyText`, which keeps the game's own localised label. In fishing mode the next state is PinsAndKey, so the game's `keyShowText` is already right.
- Produces: `class FishingMode : MonoBehaviour` (one instance, attached to the plugin object):
  - `static FishingMode Instance`; `bool Active`; `PlayerProgress Progress` (refreshed on enter); `event Action Entered, Exited`.
  - `bool TryEnter()`: only when the map is zoomed (`InventoryMapManager` private `isZoomed` true, `zoomRoutine` null), the marker-placement menu is closed, and `ReadProgress()` is non-null. Hides pins by calling the private `MapPin.ApplyState(PinVisibilityStates.None)` on every pin in the private static `MapPin._activePins`, without touching the persisted value.
  - `void Exit()`: re-applies `MapPin.CurrentState` to every active pin.
  - `Update`: when `Enabled`, the inventory map pane is the active pane, and not transitioning: `Keyboard.current[ToggleKey].wasPressedThisFrame` toggles; while `Active`, `InputHandler.Instance.inputActions.MenuCancel.WasPressed` calls `Exit()`. The inventory's own cancel handling (an FSM, not `MapMarkerMenu`; find it with UnityExplorer and `gamecode/decompiled`) is suppressed for that frame so the inventory stays open and the map stays zoomed; name the patched method in `MapPatches.cs`.
- Harmony patches in `MapPatches`:
  - Prefix `InventoryMapManager.SuperButtonSelected`: when zoomed, switch on `SuperCycle.Decide((int)MapPin.CurrentState, FishingMode.Instance.Active, AddToSuperCycle.Value)`: `EnterFishing` → `TryEnter()`, return true, skip original; `ExitFishing` → `Exit()`, then `MapPin.CycleState()` only when the persisted state is None (so Fishing → PinsAndKey), call `UpdateKeyPromptState(true)`, skip original; `RunOriginal` → run original.
  - Exit fishing mode on: zoom out (postfix on the method that clears `isZoomed`), pane change and inventory close (postfixes on the inventory pane-change/close methods found in `InventoryPaneList` / `InventoryPaneStandalone`), and `GameMap.SetIsZoomed(false)`.
  - Prefix `MapMarkerMenu.Open`: return false (skip) while `FishingMode.Instance.Active`.
  - While `Active`, block the map's own pan/selection input that would conflict with the fishing cursor (prefix returning false on `InventoryMapManager.MoveSelection` / `MoveSelectionPage`).

- [ ] **Step 1: Implement** `FishingMode` and `MapPatches`. Use UnityExplorer and `gamecode/decompiled` to pick the exact zoom-out, pane-change and close methods; list the chosen methods in a comment at the top of `MapPatches.cs`.

- [ ] **Step 2: Build.** Succeeds.

- [ ] **Step 3: In-game checklist (player-run).** Log `Fishing mode on` / `off` on enter and exit.
  - F in the zoomed map enters; F again leaves and the previous pin state is back.
  - S cycle: PinsAndKey → Pins → None → Fishing → PinsAndKey; quitting to menu while in Fishing and reopening the map shows a game state (check `MapPinVisibilityState` never reads 3 by logging it on exit).
  - With `AddToSuperCycle = false`, S cycles the three game states only.
  - The S prompt shows the water marker sprite, not a word, when the next press enters fishing mode, and the game's own labels at every other step.
  - Back leaves fishing mode without closing the inventory or zooming out.
  - Zooming out, switching pane, closing the inventory each end fishing mode.
  - F does nothing on the zoomed-out map, during the zoom animation, and while the marker menu is open.
  - Marker placement and removal still work with fishing mode off.
  - Opening the map during a scene transition logs one "player state not ready" line and does not enter (Review Focus 4).

- [ ] **Step 4: Commit**

```bash
git add mod/ReelbugFishing
git commit -m "Add fishing mode with the F toggle and the S-cycle step"
```

---

### Task 10b: Unreachable spot list

Status (2026-12-15): implementation and validation complete in the working tree. The seven
generic-Lava entries remain `suspected`, pending player checks. Python: 28 tests passed;
Core: 71 tests passed; data: 1249 checks, 263 castable / 263 reachable; solution build passed.
Extraction and checking share `tools/unreachable_spots.py` so stale scene/object identities are
rejected before flags are applied. Task 11 (markers) is next. This build has not been deployed.

The game code says 263 spots can be cast into, but some cannot actually be fished: a lava volume with no visible surface, water you cannot stand beside, or water that only exists during a fight. A marker there wastes a trip, and later the species lookup and routing work must never send anyone to one. This task adds a hand-kept exclusion list. Everything stays in the data with a flag (counts stay 263), so nothing downstream has to re-derive the list.

Evidence so far (not yet confirmed in game):
- **The 7 lava spots that roll the generic `Lava` group**: `Bone_East_LavaChallenge#0`, `#1`, `Dock_03d#0`, `Dock_05#0`, `Dock_08#0`, `Dock_09#0`, `Weave_08#0`. These are exactly the 6 lava rooms that SilkFishing (another reelbug mod) dropped in its 1.2.3 patch as "obstructed or encounter-specific". Prime candidates.
- **Water rooms SilkFishing does not list**: `Aqueduct_05_Festival`, `Bay_Pirate_Intro`, `Hang_01`, `Room_Caravan_Spa`, `Song_07`, `Song_10`, `Under_07b`. These are leads only; they may just be gaps in that mod. `Under_07b`'s three fountain surfaces are also under 0.6 units tall.
- `Belltown_Room_Spare` and `Mosstown_02c` are "No Reelbugs" spots and get no marker (a marker means fish); they are not unreachable entries unless the water also can't be reached.

**Files:**
- Create: `data/unreachable_spots.json`, `tools/unreachable_candidates.py`
- Modify: `tools/extract_reelbug_data.py`, `tools/check_data.py`, `tools/pool_odds.py`, `tools/tests/test_pool_odds.py`, `tools/export_mod_snapshot.py`, `mod/ReelbugFishing.Core/Snapshot.cs`, `mod/ReelbugFishing.Core/PanelModel.cs`, `mod/ReelbugFishing/PluginConfig.cs`, `mod/ReelbugFishing.Core.Tests/SnapshotTests.cs`, `mod/ReelbugFishing.Core.Tests/PanelModelTests.cs`
- Regenerate: `data/reelbug_data.json`, `mod/ReelbugFishing/Resources/snapshot.json` (`golden.json` is per group and does not change)

**Interfaces:**
- `data/unreachable_spots.json` (hand-written, committed):

```json
[
  {"key": "Dock_05#0", "scene": "Dock_05", "go": "Lava Box", "reason": "hidden",
   "note": "Lava volume under the floor with no visible surface",
   "status": "confirmed", "evidence": "in game, 2026-12-16"}
]
```

  - `reason`: `obstructed` (a surface exists but there is nowhere to stand and cast into it), `hidden` (a volume with no visible surface), `encounter` (exists only during a fight or event and can't be fished then), `other`.
  - `status`: `confirmed` excludes the spot. `suspected` keeps it and only lists it for checking. Only the player confirms an entry.
- `extract_reelbug_data.py`: each source gains `unreachable`: `{"reason", "note"}` for a confirmed entry, else `null`.
- `check_data.py` asserts, for every entry:
  - its `key` exists, and that source's `sceneName` and `go` equal the entry's `scene` and `go` (Review Focus 6);
  - the source is castable;
  - `reason` and `status` are in their sets;
  - no key appears twice;
  - as before, 263 castable spots. It also prints the reachable count.
- `pool_odds.py`: sources with `unreachable` are skipped when building pools, so a pool with no reachable source for a lure's body is not ranked. `--include-unreachable` restores the old behaviour.
- Snapshot: each spot gains `"unreachable": {"reason", "note"}` or `null`, and the snapshot still holds 263 spots. Core: `class Unreachable { string Reason, Note; }`, `Spot.Unreachable`, `bool Spot.IsReachable => Unreachable == null`.
- `PanelModel` gains `Unreachable Unreachable`: the first unreachable spot's entry, else `null`. Sections are still built. The plugin shows its English note (or reason) only because the spot is visible only with `ShowUnreachableSpots` on, which is a developer view; it is the one untranslated text allowed in the panel.
- `PluginConfig.ShowUnreachableSpots` (`bool`, default `false`, section `General`). Task 11 reads it.

- [ ] **Step 1: Write `tools/unreachable_candidates.py <reelbug_data.json>`.** It prints one row per castable spot that matches a rule, showing key, scene, go, kind, zone, group and the rules it matched:
  - a lava spot whose effective group is `Lava`;
  - inactive in the scene with no `variant`;
  - a scene name matching `boss|arena|challenge|intro|festival|spa` (case-insensitive);
  - collider height under 0.6 units.
  The script finds candidates only and never writes the list. It does not embed SilkFishing's data; the water leads above are checked by hand.
  Expected: the 7 generic-`Lava` spots, the `Under_07b` fountains and the intro, festival and spa scenes appear.

- [ ] **Step 2: Write the failing checks and tests.**
  - `check_data.py`: the checks above, plus a temporary fixture entry with a wrong `go`, to see the drift check fire. Remove the fixture after.
  - `test_pool_odds.py`: `test_unreachable_source_is_not_pooled`, a synthetic data dict where a group's only source is unreachable, so it is absent from the rows. `--include-unreachable` brings it back.
  - `SnapshotTests.UnreachableSpotsCarryReason`: every spot with `Unreachable` has a non-empty `Reason`, and the snapshot still has 263 spots.
  - `PanelModelTests.UnreachableSpotSetsUnreachable`. Extend `ModelHasNoDisplayText` (Task 8b) to allow the `Unreachable` object, which holds developer text.

- [ ] **Step 3: Run them to see them fail.** pytest, `check_data.py`, `dotnet test --filter "UnreachableSpotsCarryReason|UnreachableSpotSetsUnreachable"`.

- [ ] **Step 4: Fill the list (player-run).** Go through the Step 1 candidates in game, or by inspecting the scene with UnityExplorer. Record each as `confirmed` with a reason, note and evidence; anything unclear stays `suspected`. If the player can't check yet, commit the 7 generic-`Lava` spots as `suspected` and let Task 11's in-game check settle them: the markers make that easy.

- [ ] **Step 5: Implement** the extract, check, `pool_odds`, export, Core, panel and config changes. Re-run extract, `check_data.py`, `export_mod_snapshot.py`, pytest and `dotnet test`.
  Expected: all PASS. `check_data.py` prints `263 castable, <n> reachable`.

- [ ] **Step 6: Commit**

```bash
git add data/unreachable_spots.json data/reelbug_data.json tools mod
git commit -m "Add the unreachable spot list"
```

---

### Task 11: Fishing markers

**Files:**
- Create: `mod/ReelbugFishing/Fishing/MarkerLayer.cs`, `mod/ReelbugFishing/Game/GameUi.cs`

**Interfaces:**
- Consumes: `MapGeometry`, `GameStateReader.IsVariantLive`, `CatchStatus.Evaluate`, `FishingMode.Entered/Exited`.
- Produces:
  - `static class GameUi`: cached lookups of game sprites and fonts by name (`Sprite FindSprite(string name)`, `TMP_FontAsset FindFont(string name)`), via `Resources.FindObjectsOfTypeAll`, names chosen with UnityExplorer and listed as constants at the top of the file.
  - `class MarkerLayer : MonoBehaviour` created under the `GameMap` transform on `Entered`, destroyed on `Exited`:
    - `IReadOnlyList<FishingMarker> Markers`; `class FishingMarker { GameObject Go; IReadOnlyList<Spot> Spots; SpotStatus Status; Vector2 LocalPos; }`.
    - One marker per spot, except that the members of a variant set render as one marker: live member if `IsVariantLive` gives one `true`; both members (labelled sections) if all `null`; none if all `false`. Single-member sets: shown when live is `true` or `null`.
    - Overlapping spots: spots of the same scene and group whose map positions are within one marker radius merge into one marker (their odds are identical; the merged marker keeps all spot keys).
    - Hidden unless `MapGeometry.IsSceneMapped` and `TryGetMapPosition` succeed.
    - Unreachable spots (`!spot.IsReachable`, Task 10b) get no marker unless `ShowUnreachableSpots` is on. When it is, they get a dull, untinted marker and never merge with reachable spots.
    - Look: a water icon and a lava icon (cloned from game map-marker sprites, distinct shape or colour); tint = `Color.Lerp(neutral, bright, Mathf.Sqrt(PNew))`; `Dull` → desaturated at 0.45 alpha; a small lure icon badge when `BadgeLure` is set; `Pending` (Lifeblood still calculating) → tint from the owned lures already ready.
    - Each marker has a `CircleCollider2D` trigger (radius matching the icon) on the same layer `MapMarkerMenu`'s cursor uses, for the lock-on in Task 12.
    - The map is not drawn by the HUD camera. A `Map Camera` (a sibling of `GameMap` under its parent) renders it into a render texture, and the HUD camera shows that texture on `Game Map Quads/Game Map Quad`. Markers under `GameMap` must therefore be on a layer in the `Map Camera`'s culling mask, or they render nowhere.

- [ ] **Step 1: Implement.**

- [ ] **Step 2: Build.** Succeeds.

- [ ] **Step 3: In-game checklist (player-run).**
  - Markers sit on water in Bay, Shellwood, Greymoor, the Peak and a lava area (Wilds); screenshot each and save them under `docs/screenshots/` (not committed if the player prefers).
  - No markers over unmapped areas.
  - A pool the save has fully caught with owned lures is dull (pick one from `pool_odds.py` output with P(new) 0); Blue Island / Bay Kelp Lifeblood spots are bright.
  - `bay_cave_10` shows one marker; `aqueduct_05` and the lava challenge marker appear only when their water exists in this save.
  - Belltown spare room and Mosstown 02c show no marker (nothing bites there).
  - No marker at a `confirmed` unreachable spot. For each `suspected` entry, and for any marker on water you can't stand beside and cast into, update `data/unreachable_spots.json` (Task 10b format), re-run extract, `check_data.py` and `export_mod_snapshot.py`, and rebuild.
  - **Rooms with no outline sprite** (`Bay_Raft`, `Bone_East_LavaChallenge`, `Clover_10`, `Peak_06`, `Room_CrowCourt_02`, `Sprintmaster_Cave`): `GameMap.GetMapPosition` returns the room's centre, so every spot in the room lands on one point. Check the markers merge into one and sit on the room.
  - **Rooms drawn as several map pieces** (for example `Bay_Island` with `Bay_Island_Left` and `Bay_Island_Right`; also `Bay_Cave_08`, `Bay_Fort_01`, `Bay_Mansion`, `Bone_East_08`, `Bone_16`): before the whole room is mapped, a spot in a part that isn't revealed must stay hidden. If it doesn't, extend `IsSceneMapped` to test the `GameMapScene` piece that covers the spot. A clean test: a save where only part of the room is mapped.
  - Fishing mode off: no markers remain.

- [ ] **Step 4: Commit**

```bash
git add mod/ReelbugFishing
git commit -m "Draw fishing markers on the zoomed map"
```

---

### Task 12: Fishing cursor and lock-on

**Files:**
- Create: `mod/ReelbugFishing/Fishing/FishingCursor.cs`

**Interfaces:**
- Consumes: `MarkerLayer.Markers`, `FishingMode`.
- Produces: `class FishingCursor : MonoBehaviour` created on `Entered`, destroyed on `Exited`:
  - `FishingMarker LockedMarker { get; }`, `event Action<FishingMarker> LockChanged`.
  - Visual: an instantiated copy of `MapMarkerMenu.placementCursor` (private field, via `AccessTools`) with its marker-placement behaviour components disabled; starts at the map centre of the current view.
  - Movement and panning: the same as `MapMarkerMenu` (`InputHandler.GetSticksInput(out bool isRightStick)`, the menu's cursor speed, and the pan-at-bounds logic of `MapMarkerMenu.PanMap` using `UpdateVP`/`GetViewMinMax` bounds), reimplemented in this class.
  - Lock-on: when the stick is idle and the cursor's trigger overlaps one or more fishing markers, pick the nearest and move with `Vector2.Lerp(cursor, marker, markerPullSpeed * Time.unscaledDeltaTime)` using the game's `MapMarkerMenu.markerPullSpeed` value. `LockChanged` fires when the nearest overlapping marker changes or becomes none.
  - Submit does nothing (consume the input so the game does not act on it).

- [ ] **Step 1: Implement.**

- [ ] **Step 2: Build.** Succeeds.

- [ ] **Step 3: In-game checklist (player-run).** Cursor moves with keyboard and controller at the same speed as the marker cursor; the map pans at the edges; the cursor snaps onto a marker when released near it; with two overlapping markers it picks the nearest; Submit changes nothing (no marker placed, placed-marker count unchanged).

- [ ] **Step 4: Commit**

```bash
git add mod/ReelbugFishing/Fishing/FishingCursor.cs
git commit -m "Add the fishing cursor with lock-on"
```

---

### Task 13: Journal-style panel

**Files:**
- Create: `mod/ReelbugFishing/Fishing/FishingPanel.cs`

**Interfaces:**
- Consumes: `FishingCursor.LockChanged`, `PanelModel.Build`, `GameStateReader`, `StaleDataMonitor.Warning`, `GameUi`, `CollectableItemManager.GetItemByName(collectible)` with `GetDisplayName(CollectableItem.ReadSource.Inventory)` and `GetIcon(CollectableItem.ReadSource.Inventory)`.
- Produces: `class FishingPanel : MonoBehaviour` created on `Entered`, destroyed on `Exited`:
  - Shown while `LockedMarker` is non-null; content from `PanelModel.Build(marker.Spots, Plugin.Odds, FishingMode.Instance.Progress, StaleDataMonitor.Stale)`; rebuilt on lock change and once per second while a Lifeblood section is `Calculating`. Logs `Group` and the spot keys on each lock.
  - Layout as the spec's sketch. **No hard-coded words** (Review Focus 7): every `TMP_Text` gets a game lookup or a formatted number. Sprites come from `GameUi`.
    - Header: the localised area name for `MapZone`, and the water/lava icon. If the game has no name for the zone, the icon alone.
    - Subheader: a "new" sprite + `NN%` (P(new)); a bench sprite + `∞` (`NeverDepletes`) or `~N` (`BitesPerRest`), or nothing when both are unset. Check that the game font has `∞`; if not, use a sprite.
    - Section divider: the lure's icon, plus the lure's localised item name if the game has one; the section greyed for an unowned lure; `×N.N` for `RollsPerCatch`; an animated sprite or dots while `Calculating`; a `?` sprite when `ConditionUnknown`.
    - Species rows: the icon, localised name, `NN.N%`, a "new" sprite for uncaught, a tick sprite and dimmed for caught.
    - Junk row: the icon of `ReelbugIds[0]` (or the first one with an icon) + `NN.N%`, no label.
    - One-off row: a star sprite, the item's localised name, `NN%`.
    - A row whose reelbug has no localised name (the Plasmidia boss catch) uses a game name for it if one exists (e.g. its Journal entry), else icon only.
    - `NothingBites`: header, `0%`, no rows. `NoData`: the same plus the warning sprite.
    - `Stale`: a warning sprite in the footer.
    - `Unreachable` (only seen with `ShowUnreachableSpots` on): its English note, the one allowed exception.
  - Art: frame, divider and fonts from the Hunter's Journal (`GameUi` constants found with UnityExplorer under the inventory's journal pane), TextMeshPro text. Placed beside the cursor on the side with more room, clamped inside the map view; never covers the cursor. To place it on screen, convert the cursor's map position through the `Map Camera` viewport, then onto the `Game Map Quad` as seen by the HUD camera. The panel's alpha follows the `NestedFadeGroupBase.AlphaTotal` on `Game Map Quads`, so it fades with the map.
  - The localised map-zone name: search `gamecode/decompiled` for the area-title lookup the map uses by `MapZone`. Never fall back to the English group name or a title-cased `MapZone`.
  - Lure names and icons: the lure items' own `CollectableItem`/tool data, looked up the same way as species.

- [ ] **Step 1: Implement.**

- [ ] **Step 2: Build.** Succeeds.

- [ ] **Step 3: In-game checklist (player-run).** For 3 spots (one Bay Kelp water spot, one lava spot, one one-off spot) the panel percentages equal `pool_odds.py data/reelbug_data.json --save <copy of user1.dat> --oneoffs pending` for that pool (Basic/Lava to 0.1 pp as displayed, Lifeblood within 0.5 pp). Rows sum to 100%. The panel looks like inventory UI, not a debug window. **Language check:** switch the game to another language. Species, item, lure and area names follow it, and no English word remains in the panel, the markers or the S prompt (with `ShowUnreachableSpots` off).

- [ ] **Step 4: Commit**

```bash
git add mod/ReelbugFishing/Fishing/FishingPanel.cs mod/ReelbugFishing/Game/GameUi.cs
git commit -m "Add the Journal-style fishing panel"
```

---

### Task 14: Release check and docs

**Files:**
- Modify: `mod/README.md`, `docs/reelbug-mechanics.md` (tools table: `export_mod_snapshot.py`, `export_golden.py`, `check_data.py`, `--oneoffs`)

- [ ] **Step 1: Write the README**: building (`dotnet build mod/ReelbugFishing.sln`, `SilksongDir`/`ProfileDir` overrides), the profile setup from Task 1, config keys, and the re-export procedure after a game patch: scan → extract → `check_data.py` (fails if an unreachable entry drifted to another object; fix the key) → `export_mod_snapshot.py` → `export_golden.py` → `dotnet test` → rebuild.

- [ ] **Step 2: Full test run.** `./gamecode/.venv/Scripts/python -m pytest tools/tests -q` and `dotnet test mod/ReelbugFishing.Core.Tests` → all PASS; `check_data.py` → OK.

- [ ] **Step 3: Full in-game checklist (player-run)**, the spec's Testing list in one session: F and S enter/leave; S cycle normal states unchanged and the saved state never Fishing; markers line up in Bay, Shellwood, Greymoor, Peak and a lava area; lock-on; panel numbers match `pool_odds.py` for a few spots; fully caught pools dull; marker placement works with fishing mode off; in another game language, no English word in the panel, markers or S prompt.

- [ ] **Step 4: Commit**

```bash
git add mod/README.md docs/reelbug-mechanics.md
git commit -m "Document building, deploying and re-exporting the fishing mod"
```

---

## Future work (not in this plan)

Specified in the spec's [Future](../specs/2026-12-15-map-fishing-mode-design.md#future-keep-the-seams) section. Don't build these here, but don't close the seams they need. The no-new-text rule applies to them too: in-game views use game strings, sprites and numbers.

- **Species lookup** ("pick a fish, see where to go"): reuses `OddsEngine`, `PlayerProgress`, the variant rules and the unreachable list. Python first: `pool_odds.py --species <name>`.
- **Speedrun routing with luck-aware decisions**: routes for categories that need reelbugs (for example all bosses and max%), where a lucky catch can mean leaving a pool early or switching route. It needs `GroupState` to keep exposing the ×1.4 state, spot keys and scene names to stay stable, the unreachable list to stay authoritative, and the planned per-catch hook (the HUD's `ReelbugGroup.GetReelbug` postfix).
