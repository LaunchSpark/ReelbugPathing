# Reelbug catch mechanics (from the game code)

Verified against the local install: Steam build 27374781, `Assembly-CSharp.dll` dated 2026-12-14
(after the day-one Sea of Sorrow patch), Unity 6000.0.61f1. Class and method names below are from
the decompiled `Assembly-CSharp`. PlayMaker FSM logic was decoded from the asset bundles with
`tools/research/fsm_dump.py`.

## Pipeline of one cast

1. **Lure lands** (Linecaster Lure prefab, FSM `Control`, in `localpoolprefabspatch_assets_shared.bundle`).
   - Water + Lava lure, or lava + Basic/Lifeblood lure: the cast fails. The Lava lure is only a gate
     for lava; no reelbug asset requires it.
   - Map zone `ABYSS`: the cast always fails (`CheckCurrentMapZone ABYSS -> Abyss Fail`).
   - `ReelbugSource.CanCatchReelbug` is false for `rejectReelbugLure`, flow-hazard water, angled water
     and lavafalls.
2. **Roll** (`Get Reelbug Reference` -> `GetReelbugFromWaterSurface` -> `ReelbugSource.GetReelbug`).
   - First, if the source has an uncaught one-off `reelbugGroupPersistent` (rosary strings, shard
     pouches, Pristine Core, ...), it is taken with probability `reelbugGroupPersistentChance / 99`.
     Only 11 sources have one. Once caught, it is saved with `PersistentBoolItem`.
   - Otherwise `reelbugGroup.GetReelbug()`. If the source has no group, the default for the scene's
     `MapZone` is used (`Global Reelbug Settings`).
3. **Lifeblood re-roll**: if the Lifeblood (Locket) lure is equipped and the rolled reelbug does not
   require Lifeblood (`GetAttractedToLocket`), the FSM goes `NO INTEREST -> Locket Retry`. It waits 0.5 s
   and rolls again, forever.
4. **Abundance** (`Abundance Check`): reads the hole's stock (`Corpse Splash` FSM int `Value`).
   - More than 6 left: medium.
   - More than 1 left: low.
   - Otherwise depleted, unless it is a Large Pool.
   - Ocean water (`Is Ocean`) is always medium.
   - A roll of `NoReelbugs` also means depleted.
5. **Interest** only changes the wait before a bite: High 3-9 s, Low 10-22 s.
   - Score = d100, -20 if a wall is within 3 units, +10 if none is within 10, +5 with Dice, +10 with
     an affinity tool, -10 with a disaffinity tool.
   - Affinity also multiplies the hook window by 1.5. Disaffinity multiplies the wait by 1.1-1.2.
   - **Tools never change which reelbug is rolled.**
6. **Difficulty** (`catchDifficulty`) sets nibble count, hook window and attack HP:
   - Junk: 2-3 nibbles, 4 s window.
   - Easy: 2-3 nibbles, 2 s window, 4-5 HP.
   - Normal: 1-4 nibbles, 1 s window, 6-8 HP.
   - Hard: 1-5 nibbles, 0.65 s window, 9-10 HP.
   - Boss: 4-5 nibbles, 12 HP.
7. **Hooked**: stock `Value -= 1`.
8. **Missed nibble** (`Nibble Fail`) goes back to step 2: **a miss re-rolls the catch**.

## The roll (`ReelbugGroup.GetReelbug` + `Probability.GetRandomItemRootByProbability`)

```
for each entry j:
    w_j = 0                  if requiredLure_j is set and != equipped lure   (PlayerData.LinecasterToolState)
    w_j = base_j             otherwise            (edge multiplier x10 exists but isNearEdge is forced false)
total = sum(w_j if |w_j| > 1e-4 else 1)          # zero-weight entries still add 1 to the total
sort entries ascending by w (Mono IntroSort, unstable)
pick r in [0, total]; walk cumulative sums      # the LAST sorted entry owns [sum(w), total]
after the roll:  chosen base = original weight;  every other base *= 1.4f
```

Consequences:

- **It is not a plain weighted draw.** Every entry that is filtered out, or has weight 0, adds 1.0 of
  probability mass to the highest-weighted eligible entry. When several entries tie for the highest
  weight, the sort decides which one gets it. Raw weights are only 0.05-1.0, so this is large.
  - In the 14 Pharloom Bay groups that mix Lifeblood fish with normal fish, a non-Lifeblood lure zeroes
    the Lifeblood fish. Example: *Bay Kelp East* with the Linecaster lure gives Laoma **46.9%**, where a
    normalised table says 22.7%.
  - `Lava Fields Right` and `Lava Fields_Mid` list Chask with weight 0.0. **Chask can never be caught
    there**, and its 1.0 goes to Shardfin (38.5%).
- **Anti-repeat state.** Each entry that is not picked has its weight multiplied by 1.4 for every roll
  (missed nibbles and Lifeblood re-rolls included). The state is held on the `ReelbugGroup` asset, so
  every hole using the same group shares it.
  - `Reelbugs.ResetProbabilities()` only runs on quit-to-menu, and only resets the map-zone default
    groups.
  - Whether a scene-assigned group keeps its state across scene loads depends on whether Addressables
    unloads the asset. That is not verified.
- A group with a single entry always returns that entry, ignoring the lure.

## Bite stock (`Corpse Splash` FSM on the water's `Splash Surface` / `Lava Box`)

- Rolled only when `Value == 0`:
  `Value = round(clamp(poolWidth, 5, 100) * perTile * U(0.8, 1.2))`, where `perTile` is 0.3, 0.7 or
  1.0 with weights 1:2:1.
