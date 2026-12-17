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

In-game tests use [SilksongDevTools](https://github.com/LaunchSpark/SilksongDevTools), cloned next to this
repo at `../SilksongDevTools`. It is a separate developer plugin in the `ReelbugFishing` profile: it reads
commands from a file, presses keys, waits, takes screenshots and reports state, so you can test without the
player at the keyboard. **Read `../SilksongDevTools/CLAUDE.md`** for its commands, the map macros, the
player's keyboard bindings and the launch-to-gameplay recipe. While it is installed and enabled, the game
keeps running and reading input with its window in the background.

1. **Start or restart the game** and wait for the channel, building this mod first:
   `./gamecode/.venv/Scripts/python -I ../SilksongDevTools/tools/game_launch.py --restart --build mod/ReelbugFishing.sln`
   `--restart` stops running game processes first; ask the player before stopping a game they are
   playing. A build while the game runs can't replace the locked DLL.
2. **Send commands** and get results back:
   `./gamecode/.venv/Scripts/python -I ../SilksongDevTools/tools/game_cmd.py "key F" "wait 0.5" "state" "shot fishing_on"`

Screenshots go to `<profile>\BepInEx\devtools\<name>.png`; open them with the Read tool. Channel lines also
go to the BepInEx log as `[devtools] ...`. Check the log for `Fishing mode on/off: <cause>`, `S prompt: ...`
and exceptions after a batch.

### Fishing commands

A Debug build of this mod, made while SilksongDevTools is in the profile
(`<profile>\BepInEx\plugins\SilksongDevTools\SilksongDevTools.dll`), adds these through
`mod/ReelbugFishing/Testing/DevToolsBridge.cs`. Release builds, the Thunderstore package among them, leave
them out. Look for `Fishing commands added to Silksong Dev Tools` in the log.

| Command | Effect |
|---|---|
| `state` | The dev tools' state line, plus `fishing=<True/False>` and, while fishing, the marker the cursor is locked on (`lock=<keys>` or `lock=-`). |
| `markers [regex]` | Fishing markers whose spot keys or scene match: keys, group, P(new), dull, badge, GameMap local position. |
| `goto <spot key>` | While fishing: pan the map to that spot's marker and put the cursor on it (the panel opens). |
| `drawn <scene> [y]` | A map room's picture in GameMap local x: renderer bounds, sprite mesh extent, and the x range marker placement treats as drawn at height `y`. |

### Recipes

The mod's fishing toggle is `F`. The map's pin-cycle button ("Super") is the Needolin key, `D`, not `S`.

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
- `[Testing] TestIgnoreCaught = true` makes the mod treat every species as uncaught. It is for testing
  only; tell the player if you leave it on.
- SilksongDevTools can stay installed during development; tell the player it makes the game run in the
  background.
