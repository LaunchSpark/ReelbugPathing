# ReelbugPathing

Tools and a BepInEx mod for catching all 60 reelbug species in Hollow Knight: Silksong (Sea of Sorrow).

The mod, **Reelbug Fishing**, adds a fishing mode to the zoomed-in inventory map. Every body of water
where something bites gets a marker. Move the cursor onto one to see which reelbugs live there and the
chance of each.

| The game's map | With fishing mode on (F) |
| --- | --- |
| ![The zoomed-in map with the game's own pins](docs/screenshots/map-pins.png) | ![The same view in fishing mode: a marker on every fishing spot and the odds panel for the spot under the cursor](docs/screenshots/map-fishing.png) |

## Reading the panel

![The odds panel for a Shellwood pool](docs/screenshots/panel-shellwood.png)

- **Title:** the area, with a water or lava icon.
- **Pink orb and percentage:** the chance that your next catch is a species you haven't caught yet,
  with the best lure you own.
- **Bench and number:** `∞` means the water never runs out. `~19` means about 19 bites before you have
  to rest at a bench to refill it.
- **Rows:** each reelbug with its chance per catch. A pink dot marks a species you still need. Caught
  species are dimmed. The row without a name is junk: rosaries, shards and the like.

Some spots have more:

| Lava, and a one-off item | The Lifeblood lure |
| --- | --- |
| ![A lava pool in Far Fields with a Beast Shard row at 20%](docs/screenshots/panel-lava.png) | ![A Drowned Depths pool with a second section for the Lifeblood lure](docs/screenshots/panel-lifeblood.png) |
| The last row is an item that can be fished up only once, with its chance on each cast until you get it. | A second section, under the lure's icon, shows what the Lifeblood lure catches. `×3.0` means it takes about three rolls per catch, because the lure re-rolls anything it doesn't attract. |

A marker turns dull once nothing new is left there for the lures you own. If a lure you don't own yet
would catch something new, the dull marker carries that lure's icon as a badge.

The mod shows only the game's own names, icons and numbers, so the panel follows the game's language:

![The lava panel in German](docs/screenshots/panel-german.png)

The odds come from the game's own catch tables and roll code, and match the Python reference
(`tools/pool_odds.py`) for every pool and lure. The mod only reads your game: it never writes your
save.

## Install and build

See [mod/README.md](mod/README.md): profile setup in Thunderstore Mod Manager, building, the config
keys, and re-exporting the data after a game patch.

## Known gaps

- Three fishable rooms have no room on the map, so they get no marker: the open sea, the treasure
  island and the flea caravan's spa.
- The map shows the islands only while you are on one. Island markers appear then, and only for the
  island you are on.
- Seven lava spots that may be unreachable still show markers until someone checks them in game:
  `Bone_East_LavaChallenge` (two), `Dock_03d`, `Dock_05`, `Dock_08`, `Dock_09` and `Weave_08`.
- Verdania has no markers: a special interaction there makes the reelbugs disappear. Cloverleaf can
  still be caught at the Memorium pool.

## What else is here

| Path | What it is |
| --- | --- |
| `mod/` | The BepInEx plugin (`ReelbugFishing`), its Unity-free odds and view library (`ReelbugFishing.Core`) and that library's tests |
| `tools/` | The Python data pipeline: scan the game's scenes, extract the catch tables, check them, export the mod's snapshot. Also `pool_odds.py`, the reference odds model, which ranks pools from a save file |
| `tools/tests/` | pytest tests for the pipeline and the odds model |
| `data/` | The extracted catch data, plus two hand-kept lists: unreachable spots and spots that change with game state |
| `docs/` | [How the catch works](docs/reelbug-mechanics.md) (with a table of every script) and [the fishing mode's design](docs/design.md) |

The research scripts used to work out the mechanics, and the test driver that plays the game for
in-game checks, are in [SilksongDevTools](https://github.com/LaunchSpark/SilksongDevTools).

The game's files, the decompiled source and the Python environment live in the git-ignored
`gamecode/` folder and are never committed.
