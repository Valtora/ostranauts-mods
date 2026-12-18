# Conduit Toggle

> **No longer maintained.** Development stopped in December 2026. Anyone may continue this
> mod under the [MIT licence](../LICENSE): see [Taking over a mod](../README.md#taking-over-a-mod).

Show/hide installed power conduits with one key. Press **CTRL+H** (rebindable) and every
installed conduit on every loaded ship disappears; press it again and they're back. The hidden
state *sticks* — across Vizor preset switches, ship docking/loading, and full game restarts —
and conduits automatically reveal themselves while the PowerViz overlay is up, then hide again
when you close it.

A **BepInEx code mod** (no data overrides). Requires the BepInEx Mod Loader.

Published on the [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3757480894) (2026-07-04).

## Why

Conduits are always rendered and they make an otherwise tidy deck look like a cable salad. The
vanilla game *does* have a hide switch — PDA → VIZOR app → **CEILING** checkbox ("Shows ceiling
mounted objects such as conduits") — but it's buried in the PDA, every Vizor preset switch turns
it back on, newly loaded ships and freshly installed conduits reappear, and nothing survives a
save/load. This mod turns that mechanism into a first-class, persistent toggle.

## How to use

| Action | Effect |
|---|---|
| **CTRL+H** | Toggle conduits hidden/shown (a "Conduits hidden/shown." line lands in the message log) |
| Vizor **CEILING** checkbox | Still works — clicking it does the same thing as the hotkey, and the checkbox always displays the real state |
| PowerViz overlay on | Power indicator lines draw as normal over the hidden conduits (they're independent objects); sprites stay hidden unless `Reveal During PowerViz` is enabled |

Notes:

- Only **installed** conduits are affected. Loose conduits (floor clutter, cargo, salvage) stay
  visible — you still need to find them.
- **Hidden conduits can't be clicked or targeted** (off-screen render layer, exactly like the
  vanilla Vizor toggle). This is a feature: uninstalling walls and floors no longer click-fights
  the conduit sharing the tile. Tap CTRL+H when you want to work on the conduits themselves.
- Uninstalling a conduit while hidden releases it back to visibility as a loose item — you'll
  never end up with invisible floor loot (a quirk the vanilla toggle can cause).
- **Overhead lights stay visible.** Since Ostranauts 1.1.0.0 the overhead lights count as ceiling
  objects, so the vanilla CEILING checkbox hides them along with the conduits. The hotkey hides
  conduits only. A CEILING click still hides the lights through vanilla, and showing the ceiling
  again, by hotkey or checkbox, brings them back.
- **Reactors stay visible.** Core data tags a reactor in battery mode as a power conduit, which is
  enough for the vanilla CEILING checkbox to hide the reactor core; this mod excludes it and puts
  it back if vanilla hid it.
- The PowerViz moving-lines overlay draws independently of the sprites, so power status stays
  fully readable over a clean deck — field-confirmed on ships and docked stations.

## Configuration

`BepInEx/config/com.taylan.ostranauts.conduittoggle.cfg` (created on first launch):

| Setting | Default | Meaning |
|---|---|---|
| `Toggle Key` | `H + LeftControl` | The hotkey. Avoid ALT combos — ALT is the game's interactable-highlight overlay. |
| `Conduits Hidden` | `false` | The current state. Updated automatically on toggle; this is what makes hiding persist across sessions. |
| `Reveal During PowerViz` | `false` | Auto-show conduit *sprites* while the PowerViz overlay is active. Off by default — the indicator lines render regardless, which keeps the deck clean while still showing power status. |
| `Announce In Message Log` | `true` | Post "Conduits hidden/shown." to the crew message log on toggle. |
| `Sweep Interval Seconds` | `1.0` | How often the background sweep re-asserts the hidden state. |
| `Exclude Conditions` | `IsShipSpecialItem,IsPowerGen,IsCategoryFusionParts` | Conditions that disqualify a `TIsCeiling` match from being hidden, comma-separated. Keeps battery-mode reactors visible (see **Exclusions** below). Empty the value to hide every installed power conduit the trigger matches, battery-mode reactors included. |

## How it works

The game's own `PDAVisualisers.ToggleCeiling` hides "ceiling" objects by moving every CondOwner
matching the `TIsCeiling` cond trigger onto the **"Ship Offscreen"** render layer. In core data
`TIsCeiling` is `IsCeiling` OR `TIsConduit00Installed` (`IsPowerConduit` + `IsInstalled`). Up to
1.0.1.x nothing in core carried `IsCeiling`. Ostranauts 1.1.0.0 puts it on the overhead lights
(`ItmLitCeiling1x1*`), loose forms included, so the trigger now matches installed conduits,
overhead lights wherever they are, and anything else tagged `IsPowerConduit` (see **Exclusions**
below). This mod drives the very same mechanism, for the installed conduits among those matches
only (`IsPowerConduit` + `IsInstalled`, since v0.1.4):

- **Hotkey + sweep (the core, no Harmony needed):** on toggle, and then roughly once a second
  while hidden, the plugin walks `CrewSim.GetAllLoadedShips()` → `Ship.GetCOs(TIsCeiling, …)`
  and pins the installed conduits among the matches to the off-screen layer (or restores them;
  showing also restores any other ceiling object a vanilla CEILING click hid). The sweep is what makes
  the state stick through ship loads, new installs, and anything else that re-shows conduits.
  It also releases objects that stopped matching (uninstalled conduits) and is a no-op while
  conduits are shown.
- **Harmony patches (polish only, the mod survives their failure):**
  - A depth flag around the Vizor preset methods (`PresetDefault`, `PresetPower`, …,
    `ResolveCustomInfo`) classifies calls to `ToggleCeiling` as *programmatic* — every stock
    preset has "ceiling on" baked in, and those must not clobber your choice — versus *direct
    checkbox clicks*, which are adopted as if you'd pressed the hotkey.
  - `CrewSim.SetToggleWithoutNotify` keeps the CEILING checkbox displaying the real state.
- **PowerViz auto-reveal (opt-in):** when `Reveal During PowerViz` is enabled, the plugin polls
  the public `CrewSim.PowerVizVisible` flag and temporarily lifts the hiding while it's true (the
  Power *preset* also flips this flag, so both paths are covered). Off by default — the power
  indicator lines are independent `VectorLine` objects on the world-GUI canvas, so they render
  over hidden conduits anyway.
- The game plays along: `CondOwner.Highlight` (the ALT overlay) explicitly skips objects on the
  "Ship Offscreen" layer, so nothing fights over the hidden conduits.

**Exclusions.** Core data hangs `IsPowerConduit` on all three battery-mode reactors
(`ItmFusionReactorCore01Batt`, `ItmReactorIC02Batt`, `ItmReactorIC03Batt`), so `TIsCeiling` starts
matching a reactor the moment its power bus is switched to battery, and the reactor core goes
invisible along with the cabling. Vanilla's own CEILING checkbox has the same flaw. The sweep
therefore skips any match carrying one of the `Exclude Conditions` (no conduit carries any of the
defaults) and returns such objects to the visible layer whichever way the toggle is set, which
also undoes a vanilla CEILING click that hid one.

## Repo layout

```
ConduitToggle/
  mod_info.json            Mods-screen metadata / Workshop upload vehicle (strNotes = item description)
  WORKSHOP.bbcode          editable source of the Workshop description (BBCode)
  preview.png              Workshop cover (generated, uses the game's conduit sprite)
  data/                    empty stub (this mod overrides no data)
  plugin/
    ConduitToggle.csproj   netstandard2.1, references game + BepInEx assemblies in place
    src/ConduitTogglePlugin.cs
  tools/
    make_preview.py        regenerates preview.png (PIL; deterministic)
    sync_description.py    copies WORKSHOP.bbcode into mod_info.json strNotes
    source/                vendored copy of ItmConduit02Loose.png (game asset)
  deploy.ps1               thin shim -> ..\..\ModTools\deploy.ps1 (central deploy tool)
```

After editing `WORKSHOP.bbcode`, run `python tools/sync_description.py` and redeploy so the
staged `mod_info.json` (what the in-game uploader actually reads) carries the new text.

## Build, deploy, test

Deployment goes through the workspace's central tool (`..\..\ModTools\deploy.ps1`) via the thin
shim in this repo — see `ModTools\README.md` for the full pipeline and its safety rails
(game-running gate, strict JSON validation, `loading_order.json` ritual, `strWorkshopID` rescue):

```powershell
.\deploy.ps1             # build, validate, sync shell, deploy DLL, register ConduitToggle|edit
.\deploy.ps1 -Workshop   # + stage the Workshop upload bundle (DLL under the Mods shell)
.\deploy.ps1 -Status     # report table: build/DLL/shell/registration/Workshop state
.\deploy.ps1 -DryRun     # print planned actions, write nothing
.\deploy.ps1 -Undeploy   # clean removal (shell + DLL + loading_order entry)
```

Then launch the game, load a ship, and press CTRL+H. Things worth checking after a game update:
toggle works, preset switches don't un-hide, docking/loading a ship keeps them hidden, PowerViz
reveal, uninstalling a hidden conduit leaves a visible loose item.

The DLL loads from `BepInEx\plugins` regardless of `loading_order.json`. The `Mods\ConduitToggle`
shell is metadata only — but the **MODS screen only lists mods registered in
`loading_order.json`**, so the deploy registers a `ConduitToggle|edit` entry (the `|edit` marker
is what listed code-mod shells use; it doubles as the Upload hook for Workshop publishing). The
entry loads no data (`data/` is empty) and its position in the load order is irrelevant.

## Compatibility

- Uses the game's own hide mechanism and current data definitions; no core files are modified.
- Anything else that moves conduits onto/off the "Ship Offscreen" layer (including the vanilla
  Vizor) is tolerated — the sweep re-asserts your choice within a second, and direct CEILING
  clicks are treated as intentional.
- If a game update renames the Vizor internals, the Harmony polish deactivates with a log
  warning but the hotkey + sweep keep working. If `TIsCeiling` itself changes, the mod still hides
  only the installed power conduits among its matches, less anything on the `Exclude Conditions`
  list. Until v0.1.3 it hid every match, which on 1.1.0.0 took the overhead lights with it.
- Conduits added by other mods are hidden too, as long as they carry `IsPowerConduit` +
  `IsInstalled` and none of the `Exclude Conditions`.
