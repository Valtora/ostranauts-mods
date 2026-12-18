# Tile Counter

> **No longer maintained.** Development stopped in December 2026. Anyone may continue this
> mod under the [MIT licence](../LICENSE): see [Taking over a mod](../README.md#taking-over-a-mod).

A BepInEx code mod for **Ostranauts** that overlays a drag-to-measure tile counter, to help you plan ship builds.

## What it is

Ostranauts has no built-in way to measure a region of the grid while you plan where to build. Tile Counter adds one: a hotkey pauses the game and turns the cursor into a rectangular measuring tool. Drag a box over the grid and it reports the box's dimensions, how many built tiles fall inside it, and its perimeter; SHIFT-drag adds more boxes for irregular rooms. Close it and keep planning while the game stays paused.

It's a **code mod** (a C# plugin loaded by BepInEx), not a data mod — measuring, keybinds, pausing, and custom overlays are runtime behaviours the game's JSON data can't express.

## How to use

1. Press **CTRL+T** (rebindable) in-game. The game pauses and a `TILE COUNTER …` hint appears near the top.
2. **Click-drag** a rectangle over the grid. It snaps to whole tiles and shows a readout by the cursor:

   ```
   7 × 4    ·    19 tiles    ·    perim 22
   ```

   - **W × H** — the rectangle's width × height in tiles. A 1-wide drag gives a pure line length.
   - **tiles** — how many **built** ship tiles are inside the selection. Empty space / open vacuum isn't counted.
   - **perim** — the number of border tiles around the rectangle (`2·(W+H) − 4`; equals `W·H` for a 1-wide line). A 10×10 room reads 36 — the count of edge tiles you'd actually place.

3. **SHIFT-drag** to add more boxes — for L-shaped and irregular rooms. Each committed box shows a small `W×H` tag, and the readout gains a running total (overlapping cells are counted once):

   ```
   box  3 × 2    ·    perim 6
   Σ 3 boxes    ·    41 cells    ·    37 tiles
   ```

4. When you release the mouse, the readout pins itself beside the selection instead of chasing the cursor.
5. **Right-click** clears all boxes without leaving the tool.
6. Press **CTRL+T** again (or **Esc**) to close. The game **stays paused** by default — resume with your normal pause key.

While the overlay is open, the game's own left-click / right-click / Esc actions are **captured** (config-gated), so measuring never selects crew, opens context menus, or opens the game menu. They're restored the moment the overlay closes.

## How it works

The whole tool is one self-contained BepInEx `BaseUnityPlugin` with **no Harmony patches** — it only reads a little game state, so it's about as update-resistant as a code mod gets.

- **Hotkey** — a BepInEx `KeyboardShortcut` config entry, polled in `Update()`. Ignored while the player is typing in a game text field (checked via the same `CrewSim.Typing` flag the game's own commands consult), and ignored outside gameplay (main menu).
- **Pause** — sets the game's `CrewSim.Paused` (via reflection, as it's non-public). Opening pauses; closing leaves it paused unless `UnpauseOnClose` is set.
- **Input capture** — the game routes clicks and Esc through named `InputAction`s (`InputManager.GetCommand("Click"/"RightClick"/"Cancel")` — a public API). While the overlay is open those actions are `Disable()`d and they're `Enable()`d again on close, with re-enable guaranteed from every exit path including plugin unload.
- **Cursor → tile** — the fiddly part. It projects the mouse onto the gameplay plane using the **gameplay camera** (`CrewSim.objInstance.camMain`), *not* Unity's `Camera.main` — the latter is a separate camera with a larger orthographic size that would scale coordinates ~2×. In Ostranauts **1 world unit = 1 tile** (confirmed from `Ship.GetTileIndexAtWorldCoords`, which rounds `(world − shipOrigin) / 1`), so a world coordinate rounds straight to a tile coordinate.
- **Counting built tiles** — the selection's cells are deduplicated into a set (so overlapping boxes count once); each cell is queried with `Ship.GetTileAtWorldCoords1(x, y, includeDocked)` on the selected crew's (or player's) ship and counted if flagged `bShipTile`. Counts are recomputed **only when the selection actually changes** (a drag crossing a tile boundary), not every frame.
- **Overlay** — drawn with Unity IMGUI (`OnGUI`). Boxes are stored in tile coordinates and re-projected every frame, so they stay anchored to the same tiles even if you pan the camera while paused.

## Config

Settings live in `BepInEx/config/com.taylan.ostranauts.tilecounter.cfg` (created on first run):

| Section | Key | Default | Notes |
|---|---|---|---|
| General | `ToggleKey` | `Ctrl + T` | Rebindable. Opening pauses the game. |
| General | `CaptureGameInput` | `true` | Swallow the game's Click/RightClick/Esc while the overlay is open. |
| General | `UnpauseOnClose` | `false` | Un-pause automatically when the overlay closes. |
| Counting | `IncludeDockedShips` | `true` | Also count tiles on docked/connected ships. |
| Counting | `MaxCountArea` | `10000` | If the total selected area exceeds this many cells, the tile count is skipped (dimensions/perimeter still show) to avoid lag. |
| Readout | `ShowCorners` | `false` | Append the current box's tile coordinates to the readout. |

## Known limitations

- **Built-tile counting anchors to your own ship** (selected crew's ship, falling back to the player's), plus docked ships when `IncludeDockedShips` is on. Counting tiles on an *undocked* foreign ship/derelict isn't supported yet. Dimensions and perimeter work anywhere.
- **Rotated ships:** measuring assumes the ship's tile grid is axis-aligned with the world (true for docked/landed/stationary ships — the normal build-planning case). A rotating ship in flight may skew the built-tile count; dimensions still reflect the screen selection.
- With `CaptureGameInput` off, clicks pass through to the game (drags may select crew) and Esc also opens the game menu.

## Build & deploy

Requires the .NET SDK. References the local game + BepInEx DLLs by absolute path (see `TileCounter.csproj`; adjust `GameDir` if your install lives elsewhere).

```powershell
.\deploy.ps1              # build + copy the DLL into BepInEx\plugins\TileCounter
.\deploy.ps1 -Workshop    # also stage the Workshop-upload package into Ostranauts_Data\Mods\TileCounter
```

**The game must be fully closed when deploying** — a running game locks the loaded plugin DLL and the copy will fail.

This is a **code mod** — locally it loads via `BepInEx/plugins/`, not the `Mods/loading_order.json` data-mod list.

## Steam Workshop

Published BepInEx code mods ship as a normal mod folder that carries the DLL in a `BepInEx/plugins/<Name>/` mirror (the Workshop "BepInEx Mod Loader" bridge syncs it on subscribers' machines):

```
Mods/TileCounter/
  mod_info.json
  preview.png
  data/.keep
  BepInEx/plugins/TileCounter/TileCounter.dll
```

To publish or update:

1. Check `strGameVersion` in `mod_info.json` matches the game version on the main menu; bump `strModVersion`.
2. Run `.\deploy.ps1 -Workshop` to stage the package into `Ostranauts_Data\Mods\TileCounter`. This also registers **`"TileCounter|edit"`** in `loading_order.json` — the MODS screen only lists mods present in that file, and the `|edit` marker is what replaces the mod's *Open Folder* button with an **Upload** button (per the official modding guide).
3. Launch the game **with Steam Overlay enabled** → **MODS** → *Tile Counter* → **Upload**.
4. **First upload only:** the game writes `strWorkshopID` into the *staged* `mod_info.json` — copy that ID back into the repo's `mod_info.json` so future uploads update the same Workshop item.
5. On the published Workshop page, use **"Add/Remove Required Items"** (right-hand sidebar) to add the **BepInEx Mod Loader** as a dependency, so Steam prompts subscribers to grab it.

If an upload fails with `k_EResultFileNotFound`, the guide's FAQ lists the usual causes: Workshop agreement not accepted, Steam Overlay disabled, a stale `strWorkshopID`, or a missing/oversized `preview.png`.

Subscribers need the [BepInEx Mod Loader](https://steamcommunity.com/sharedfiles/filedetails/?id=3741030124) Workshop item (the `mod_info.json` notes tell them so, and the Required Items link makes Steam surface it).

**Note:** the MODS screen knows nothing about `BepInEx/plugins/` — a code mod only appears there if it has a `Mods/<Name>/` shell (mod_info + preview + data) registered in `loading_order.json`, like the staged package above. Plugins-only local mods load fine but stay invisible to that screen.

## Version history

- **0.2.0** — SHIFT-drag additive multi-box selection with deduped totals; game input capture while open (no more click-through or Esc-menu); recompute only on selection change (perf); typing + main-menu guards; readout pins beside the box after release; `UnpauseOnClose` and `ShowCorners` options; Workshop packaging (`mod_info.json`, `preview.png`, `deploy.ps1 -Workshop`).
- **0.1.2** — default key ALT+T → CTRL+T (ALT triggers the game's interactable highlight); lower instructions hint; larger, more legible readout.
- **0.1.1** — fixed a 2× measurement error by using the gameplay camera (`camMain`) instead of `Camera.main`.
- **0.1.0** — initial: pause + drag-select overlay, built-tile count, perimeter.
