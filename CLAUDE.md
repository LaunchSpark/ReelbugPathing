# ReelbugPathing: notes for agents

Tools and a BepInEx mod for catching all 60 reelbug species in Hollow Knight: Silksong (Sea of
Sorrow). Design: `docs/design.md`; mechanics: `docs/reelbug-mechanics.md`;
mod build and setup: `mod/README.md`.

## Rules

- `gamecode/` (copied game DLLs, decompiled source, decoded FSMs, save backups) is git-ignored. Never
  commit it.
- The mod never writes player data. Read saves only from a copy. In-game tests that change the save
  (placing a map marker, buying, picking up) must be undone in the same session, or not done.
- SilkFishing (another reelbug mod, no licence): learn from it, never copy its code or data. Write
  against our own decompile in `gamecode/decompiled`.
- No new player-facing text: the mod shows only the game's own localised strings, numbers and game
  sprites. Log lines and config descriptions may be English.
- Python: `./gamecode/.venv/Scripts/python -I ...` from the repo root (Git Bash). Print ASCII only.
- No AI attribution: commit messages and PR descriptions carry no `Co-Authored-By` trailer and no "Generated with" line.

## Build and test

```bash
dotnet test mod/ReelbugFishing.Core.Tests           # odds engine and panel model (no game needed)
./gamecode/.venv/Scripts/python -m pytest tools/tests -q
./gamecode/.venv/Scripts/python -I tools/check_data.py data/reelbug_data.json
dotnet build mod/ReelbugFishing.sln                 # also copies the DLLs into the mod profile
```

The build copies the plugin into the Thunderstore profile `ReelbugFishing`
(`%APPDATA%\Thunderstore Mod Manager\DataFolder\HollowKnightSilksong\profiles\ReelbugFishing`). While
the game runs, the DLL is locked: the copy warns and the running game keeps the old version.
Restart the game to load a new build.

Logs: `<profile>\BepInEx\LogOutput.log`. Config: `<profile>\BepInEx\config\launchspark.reelbugfishing.cfg`.

## Driving the game yourself

The plugin has a developer-only test channel: config `[Testing] DebugCommands = true` (default false).
While it is on, the game keeps running and reading input with its window in the background, so you
can test without the player at the keyboard. Code: `mod/ReelbugFishing/Testing/DebugCommands.cs`.

1. **Start or restart the game** with the profile and wait for the channel:
   `./gamecode/.venv/Scripts/python -I tools/game_launch.py --restart --build`
   `--restart` stops running game processes first; ask the player before stopping a game they are
   playing. `--build` builds and deploys the mod after the game has stopped. A build while the game
   runs can't replace the locked DLL.
2. **Send commands** and get results back:
   `./gamecode/.venv/Scripts/python -I tools/game_cmd.py "key F" "wait 0.5" "state" "shot fishing_on"`

Commands, one per argument:

| Command | Effect |
|---|---|
| `key <Key> [frames]` | Press and release a key (Unity Input System `Key` name: `Z`, `F`, `D`, `M`, `I`, `Escape`, `UpArrow` ...). Held for 3 frames by default. |
| `hold <Key> <seconds>` | Hold a key down. |
| `wait <seconds>` | Wait, in real time. |
| `until <text> [seconds]` | Wait until the `state` line contains the text (default timeout 30 s); writes `UNTIL ok` or `UNTIL TIMEOUT`. |
| `shot <name>` | Screenshot to `<profile>\BepInEx\reelbug_debug\<name>.png`. Open it with the Read tool to see it. |
| `state` | One line: game state, UI state (`ui=<UIState>/<MainMenuState>`), scene, map pane (zoomed, zooming, map FSM state), pin state (0 PinsAndKey, 1 Pins, 2 None), pins shown, fishing mode, and while fishing the marker the cursor is locked on (`lock=<keys>` or `lock=-`). |
| `markers [regex]` | Fishing markers whose spot keys or scene match: keys, group, P(new), dull, badge, GameMap local position. |
| `goto <spot key>` | While fishing: pan the map to that spot's marker and put the cursor on it (the panel opens). |
| `mapview <zone> <scene> <x> <y> <sceneW> <sceneH>` | Open the zoomed map (from gameplay too: presses `M`, then `Z`) and centre it on that scene position, as far as the map's bounds allow. Use the `view` macro below. |
| `mapmark <zone> <scene> <x> <y> <sceneW> <sceneH> <type>` | Open the zoomed map and the marker menu as needed, put the placement cursor on that scene position and run the game's own place-marker action with marker type `type` (0-4, 9 each); a marker menu it opened is closed again. Refuses if a marker is already there (Submit on a marker removes it). **Writes the save**: only when the player asks. Use the `mark` macro below. |
| `mapunmark <zone> <scene> <x> <y> <sceneW> <sceneH>` | Remove the placed marker at that scene position with the game's own remove action. **Writes the save.** Use the `unmark` macro below. |
| `mapmarks` | List the placed map markers per type, in GameMap local positions. |
| `text <name> [n]` | TextMeshPro objects with that name (`_` for spaces): text, size, colour, bounds, renderer state. |
| `items <regex>` | Loaded CollectableItems, ToolItems and Journal records: asset name, localised name, icon. |
| `glyphs <name> [chars]` | Which characters the named text objects' fonts can draw. |
| `pd <field> ...` | Read PlayerData fields (read only). |
| `sprites <regex\|tex=regex> [max]` | List loaded sprites by name (or texture name). |
| `sheet <regex> <name> [max]` | Contact sheet of matching sprites to `<name>.png`, with `CELL` lines naming each cell. |
| `tree <name> [depth]` | Dump a loaded GameObject's children: layer, position, components, sprite and sorting. |
| `cams` | List cameras with culling masks and render targets. |
| `used <ComponentType>` | Count the sprites used by loaded components of that type. |
| `lang [code]` | Print the game language and the available codes; with a code (`DE`, `JA` ...) switch to it. The game remembers the switch: switch back (`lang EN`) in the same session. |
| `echo <text>` | Write a marker line to the output. |

