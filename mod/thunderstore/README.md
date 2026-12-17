# Reelbug Fishing

Catch all 60 reelbugs in the Sea of Sorrow without guesswork. Reelbug Fishing adds a fishing mode to the
zoomed-in map: every body of water where something bites gets a marker. Move the cursor onto one to see
which reelbugs live there and the chance of each.

| The game's map | With fishing mode on |
| --- | --- |
| ![The zoomed-in map with the game's own pins](https://raw.githubusercontent.com/LaunchSpark/ReelbugPathing/main/docs/screenshots/map-pins.png) | ![The same view in fishing mode, with a marker on every fishing spot and the odds panel open](https://raw.githubusercontent.com/LaunchSpark/ReelbugPathing/main/docs/screenshots/map-fishing.png) |

## How to use it

- Open the map and zoom in, then press **F** to turn fishing mode on or off. The map's pin-cycle button
  steps through it too (None, Fishing, then Pins and key). On keyboard that's the Needolin key, D by default.
- Fishing mode hides the map pins and puts a marker on each fishing spot. Move the cursor onto a marker
  to open its panel.
- Back, the map key or zooming out leaves fishing mode, and your pins come back as they were.

## Reading the panel

![The odds panel for a Shellwood pool](https://raw.githubusercontent.com/LaunchSpark/ReelbugPathing/main/docs/screenshots/panel-shellwood.png)

- **Title:** the area, with a water or lava icon.
- **Pink orb and percentage:** the chance that your next catch is a species you haven't caught yet, with
  the best lure you own.
- **Bench and number:** `∞` means the water never runs out. `~19` means about 19 bites before you have to
  rest at a bench to refill it.
- **Rows:** each reelbug with its chance per catch. A pink dot marks a species you still need. Caught
  species are dimmed. The row without a name is junk: rosaries, shards and the like.
- A one-off item that can be fished up only once shows as the last row, with its chance on each cast.
- Where the Lifeblood lure catches something, a second section under the lure's icon shows its odds.
  `×3.0` means it takes about three rolls per catch.

A marker turns dull once nothing new is left there for the lures you own. If a lure you don't own yet
would catch something new, the dull marker carries that lure's icon.

The panel uses only the game's own names, icons and numbers, so it follows your game language.

## Good to know

- The mod only reads your game. It never writes your save.
- The odds come from the game's own catch tables and roll code.
- After a game update the catch tables can change. If they no longer match the mod's data, the panel shows
  a "!" until the mod is updated.

## Known gaps

- Three fishable rooms have no room on the map, so they get no marker: the open sea, the treasure island
  and the flea caravan's spa.
- The map shows the islands only while you are on one. Island markers appear then, and only for the island
  you are on.
- Seven lava spots that may be unreachable still show markers until someone checks them in game.
- Verdania has no markers: a special interaction there makes the reelbugs disappear. Cloverleaf can still
  be caught at the Memorium pool.

## Configuration

`BepInEx/config/launchspark.reelbugfishing.cfg`, or your mod manager's config editor:

| Key | Default | Effect |
| --- | --- | --- |
| `Enabled` | true | Turn the mod on or off. |
| `ToggleKey` | F | Keyboard key that toggles fishing mode in the zoomed-in map. |
| `AddToSuperCycle` | true | Add Fishing to the map's pin cycle. |

## Source and issues

[github.com/LaunchSpark/ReelbugPathing](https://github.com/LaunchSpark/ReelbugPathing). MIT licence.
