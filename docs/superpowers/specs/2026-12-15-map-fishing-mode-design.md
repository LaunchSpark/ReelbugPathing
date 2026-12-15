# Map fishing mode: design

Date: 2026-12-15. Status: approved.
Background: [docs/reelbug-mechanics.md](../../reelbug-mechanics.md) documents the catch rules
verified from the game code. `tools/` holds the extraction and odds scripts.

## Intent

The player is collecting all 60 reelbug species in Hollow Knight: Silksong's Sea of Sorrow DLC.
They want to see, **in the game's own map**, which bodies of water are worth fishing, and **what each
one can give them**, without alt-tabbing to a website or a script. The research is done
(`tools/pool_odds.py` ranks pools from a save file). This feature puts those answers where they are
needed while playing.

## Goals

1. In the zoomed-in map, a **fishing mode** shows a special marker on every fishable body of water.
2. In fishing mode a cursor moves over the map and **locks on** to fishing markers, the same way the
   marker-placement cursor locks on to placed markers.
3. When locked on, a **panel styled like the Hunter's Journal** shows the fish at that spot, each one's
   per-catch odds, which ones are still uncaught, and pool facts (lure, bite stock).
4. Markers are **tinted by the chance that the next catch is a new species**, and **dull** once the
   player has caught every species that spot can give with the lures they currently own.
5. Odds are **fresh odds**: the first-catch odds from a clean anti-repeat state, the same numbers
   `tools/pool_odds.py` prints.

## Non-goals (this version)

- **Live odds** (current ×1.4 anti-repeat state, bites left right now). Planned next; see Future.
- The **top-of-screen HUD** that updates while fishing. Planned; see Future.
- Physical routing or distance between spots. This is the long-term goal, though; see Future.
- Looking up spots by species. Planned; see Future.
- Reading catch tables from game assets at runtime (approach 2 below). Only a staleness check is in scope.
- A per-item junk breakdown. Junk is one combined line; one-off items are shown, see Odds.
- A controller binding for the direct toggle. The S/Super cycle covers controllers.

## Anti-goals (a failure even if it "works")

- **Changing normal map behaviour** when fishing mode is off: pins, the S cycle's existing states, and
  placing or removing markers must work exactly as before.
- **Touching the save.** The mod never writes player data and never adds or removes the player's own
  placed markers.
- **Numbers that disagree with the verified rules** in `docs/reelbug-mechanics.md`. The panel must show
  the same per-catch odds as `tools/pool_odds.py`.
- **A debug-window look.** The panel should look like it belongs in the game's inventory UI.

## Constraints

- Silksong PC (Steam), Unity 6000.0.61f1, Mono scripting backend. Verified against build 27374781 with
  the Sea of Sorrow day-one patch.
- No Silksong mod setup exists on the machine yet. The player uses **Thunderstore Mod Manager** for other
  games, so the mod is a **BepInEx 5 plugin** (Harmony for patches), installable through a Silksong
  profile there. The .NET 8 SDK is installed; the plugin targets what BepInEx 5 on Unity Mono loads
  (netstandard2.1 or net472).
- **S is taken in the zoomed map.** It is the "Super" action (`InventoryMapManager.SuperButtonSelected`,
  which calls `MapPin.CycleState()`) and cycles `PinVisibilityStates`: PinsAndKey → Pins → None.
- The normal zoomed map has **no cursor**. The only lock-on cursor is the marker-placement cursor in
  `MapMarkerMenu`. It is pulled onto the most recent marker in `collidingMarkers` at `markerPullSpeed`,
  and Submit on a colliding marker removes it.
- Areas the player is not in are not loaded, so spot positions and catch tables must ship with the mod.

## Approaches considered

1. **Bundled snapshot with game-styled UI (chosen).** The plugin ships a JSON exported by our tools
   (spots, positions, raw weights, species). Fresh odds are computed in C# with the same rules as
   `pool_odds.py`. Caught species and owned lures are read live from `PlayerData`. The UI reuses the
   game's own sprites and fonts. Trade-off: the snapshot must be re-exported after a game patch, and
   copying game UI objects is the fiddliest part.
2. **Read catch tables from game assets at runtime.** Same UI; only spot positions are bundled. This
   would make patches unable to leave weights stale, but means loading an Addressables bundle the game
   also loads (risk of a "bundle already loaded" clash). It gives no visible gain now. *Deferred:* the
   data-source seam below keeps it a contained change.