- `Large Pool = poolWidth > 30`. Large Pools never report Depleted. 212 of 299 stocked sources are large.
- The stock is a `PersistentIntItem` with `IsSemiPersistent` set, so it resets on a bench rest. The water
  FSM also handles `BENCHREST`: if `Value <= 1`, it sets 0, which re-rolls the stock.

## Lures

- `PlayerData.hasLavaLure` and `HasLocketLure` record which lures you own. `LinecasterToolState`
  is the equipped one: 0 Basic, 1 Lava, 2 Lifeblood.
- Only the 5 Plasmified fish (and Plasmidia) require the Lifeblood lure. No reelbug requires the Lava
  lure: lava species are gated by the lava body instead.

## Alternate-state water (`data/alt_states.json`)

Nine castable sources exist only in some game states. Found with `tools/research/find_state_gates.py` (every source's
conditional components, parent FSMs and outside references) and decoded with `tools/research/find_refs.py` and
`tools/research/fsm_dump.py`:

| Source | Exists when | Switched by |
| --- | --- | --- |
| `Aqueduct_05` "NoFleaGames" (White Lake) | unless the caravan is at Aqueduct (`CaravanTroupeLocation == 3`) **and** `FleaGamesStarted` | `Caravan_States` FSM `Conditions` |
| `Aqueduct_05_festival` "NotPlaying" (White Lake, same spot) | exactly the opposite: during the Flea Festival | the `Festival` state loads the `_festival` sub-scene |
| `Bay_Cave_10` "Boss" (Plasmidia, Lifeblood only, not a species) | before the Plasmidia fight (`!encounteredBlueAngel && !defeatedBlueAngel`), only while the Lifeblood Lure is equipped and Hornet is left of x = 50.8 | `Surface Water Region Control` FSM `Control` |
| `Bone_East_LavaChallenge` second Lava Box | only during the lava challenge's rising-lava chase | `Rise Control` FSM animates `Rising Lava Set` |
| `Shadow_20` "phantom defeated" (Bilewater Low) | after Phantom (`defeatedPhantom`) | `DeactivateIfPlayerdataFalse` on the water |
| `Shadow_20` "phantom undefeated" (Bilewater junk only, same spot) | before Phantom (`!defeatedPhantom`) | `DeactivateIfPlayerdataTrue` on the water |
| `Under_07b` "Surface Water Region (1)" (Citadel Fountain) | outside the black thread world (`!blackThreadWorld`) | `Black Thread States` TestGameObjectActivator switches `Normal World` |
| `Under_07b` "Surface Water Region (3)" (Citadel Fountain) | in the black thread world (`blackThreadWorld`) | the same activator switches `Black Thread World` |
| `Belltown_Room_Spare` spa bucket (No Reelbugs) | once the spa furnishing is bought (`BelltownFurnishingSpa`) | `DeactivateIfPlayerdataFalse` on `furnishings/spa` |

`Bay_Cave_10` "Normal" (Bay Kelp Deep) is inactive in the saved scene but the Control FSM switches it on
in every state, so it is always fishable. Sub-scenes (`WorldInfo.SubSceneNameSuffixes`, e.g. `_festival`)
share their base scene's map piece, tilemap and save keys (`GameManager.GetBaseSceneName`).

## Tools in this repo

| Script | Purpose |
| --- | --- |
| `tools/scan_scenes.py` | Finds every `ReelbugSource` across scene bundles: group, one-off group, stock FSM, persistence, pool width |
| `tools/research/find_state_gates.py` | For every source: conditional components on it and its parents, parent FSMs, and components elsewhere that reference it (review list for `data/alt_states.json`) |
| `tools/research/find_refs.py` | Lists components in a scene that reference a GameObject or its parents (what switches it on), dumping referencing FSMs |
| `tools/check_data.py` | Invariants over `data/reelbug_data.json` that the mod snapshot relies on, including the unreachable list: fails if an entry's key now names a different scene or object |
| `tools/extract_reelbug_data.py` | Builds `data/reelbug_data.json`: groups (raw weights), reelbugs, species, zone defaults, sources |
| `tools/research/fsm_dump.py` / `tools/research/find_fsms.py` | Decode and find PlayMaker FSMs (data version 1 and 2) |
| `tools/save_reader.py` | Reads caught and deposited species and owned lures from `userN.dat` |
| `tools/pool_odds.py` | Per pool: P(next catch is an uncaught species), expected catches until one, and **stay-until-done** (catches to collect every uncaught species that pool can give: mean / median / p90, plus rolls, which exceed catches with the Lifeblood lure). It simulates the 1.4× state from a fresh start and assumes every cast lands its catch. `--oneoffs pending\|done` counts each spot's one-off item as still to come or taken (default: read per spot from `--save`, else pending); `--include-unreachable` keeps confirmed unreachable spots. |
| `tools/export_mod_snapshot.py` | Writes `mod/ReelbugFishing/Resources/snapshot.json`, the data the plugin embeds: the castable spots placed on the map (with their variant, one-off item and unreachable entry), the groups they use and the reelbugs |
| `tools/export_golden.py` | Writes `mod/ReelbugFishing.Core.Tests/golden.json`: the reference odds from `pool_odds.py` (exact Basic/Lava tables, Monte Carlo Lifeblood tables and rolls per catch, one-off spots, sort cases) that the C# engine is tested against |
| `tools/unreachable_spots.py` / `tools/unreachable_candidates.py` | Validate and apply `data/unreachable_spots.json`; list candidate unreachable spots |
| `tools/game_launch.py` / `tools/game_cmd.py` | Start the modded game and drive it through the plugin's developer test channel (see `CLAUDE.md`) |

The game files, the decompiled source and the Python venv live in the git-ignored `gamecode/` folder
and are never committed.
