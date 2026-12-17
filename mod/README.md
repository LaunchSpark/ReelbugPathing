# Reelbug Fishing (Silksong mod)

A BepInEx 5 plugin that adds a fishing mode to the zoomed-in inventory map. Every fishable body of water
gets a marker. Move the cursor onto a marker to see a Hunter's Journal-style panel with the fish at that
spot and the chance of each. Design: [docs/design.md](../docs/design.md).

## Profile setup (once)

1. In Thunderstore Mod Manager, select Hollow Knight: Silksong and create a profile named `ReelbugFishing`.
2. Install `silksong_modding-BepInExPack_Silksong` 1.0.3 (BepInEx 5.4.23.4). The older
   `BepInEx-BepInExPack_Silksong` listing is deprecated.
3. Start the game modded once, so BepInEx creates its folders.

The profile lives at:

```
%APPDATA%\Thunderstore Mod Manager\DataFolder\HollowKnightSilksong\profiles\ReelbugFishing
```

## Build and deploy

```
dotnet build mod/ReelbugFishing.sln
```

The build references `BepInEx.dll` and `0Harmony.dll` from the profile's `BepInEx\core`, and the game's
assemblies from the install. It never copies or commits them. After building, it copies `ReelbugFishing*.dll`
to the profile's `BepInEx\plugins\ReelbugFishing\`. The defaults are in `mod/Directory.Build.props`.
Override the paths if yours differ:

```
dotnet build mod/ReelbugFishing.sln -p:SilksongDir="D:\...\Hollow Knight Silksong" -p:ProfileDir="C:\...\profiles\ReelbugFishing"
```

Then use "Start modded" in the mod manager. While the game runs it locks the DLL: the copy step
warns and the game keeps the old version until it restarts.

The plugin logs to `<profile>\BepInEx\LogOutput.log`. Look for `Fishing mode on/off: <cause>` and
`Fishing panel: ...` lines.