3. **A Unity immediate-mode GUI (IMGUI) debug window.** Quickest to build, but it would look like a
   developer tool rather than the Journal, which works against the request. Dropped.

The player picked approach 1 and asked how hard approach 2 would be to add later. The agreed answer:
build a data-source seam now, plus a **stale-data check** that covers most of approach 2's value cheaply.

## Decided by the player

- **Fishing mode is entered two ways:**
  - **F** toggles fishing mode on and off directly in the zoomed map. The key is configurable.
  - Fishing is also added as a **fourth step in the S/Super cycle**:
    PinsAndKey → Pins → None → **Fishing** → PinsAndKey.

  *As understood from "let's use F then and add it into the cycle". Confirm.*
- Fishing info **only exists while fishing mode is on**.
- **Lock-on** behaves like the marker-placement cursor, in a mode adjacent to marker placement.
- The panel shows **fresh odds** for now. Live odds come later.
- A marker **dulls** when every species catchable at that spot with the **currently owned lures** is
  already caught.
- The panel and marker look borrow from the **Hunter's Journal** and the existing map markers.
- A **live top-of-screen HUD** while fishing is wanted eventually. Keep the parts it needs reusable.

## Design

### Entering and leaving fishing mode

- Only available while the inventory map is **zoomed in** (`InventoryMapManager` zoomed state).
- **F** (BepInEx config, default `F`) toggles fishing mode. Pressing F in the zoomed map while not in
  fishing mode enters it. Pressing F in fishing mode leaves it and restores the pin state that was
  active before.
- **S/Super cycle:** patch the cycle so that from `None` the next state is Fishing (entering fishing
  mode), and from Fishing the next is `PinsAndKey` (leaving it). Fishing is **not** written to the
  persisted `MapPinVisibilityState`; the saved value stays one of the game's three states.
- While in fishing mode, normal map pins are hidden, as in the `None` state, and the game's marker
  placement menu cannot be opened. Fishing mode also ends when the map zooms out, the pane changes or
  the inventory closes.
- *(Calls made in the design review.)*
  - **Fishing mode is its own state and owns map input while it is active.** It is not a subclass or
    patch of `MapMarkerMenu`; it copies that class's cursor and lock-on behaviour.
  - **Back/Cancel** leaves fishing mode and restores the previous pin state, without closing the
    inventory or zooming out.
  - **F and the S cycle are ignored** while the game's marker-placement menu is open, during zoom
    animations, and during pane transitions.
- **F is read as the raw keyboard key** (Unity Input System), not through a game action. F's default
  game binding is QuickCast, which no inventory or map pane uses, so there is no conflict in the map.
- **Controller:** the S cycle is the Super action, which already has a controller binding, and the
  cursor uses the same stick input as `MapMarkerMenu` (`InputHandler.GetSticksInput`). Fishing mode is
  therefore fully usable on controller. Only the direct F toggle is keyboard-only.

### Cursor and lock-on

- A cursor, visually cloned from `MapMarkerMenu.placementCursor`, moves with the same stick and
  key input and pans the map at the cursor bounds like `MapMarkerMenu.PanMap`.
- **Lock-on** works like `MapMarkerMenu`: when the stick is idle and the cursor overlaps a fishing
  marker, the cursor is pulled onto it (same lerp and pull speed). If several overlap, the nearest wins.
- **Submit does nothing destructive.** It never places or removes anything. Using it to pin or unpin the
  panel is optional and left to the builder.

### Markers

