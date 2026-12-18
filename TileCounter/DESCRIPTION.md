# Tile Counter

**Measure your ship builds.** Press **CTRL+T** to pause the game and open a tile-measuring overlay — drag a box over the grid and instantly see how big that room really is, how many floor plates you still need, and how long that hull run is.

> ⚠️ **Requires the [BepInEx Mod Loader](https://steamcommunity.com/sharedfiles/filedetails/?id=3741030124)** (free, on the Workshop). Subscribe to it and complete its one-time setup first, or this mod will not load.

---

## Why

Ostranauts gives you no way to measure the grid while planning a build. Counting tiles by squinting at the screen stops being fun around the third fuel tank. Tile Counter turns the cursor into a measuring tool: the game pauses while you plan, and every drag reads out exact tile math.

## Features

- **Drag to measure** — the box snaps to tiles and shows **width × height**, **built-tile count**, and **perimeter**. A 1-wide drag gives a pure line length.
- **SHIFT-drag adds more boxes** — measure L-shaped and irregular rooms with a running total. Overlapping cells are counted once, so totals stay honest.
- **Counts only what's built** — empty space and open vacuum aren't counted, so you can see at a glance how many plates a plan still needs.
- **Pauses while you plan** — opening the tool pauses the game; closing leaves it paused so you can keep thinking (configurable).
- **Stays out of the game's way** — while the overlay is open, clicks and Esc are captured, so measuring never selects crew, opens context menus, or pops the game menu (configurable).
- **Readout that behaves** — follows the cursor while dragging, then pins itself beside the selection when you release.

## Controls

| Input | Action |
|---|---|
| **CTRL+T** | Open / close the overlay (rebindable; opening pauses the game) |
| **Click-drag** | Measure a rectangle |
| **SHIFT + drag** | Add another box to the running total |
| **Right-click** | Clear the selection |
| **Esc** | Close the overlay (game stays paused) |

Example readout:

```
box  3 × 2    ·    perim 6
Σ 3 boxes    ·    41 cells    ·    37 tiles
```

## Configuration

Settings live in `BepInEx/config/com.taylan.ostranauts.tilecounter.cfg` (created on first run):

| Setting | Default | What it does |
|---|---|---|
| `ToggleKey` | `Ctrl + T` | The overlay hotkey |
| `CaptureGameInput` | on | Swallow game clicks/Esc while the overlay is open |
| `UnpauseOnClose` | off | Un-pause automatically when the overlay closes |
| `IncludeDockedShips` | on | Count tiles on docked/connected ships too |
| `MaxCountArea` | 10000 | Skip the tile count above this many selected cells (anti-lag) |
| `ShowCorners` | off | Append tile coordinates to the readout |

## Requirements & compatibility

- **[BepInEx Mod Loader](https://steamcommunity.com/sharedfiles/filedetails/?id=3741030124) is required** — it's listed as a required item; subscribe and run its one-time setup before using this mod.
- **No Harmony patches, no save data** — the mod only reads game state and draws an overlay. Safe to add or remove mid-playthrough; uninstalling changes nothing in your saves.
- Built against game version **0.15.1.0**.

## Notes

- Built-tile counting anchors to your own ship (plus docked ships). Measuring dimensions works anywhere, including over derelicts.
- Measuring assumes the ship grid is axis-aligned (docked/landed/stationary — the normal planning case); a ship rotating in flight may skew the built-tile count.