Only Debug builds (the default) deploy. A Debug build made while
[SilksongDevTools](https://github.com/LaunchSpark/SilksongDevTools) is installed in the profile also adds
fishing commands to its test channel; see `CLAUDE.md`. Release builds never include them.

## Publish on Thunderstore

The package lives in `mod/thunderstore/`: `thunderstore.toml` (team `LaunchSpark`, community
`hollow-knight-silksong`, categories Mods and Utility), the store page `README.md`, `CHANGELOG.md` and a
256x256 `icon.png`. It needs [tcli](https://github.com/thunderstore-io/thunderstore-cli):
`dotnet tool install -g tcli`.

1. Raise the version in three places: `Plugin.Version` in `mod/ReelbugFishing/Plugin.cs`, `versionNumber`
   in `thunderstore.toml`, and a new top entry in `CHANGELOG.md`. `pytest tools/tests` checks that they agree.
2. Build the release DLLs and the package:

   ```bash
   dotnet build mod/ReelbugFishing/ReelbugFishing.csproj -c Release
   cd mod/thunderstore && tcli build     # writes build/LaunchSpark-ReelbugFishing-<version>.zip
   ```

3. Upload the zip at [thunderstore.io](https://thunderstore.io/package/create/) as the
   `LaunchSpark` team, or publish from the command line with a service-account token from the team's
   settings: `tcli publish --file build/LaunchSpark-ReelbugFishing-<version>.zip --token <token>` (or set
   `TCLI_AUTH_TOKEN`). A version number can be uploaded only once.

## Using it

- Open the map and zoom in. Press **F** (`ToggleKey`) to turn fishing mode on or off. With
  `AddToSuperCycle` on, the map's pin-cycle button also steps through it: None, then Fishing, then Pins
  and key. On keyboard that button is the Needolin key (D by default), not S.
- Fishing mode hides the map pins and puts a marker on each spot where something bites, with a water
  or lava icon. A dull marker means nothing new is left to catch there with the lures you own. If a
  lure you don't own yet (Lava or Lifeblood) would catch something new there, the dull marker carries
  that lure's icon as a small badge.
- Move the cursor onto a marker to open its panel. It shows the area name, the chance that the next
  catch is a new species, whether the spot runs out, and one section per lure with each fish's chance.
- Back, the map key or zooming out leaves fishing mode. Your previous pin state comes back, and the game
  never saves "Fishing" as your pin state.
- The mod never writes your save. It reads caught species, owned lures and world state from the
  running game.

## Configuration

`<profile>\BepInEx\config\launchspark.reelbugfishing.cfg`:

| Section | Key | Default | Effect |
| --- | --- | --- | --- |
| General | `Enabled` | true | Turn the fishing mode on or off. |
| General | `ToggleKey` | F | Keyboard key that toggles fishing mode in the zoomed-in map. |
| General | `AddToSuperCycle` | true | Add Fishing to the map's pin cycle. |
| General | `ShowUnreachableSpots` | false | Developer view: show confirmed unreachable spots as dull markers with an English note. |
| Testing | `TestIgnoreCaught` | false | Treat every species as uncaught (testing only; the save is not changed). |

## After a game patch: re-export the data

The plugin embeds `mod/ReelbugFishing/Resources/snapshot.json`. Rebuild it from the patched install.
Run these from the repo root in Git Bash. `$GAME` is the install folder and `$AA` is its addressables folder:

```bash
GAME="D:/SteamLibrary/steamapps/common/Hollow Knight Silksong"
AA="$GAME/Hollow Knight Silksong_Data/StreamingAssets/aa/StandaloneWindows64"
PY=./gamecode/.venv/Scripts/python

# 1. Scan every scene for reelbug sources
$PY -I tools/scan_scenes.py "$AA/scenes_scenes_scenes" "$AA/dataassets_assets_assets/dataassets/reelbuggroups.bundle" gamecode/scan
# 2. Extract groups, reelbugs, species and sources
$PY -I tools/extract_reelbug_data.py "$GAME/Hollow Knight Silksong_Data" gamecode/scan/sources.json data/reelbug_data.json
# 3. Check the invariants
$PY -I tools/check_data.py data/reelbug_data.json
# 4. Export the mod snapshot
$PY -I tools/export_mod_snapshot.py data/reelbug_data.json mod/ReelbugFishing/Resources/snapshot.json
# 5. Export the golden odds for the C# tests (slow: 1,000,000 Lifeblood simulations per group)
$PY -I tools/export_golden.py data/reelbug_data.json mod/ReelbugFishing.Core.Tests/golden.json
# 6. Test and rebuild
dotnet test mod/ReelbugFishing.Core.Tests
dotnet build mod/ReelbugFishing.sln
```

`check_data.py` pins facts about the current build, so after a patch expect it to fail until you
update them. It checks `meta.gameBuild`, the castable count (263), the one-off count (11) and the
list of variant keys. Check what changed (diff the new `data/reelbug_data.json` against the old one),
then update those values in `tools/check_data.py`.

The hand-kept lists `data/unreachable_spots.json` and `data/alt_states.json` name spots by their
scan-order key (`scene#index`), plus the object's scene, GameObject name and, where two objects in a
scene share a name, its x position. If a patch moves, renames or reorders a spot, extraction (step 2)
and `check_data.py` stop with a "drift" error naming the entry. They never hide a different spot.
Find the spot's new key in `data/reelbug_data.json`, fix the entry, and run steps 2 to 6 again.

If the running game's catch tables no longer match the snapshot, the panel shows a "!". The log then
has a warning naming the Unity version or the group that changed. That means it is time to re-export.

## Unreachable fishing spots

`data/unreachable_spots.json` is the hand-kept list. Only the player confirms entries, after checking
them in game. `suspected` entries stay in the pools and on the map. The first seven generic-Lava entries
are all still suspected. To list more candidates:

```bash
./gamecode/.venv/Scripts/python -I tools/unreachable_candidates.py data/reelbug_data.json
```

After editing the list, run steps 2 to 6 above. Extraction and checking reject unknown keys, changed
scene or object identities, duplicate keys and invalid records. All 263 castable spots stay in the
snapshot, and confirmed entries carry a reason and a note. `pool_odds.py` leaves confirmed entries out
by default, and `--include-unreachable` puts them back in. The map hides them unless
`ShowUnreachableSpots` is on.

## Notes

- Target framework: `netstandard2.1` (loads under BepInEx 5 on the game's Unity 6 Mono runtime).
- The game ships `Newtonsoft.Json.dll` 13.0.0.0. The odds library compiles against Newtonsoft.Json 13
  and uses the game's copy at runtime.
- The panel shows only the game's own localised names, sprites and numbers, so it follows the game's
  language.
- Known gaps: three castable rooms (`Bay_Open_Sea`, `Bay_Treasure_Island`, `Room_Caravan_Spa`) have no
  map piece and get no marker. Island markers show only while the map draws that island. Seven spots
  are still `suspected` in `data/unreachable_spots.json`.