- **One marker per fishable spot**, which gives 263 water and lava sources today.
  - Fishable means `castable` in `data/reelbug_data.json`: not `rejectLure`, not a flow hazard, not a
    lavafall, not in the ABYSS map zone.
  - Spots in the same scene and pool may overlap on the map. Showing them as one marker is acceptable,
    and the builder decides.
  - Each castable source row is a distinct GameObject; there are no exact duplicate rows. Five scenes
    contain two different objects with the same name; these are separate spots, so key spots by
    scene + index, not by name.
  - **Alternate-state water is included** (decided by the player). Three castable sources are inactive
    in the saved scene and are switched on by game logic:

    | Scene | Off by default | On by default | Switched by |
    | --- | --- | --- | --- |
    | `bay_cave_10` | "Normal" (Bay Kelp Deep: Lady's Veil, Grand Sea Gel, Plasmamor) | "Boss" (Bay Kelp Deep Boss: always Plasmidia) | Almost certainly Plasmidia's defeat; to confirm |
    | `aqueduct_05` | "NoFleaGames" (White Lake: Fleur, Whitewing, Floonid) | none | The `Caravan_States` FSM (Flea Caravan state) |
    | `bone_east_lavachallenge` | A second Lava Box (generic Lava) | the first Lava Box | The lava challenge |

    - **Two states of the same water** (`bay_cave_10`): **one marker** shows the variant live in the
      current save.
    - **Water that only exists sometimes** (`aqueduct_05`, the lava challenge box): a marker, hidden when
      that water does not exist in the current save.
    - The builder decodes the switching logic with `tools/fsm_dump.py` and `tools/find_fsms.py` and reads
      the deciding `PlayerData` or `SceneData` value at runtime.
    - Where the condition can't be determined, show **both** variants' tables, each under a condition
      line (for example "Before Plasmidia is defeated: Plasmidia 100%" and "After: …").
  - **Spots that never bite** (`belltown_room_spare`, `mosstown_02c` use the "No Reelbugs" group) get a
    dull marker. Their panel says "Nothing bites here".
  - **Unreachable spots** *(added 2026-12-15)*: the code allows a cast at some spots that can't actually
    be fished, such as a lava volume with no visible surface, water with nowhere to stand, or water that
    only exists during a fight.
    - A hand-kept `data/unreachable_spots.json` lists them by spot key, with scene and GameObject name
      as a drift check, plus a reason and the evidence.
    - Only entries the player has confirmed in game exclude a spot. Suspected entries are listed for
      checking only.
    - Excluded spots stay in the data with a flag, and get no marker unless the `ShowUnreachableSpots`
      config is on. `pool_odds.py` skips them too.
    - The strongest lead: the 7 lava spots that roll the generic `Lava` group. They match the lava spots
      SilkFishing, another reelbug mod, removed as "obstructed or encounter-specific".
- **Marker anchor** *(my call)*: the world-space centre of the source's `BoxCollider2D`, meaning
  `pos + colliderOffset × scale`, at the water surface. This is the part you cast into. The snapshot
  stores this anchor rather than the raw transform.
- **Placement:** the same conversion the game uses for the corpse marker. Call `GameMap.GetSceneInfo`
  for the spot's scene, then compute `GameMap.GetMapPosition(positionInScene, scene, sceneObj, scenePos,
  sceneSize)`. Both are private, so use Harmony `AccessTools` or reimplement the four-line formula.
  `sceneSize` is the scene tilemap's width and height (the game stores `tilemap.width/height` as
  `HeroDeathSceneSize`). **The snapshot needs a new per-scene field** for this. Extend
  `tools/scan_scenes.py` to record the scene's tk2d tilemap width and height.
- **Visibility:** only show markers in scenes whose map piece is currently revealed, by the same rule
  the game uses for its own pins. This avoids spoilers and avoids markers floating over blank map.
  *(My call.)* The builder decides the exact check. If there is no clean scene-level hook, fall back to
  showing markers for map zones the player has unlocked (`GameMap` `unlockedMapZones`).
- **Look:**
  - Water and lava spots get distinct icons.
  - Tint encodes **P(new)**, the best chance over the owned lures that work on that body, that the next
    catch is an uncaught species: bright at high, fading towards neutral at low.
  - **Dull** (desaturated or low alpha) when P(new) is 0 for every owned lure.
  - There is **one dull state** *(my call, following the player's rule)*. A pool whose only uncaught
    species need a lure the player doesn't own is dull, and so is a lava spot without the Lava Lure,
    because nothing new is catchable there now.
  - **Lure badge:** a dull marker gets a small badge for the missing lure when that lure would unlock an
    uncaught species there. The player can then see it will light up later.
  - The lures considered for each pool are the owned lures that can be cast into that body: the
    Linecaster Lure and the Lifeblood Lure for water, the Lava Lure for lava. The Lifeblood Lure only
    counts in pools that contain Lifeblood fish.

### Panel (when locked on)

Styled after the Hunter's Journal (frame, header and body fonts, divider art), compact, and placed next
to the cursor without covering it:

```
┌──────────────────────────────────────┐
│  SHELLWOOD — Shellwood Low      [≈]  │  area · pool        (water / lava icon)
│  New species: 70%   ·  never depletes│  P(new) with best owned lure · bite stock
├──────────────────────────────────────┤
│ ◇ Pondpollo        37.0%   NEW       │  species icon · name · per-catch % · status
│ ◇ Mandara          18.5%   NEW       │
│ ◆ Scutter           7.4%   NEW       │
│ ◆ Splinterswim      7.4%   NEW       │
│ ✓ Squarb ...       ...               │  caught species dimmed with a tick
│   Junk             29.6%             │  junk, rosaries and items rolled into one line
│ ★ One-time: Rosary Necklace 35%      │  only at the 11 one-off spots, until it is rolled
├──────────────────────────────────────┤
│ Lifeblood Lure: no plasmified fish   │  per-lure note; for Lifeblood tables:
│                                      │  "≈4 rolls per catch (0.5 s each + wait)"
└──────────────────────────────────────┘
```

**Every percentage is a share of all outcomes at that spot** (species, junk, currency and items), so
the column always sums to 100%. A fish that is 40% of catches next to 60% junk shows as 40%, never 100%.

- **Water spots:**
  - The main table is the Linecaster (Basic) lure's odds.
  - If the pool has Lifeblood fish, a second section lists them with their Lifeblood-lure odds, greyed
    if the Lifeblood Lure is not owned.
  - A pool with no Lifeblood fish says so in the footer.
  - A Lifeblood table shows **per-catch** odds; junk never lands, because it is re-rolled. It adds an
    "≈N rolls per catch" line: the mean rolls per catch from the engine. Each extra roll costs a 0.5 s
    retry plus a new wait.
- **Lava spots:** the Lava lure table, greyed if the lure is not owned.
- **Alternate-state spots:** show the live variant's table. If it can't be determined, show each
  variant's table under its condition line (see Markers).
- **"No Reelbugs" spots:** the panel says "Nothing bites here".
- **Species rows:**
  - Uncaught species come first, highest odds first, then caught species, dimmed.
  - Junk, currency and items are one combined line.
  - Names come from the game's localisation in the current language, and icons from the species'
    `CollectableItemReelbug` icon.
- **Area name:** the localised map zone name if easy to get, otherwise the pool asset name. *Builder's
  call.*
- **Bite stock line:**
  - "never depletes" for a Large Pool (pool width over 30).
  - Otherwise "about N bites per bench rest", using `pool_odds.expected_stock`.

### Odds engine (shared, UI-free)

- A plain C# class library inside the plugin, with no Unity UI dependencies, so the future HUD can
  reuse it.
- It ports `tools/pool_odds.py` exactly:
  - **Lure filter:** zero any entry that needs a different lure.
  - **Zero-weight slack:** an entry at weight 0 still adds 1 to the total, and that share goes to the last
    entry after an exact port of Mono `ArraySortHelper` IntroSort.
  - **float32 ×1.4f** anti-repeat state.
  - **Lifeblood re-roll** until the catch is Lifeblood-attracted.
- Fresh odds:
  - Linecaster and Lava lures: the exact single-roll distribution.
  - Lifeblood lure: the first-*catch* distribution under re-rolls. Compute it by Monte Carlo with a
    fixed seed at load time (14 groups, fast), or exactly. *Builder's call*; it must match `pool_odds.py`
    within 0.5 percentage points.
- **Tested against golden output** generated by `tools/pool_odds.py`, covering every group and lure.
  The Python tool stays the reference implementation.
- **Which group a spot rolls from:** the `effectiveGroup`. That is the scene-assigned group, or the
  map-zone default when the source has none (`groupIsZoneFallback`), exactly as `pool_odds.py` does.
- **One-off persistent groups are modelled** (11 spots, items only, never species), following
  `ReelbugSource.GetReelbug`:
  - While the spot's one-off has not been rolled, each roll first draws `Random.Range(1, 100)`, an
    integer from 1 to 99, and takes the one-off when the result is at most `reelbugGroupPersistentChance`.
    So `p1 = floor(chance) / 99`.
  - That roll returns the persistent group's entry, **skips the main group** (whose ×1.4 state does not
    update), and sets `caughtReelbugPersistent = true` **at roll time**. This means "until rolled once",
    not "until landed".
  - Every other outcome is scaled by `(1 - p1)`.
  - The flag is saved through the source's `PersistentBoolItem` (`SceneData` persistent bools, keyed by
    scene + ID). The mod reads it to know whether the one-off is still pending. The snapshot needs the
    `PersistentBoolItem` ID for these 11 sources; extend `tools/scan_scenes.py` to record it.
  - With the Lifeblood lure the one-off is rolled, is not Lifeblood-attracted, and so is re-rolled away.
    It is consumed without ever being landed. The Lifeblood table therefore ignores it, and the footer
    says so.
- **`tools/pool_odds.py` is updated to match** (a `--oneoffs pending|done` option, read from the save
  when one is given), so the reference implementation and the golden tests cover one-offs too.
- **Alternate-state spots** use the group of whichever variant is live (see Markers). The golden tests
  cover each variant's group.

### Game-state readers (shared)

- **Caught species:** `PlayerData.ReelbugsDeposited.GetData(collectibleName).IsDeposited`, **or** the
  collectable's held amount is above 0. This matches `tools/save_reader.py`.
- **Owned lures:** Linecaster always. `PlayerData.hasLavaLure` gives Lava and `PlayerData.HasLocketLure`
  gives Lifeblood.
- Re-read whenever the map opens and whenever fishing mode is entered, so tints update after a catch.

### Data snapshot and seam

- `IReelbugDataSource` provides spots (scene, kind, position, scene size, pool, map zone), groups (raw
  weights), reelbugs (lure, behaviour, species flag, collectible name) and metadata (game build and
  version string).
- The v1 implementation loads an embedded JSON exported by a new `tools/export_mod_snapshot.py`. That
  script is derived from `data/reelbug_data.json`, adds scene sizes, and drops fields the mod does not
  need.
- **Stale-data check:** whenever the game has a `ReelbugGroup` loaded
  (`Resources.FindObjectsOfTypeAll<ReelbugGroup>()`), compare its serialized entry weights and reelbug
  names with the snapshot. On a mismatch, or if the game version differs from the snapshot's, show
  "Fishing data may be out of date: re-run the extractor" in the panel footer and log details.

### Config (BepInEx)

- `ToggleKey` (default `F`).
- `AddToSuperCycle` (default true).
- `Enabled` (default true).
- `ShowUnreachableSpots` (default false): show unreachable spots as dull markers, for checking the list.

### Packaging and development

- Repo layout:
  - `mod/` holds the plugin project.
  - `tools/` keeps the Python reference and exporters.
  - `gamecode/` stays git-ignored. Reference game assemblies from the local install; never commit them.
- Install for testing by copying the DLL into a Thunderstore Mod Manager Silksong profile's
  `BepInEx/plugins`. Setting up that profile is part of the work.
- **Loader:** `silksong_modding/BepInExPack_Silksong` on Thunderstore (v1.0.3, based on BepInEx
  5.4.23.4; the older `BepInEx/BepInExPack_Silksong` listing is deprecated). This is BepInEx 5 on Mono,
  so it uses the BepInEx 5 config API and Harmony.
- **First task, a spike:** install the pack in a fresh profile and load a hello-world plugin that logs
  from the inventory map, which confirms the target framework. Do this before any feature work. If the
  pack is not BepInEx 5 compatible with this game build, stop and revisit this section.

## Testing

- **Unit tests** (no game) for the odds engine against the golden file. Cover the tie-breaking cases
  (Bay groups with the Linecaster lure, Lava Fields Right and Mid), single-entry groups and the
  Lifeblood re-roll.
- **Unit tests** for the dull rule and P(new) using synthetic caught and owned-lure sets.
- **In-game checklist:**
  - F and the S cycle enter and leave fishing mode.
  - The S cycle's normal states are unchanged and the saved pin state never becomes Fishing.
  - Markers line up with water on the map in several regions (Bay, Shellwood, Greymoor, Peak, a lava
    area).
  - Lock-on works.
  - Panel numbers match `pool_odds.py` for a few spots.
  - Markers in fully caught pools are dulled.
  - Marker placement still works when fishing mode is off.

## Future (keep the seams)

- **Live odds:** read the in-memory `ReelbugGroup` `baseProbabilities` (×1.4 state) for loaded groups and
  the hole's stock (`Corpse Splash` FSM `Value`, or its `PersistentIntItem` in `SceneData`). Fall back to
  fresh odds for unloaded groups.
- **Top-of-screen HUD** while fishing: current spot's odds, P(new), bites left. It updates on each
  roll, for example via a Harmony postfix on `ReelbugGroup.GetReelbug`. It reuses the odds engine and the
  state readers.
- **Runtime data source** (approach 2) behind `IReelbugDataSource`.

### Species lookup: "pick a fish, see where to go"

- In fishing mode a key (the builder's choice, with a controller binding) opens a Journal-style species
  list. Uncaught species come first, each with its best per-catch chance anywhere using owned lures.
- Picking a species highlights every marker that can give it and dims the rest. Each highlighted marker
  is labelled with:
  - the per-catch chance there;
  - the expected catches to get it from a fresh state, simulated with the ×1.4 rule like
    `catches_to_first_new` with a single target.
  Best spots come first.
- If a species needs a lure the player doesn't own, the list names that lure. If no reachable spot can
  give a species, the list says so.
- It uses the same odds engine, variant rules, one-off rules and unreachable list. Core gets
  `SpeciesLookup.SpotsFor(reelbugId, progress)`; Python comes first, as `pool_odds.py --species <name>`.
- Once routing exists, spots are ranked by expected time including travel instead of by odds.

### Speedrun routing with luck-aware decisions (long-term goal)

The player plans to support the speedrun routing community for categories that need reelbugs, for
example all bosses and max%. Catches are random, so the best route is a **policy**, not a fixed list:
a lucky early catch can make it right to leave a pool early or to take a different route.

1. **Category requirements as data**: which species, how many, and which lures each category needs,
   supplied by runners rather than assumed.
2. **Time per catch, in seconds**:
   - Cast.
   - Bite wait: High 3-9 s or Low 10-22 s, from the interest score.
   - Nibbles and hook windows by difficulty, and the reel HP.
   - Misses, which re-roll the catch.
   - Lifeblood 0.5 s retries.
   The parameters are in `docs/reelbug-mechanics.md`; the times are measured in game.
3. **Travel graph**:
   - A scene graph from the `TransitionPoint` gates in the scene bundles, from a `scan_scenes.py`
     extension.
   - Bench and fast-travel nodes, and movement-ability gates.
   - Edge costs from measured times and runner splits, not geometry.
4. **Live state**: the ×1.4 state and the hole's stock (see Live odds above).
   - **To settle first**: whether a scene-assigned `ReelbugGroup` keeps its ×1.4 state across scene
     loads. The mechanics doc lists this as unverified. It decides whether leaving and coming back resets
     the odds, and whether holes that share a group share luck.
5. **Policy engine**: at each catch, compare the expected remaining time of staying, moving to the next
   spot, or reordering the route.
   - Computed with Monte Carlo rollouts on the odds engine.
   - Python reference first (`tools/route_policy.py`), then a UI-free Core port.
   - Runners choose the objective: mean time, or a percentile such as p90 for consistency.
6. **Outputs**:
   - An offline planner that compares routes by their time distribution.
   - Printable decision tables, for example "leave Bay Kelp East once you have X and Y", which need no
     mod.
   - The in-game HUD ("stay" or "leave, next: …") for practice and route testing.
7. **Leaderboard rules**: speedrun leaderboards usually ban gameplay mods in runs. The planner and the
   decision tables are what runners would use in a run; the in-game advice is for practice. Check the
   Silksong leaderboard rules before promising more.

Seams to keep while building v1:

- `GroupState` exposes the ×1.4 state.
- Spot keys and scene names stay stable.
- The unreachable list stays authoritative: no route may send anyone to one of those spots.
- The per-catch hook planned for the HUD (`ReelbugGroup.GetReelbug` postfix).

## Left to the builder

- Which game UI objects to clone for the cursor, markers and panel art. Inspect the live hierarchy, for
  example with UnityExplorer.
- Harmony patch points: hooking the zoomed state, the S cycle, input, and hiding pins.
- Marker merging for overlapping spots, the exact tint curve, and panel placement and size.
- How the revealed-map check is done.
- Whether Lifeblood fresh odds are computed exactly or by Monte Carlo (within the 0.5-point tolerance).