`game_cmd.py` prints the batch's output and returns at its `END` line. Everything also goes to the
BepInEx log as `[debug] ...`. Check the log for `Fishing mode on/off: <cause>`, `S prompt: ...` and
exceptions after a batch.

**Map macros.** `game_cmd.py` expands these before sending, with the scene table
`gamecode/scan/scene_table.json` (build it once, and after a game patch, with
`./gamecode/.venv/Scripts/python -I tools/scene_table.py`). Scene names in any case; `x y` are the
scene's own world coordinates (a Transform's position, or `pos` in `gamecode/scan/sources.json`):

| Macro | Becomes |
|---|---|
| `view <scene> [x y]` | `mapview`; without `x y`, the room's centre. |
| `mark <scene> <x> <y> [type]` | `mapmark`, type 0 by default. Writes the save. |
| `unmark <scene> <x> <y>` | `mapunmark`. Writes the save. |

`--scenes <regex>` lists matching scenes with size and zone, without the game:
`./gamecode/.venv/Scripts/python -I tools/game_cmd.py "view Peak_01 84.4 192.7" "shot peak"`.
A test that marks must `unmark` the same spot before it ends.

### The player's keyboard bindings

From `HKCU\Software\Team Cherry\Hollow Knight Silksong` (the `Key*` values): jump/confirm `Z`, attack `X`,
dash `C`, Silk skill `A`, Clawline `S`, Needolin `D`, Quick Cast `F`, Quick Map `Tab`, inventory `I`,
map `M`, tools `Q`, journal `J`, quests `T`, arrows to move. In menus, Confirm is `Z` and Back is
`Escape` (attack and Silk skill also count as Back). The map's pin-cycle button ("Super") is the
Needolin key, `D`, not `S`. The mod's fishing toggle is `F`.

### Recipes

Launch to gameplay (about 35 s in all, 20 s of it intro screens). Wait for the menu with `until`:
`game=MAIN_MENU` is already true during the intro screens, and presses made before the menu has faded
in are lost. The profile screen does not always highlight the slot you want: test on **save slot 1**
(the player's main save; slot 2 is a fresh file). Stop at `/SAVE_PROFILES`, take a `shot`, and press
`LeftArrow`/`RightArrow` until slot 1 is highlighted (the selected card has the arrows beside it)
before the second `key Z`.

```
until ui=MAIN_MENU_HOME/MAIN_MENU 90 / wait 3 / key Z / until /SAVE_PROFILES 10 / wait 2 / key Z / until game=PLAYING 60 / wait 2 / state
```

Zoomed map and fishing mode:

```
key M / wait 2 / key Z / wait 1.5 / state      -> fsm=Zoomed In
key F / wait 0.5 / state                       -> fishing=True, pinsShown=0
key Escape / wait 0.8 / state                  -> fishing=False, still zoomed
key D / wait 0.6 / state                       -> one step of the pin cycle
key I / wait 1.5 / state                       -> zooms out, ends fishing mode
key Escape / wait 1.5 / state                  -> map pane closed
```

Separate the commands as separate arguments to `game_cmd.py`; the `/` above is only for reading.
Take a `shot` whenever the result is visual, and look at it before you report success.

### When you finish

- Leave the game where the player can pick it up, or say what state it is in.
- `TestIgnoreCaught = true` (same config section) makes the mod treat every species as uncaught. It
  is for testing only; tell the player if you leave it on.
- `DebugCommands` can stay on during development; tell the player it makes the game run in the
  background.
