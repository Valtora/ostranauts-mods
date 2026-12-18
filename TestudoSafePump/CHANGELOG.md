# Changelog

All notable changes to Testudo Safe Pump are documented here. Format loosely follows
[Keep a Changelog](https://keepachangelog.com/); versions are the mod's `strModVersion`
(and the plugin's `[BepInPlugin]` version, single-sourced from `Plugin.PluginVersion`).

## [0.3.7] - 2026-11-16

Ready for Ostranauts **1.1.0.0** (`public_test`), and still runs on 1.0.1.5. Neither fault was
reported by a player; both came to light in the review against the 1.1.0.0 beta.

### Fixed
- **Job speed follows vanilla.** How fast an install, uninstall, repair, restore or dismantle job
  advances is the loot its installable names in `strAllowLootCTsThem`, not `fDuration`. 1.1.0.0 made
  all work faster by moving every vanilla installable onto faster loots and keeping the old ones
  defined: `AirPump02Install` went from `CONDInstallProgressx5` to `CONDInstallProgressx25`, uninstall
  and repair the same way, undamage from `CONDUndamageProgress` to `CONDUndamageProgressx5`, and
  dismantle from `CONDDismantleProgress` to `CONDDismantleProgressx5`. The cabinet still named the old
  loots, so on 1.1.0.0 it took five times as long to work on as the air pump it was modelled on.
  Naming the new loots in data would stall every job on 1.0.1.5, where they appear not to exist
  (`DataHandler.GetLoot` returns an empty loot for an unknown name). So the ten installables now name
  five loots this mod owns (`CONDSafePumpTestudo{Install,Uninstall,Repair,Undamage,Dismantle}Progress`),
  shipped at the pre-1.1 rates, and the new `JobSpeed` gives each one the `aCOs` of the loot its
  `AirPump02` counterpart names on the running game, on every `LoadComplete`. ShipsWater 0.16.11 does
  the same against `Fridge01`.
- **The fill counts every gas in the bottle.** The target was 99% of the bottle's maximum pressure,
  but what was already inside was measured as `StatGasMolO2` alone, while the bottle bursts on total
  pressure. A bottle holding other gas, such as room air from a part-fill on a vanilla pump, was
  filled with that gas on top of a 99% oxygen charge. A 99% charge of the 20,684 kPa bottle sits
  about 357 kPa (0.44 mol at 293 K) below the `StatGasPressureMax + 150` differential that bursts it,
  plus whatever the room outside contributes, so a little foreign gas was enough. The amount already present is now the larger of the oxygen and the
  total moles read back from `StatGasPressure` (`P * V / (R * T)`, with the same `R` the game's
  `GasContainer` uses). Only oxygen is ever added. 1.1.0.0 puts O2 Bottles in the new Respirator
  Suits, so more bottles now pass through a suit before reaching the cabinet.

## [0.3.6] - 2026-11-09

Fixes a report from **gayonne** (Steam) that derelicts they had already looted grew a Safe Pump
back on every visit, installed with an O2 Canister on it, worn and filled exactly like the one they
had taken home.

### Fixed
- **A derelict rolls for a Safe Pump once, on its first load.** `DerelictSpawn` is a postfix on
  `Ship.InitShip`, which fires on every load-state change, and the only guard against a second spawn
  was `ShipHasCond(ship, "IsSafePumpTestudo")`. Uninstalling the cabinet and carrying it off cleared
  that, so the next full load of the wreck passed the guard, won the same deterministic roll and
  rebuilt the cabinet from the same seed: same spot, same wear, same canister fill. The roll is now
  gated on the game's own first-load flag, `Ship.bPrefill`. The game sets it when it mints a ship
  from a template, writes it to the ship's JSON, and clears it in the `InitShip` call that runs the
  derelict's `BreakIn`. A prefix records the flag and the postfix spawns only when it went in set
  and came out cleared. Checked against the decompiled 1.0.1.10 `Ship` and against save data, where
  a ship's `bPrefill` is `true` until its first load and `false` in every save after it.

  Existing saves need no migration. Every derelict already visited has `bPrefill` false and never
  spawns again. Cabinets and canisters that already respawned are ordinary items and stay put.
- `bPrefill` is private, and is read through `AccessTools.FieldRefAccess` instead of Harmony's
  `___bPrefill` injection. Injection is resolved when the patch is applied, so a rename in a game
  update would have failed the plugin's patching. A rename now switches salvage off with an error
  in the BepInEx log, and never falls back to the old guard.

### Notes
- Built against 1.0.1.10 (`public_test`). The DLL's references into `Assembly-CSharp` are the same
  46 as 0.3.5's, so it binds wherever 0.3.5 did, and `strGameVersion` stays 1.0.1.5.

## [0.3.5] - 2026-10-16

### Fixed
- **The plugin switches itself off when its data pack is missing.** `DataHandler.GetCondTrigger`
  returns the `Blank` trigger for a name it does not have, and `Blank` matches every object, so with
  the data missing `SafePump.Run` treated every top-level object on the player ship as a cabinet.
  `SelfHeal` then attached a `Power` ticker to each and cleared `IsSignalOff` on any without signal
  wiring, and both persist in the save. `KioskStock` also added a pool entry for an item that did not
  exist, and `DerelictSpawn` tried to spawn one. New `ModData` checks on each `LoadComplete` that the
  cabinet's trigger (`TIsSafePumpTestudoInstalled`) and item (`ItmSafePumpTestudo`) loaded, logs an
  error if not, and gates the fill tick, the kiosk stock and the derelict spawn on it.
  `ModData.Trigger` replaces both `GetCondTrigger` calls and returns null for an unloaded name.
  Found while fixing the same fault in Ship's Water v0.16.7; no player reports.

## [0.3.4] - 2026-10-12

Ready for Ostranauts **1.0.1.6** (public_test), and still runs on 1.0.1.5.

### Fixed
- **The power self-repair works on 1.0.1.6.** That build changed `DataHandler.GetTicker(string)` to
  `GetTicker(string strName, CondOwner co)`, which stamps the clone's `fEpochStart` from that owner's
  clock. The 0.3.3 DLL would throw `MissingMethodException` in `SafePump.EnsurePowerTicker`. The
  per-cabinet try/catch contained it, but that cabinet lost both the Power-ticker repair and the stuck
  `IsSignalOff` repair, because the healed flag is set before the call. `GetTicker` is now resolved by
  reflection, preferring `(string, CondOwner)`.

### Changed
- `strGameVersion` 1.0.1.3 -> 1.0.1.5.

## [0.3.3] - 2026-09-15

Hotfix for Ostranauts **1.0.1.3**.

### Fixed
- **The plugin works again on 1.0.1.3.** The update changed `DataHandler.GetCondTrigger(string)` to
  `GetCondTrigger(string strName, bool bClone = true)`. The optional parameter keeps the source compiling,
  but the 0.3.2 DLL referenced the one-argument signature and threw `MissingMethodException` wherever it
  was called. Rebuilt against 1.0.1.3 with no source change; `bClone = true` reproduces the old
  always-clone behaviour. The exception is raised when the calling method is JIT-compiled, so it escapes
  that method's own try/catch and surfaces in its caller.

### Changed
- `strGameVersion` 1.0.0.9 -> 1.0.1.3.

## [0.3.2] - 2026-08-13

Fixes a report from **Sniperlink02** (Steam) that a damaged cabinet salvaged from a derelict had no
repair option once it was uninstalled and carried off.

### Fixed
- **A damaged, uninstalled cabinet can now be repaired.** `installables_testudo.json` gains
  `SafePumpTestudoDmgLooseRepair` (`ItmSafePumpTestudoDmgLoose` -> `ItmSafePumpTestudoLoose`), the
  loose counterpart of `SafePumpTestudoDmgRepair`, with the same recipe and tools. Repair actions bind
  to a single condowner through `strActionCO`, so with only the installed entry present the loose
  damaged form had no repair action attached to it at all, despite its own description telling the
  player to "Repair it, then install it". Vanilla ships both halves for the air pump
  (`AirPump02DmgRepair` and `AirPump02DmgLooseRepair`); we had only ported the first.

  The only source of a damaged loose cabinet is uninstalling a salvaged damaged one, which is exactly
  what a player does to take one home, so every derelict find hit this. The workaround until now was
  to re-install it and repair it in place: `SafePumpTestudoDmgInstall` always worked, it is just
  absent from the build menu (`strBuildType` is empty, as vanilla does for damaged forms).

- **Breaking the cabinet now damages it instead of destroying it outright.** All four forms pointed
  their `Destructable` update command at the engine's generic `ACTMechDestroy`, which resolves
  `MSDestroyMech` -> `ItmMechDestroyed`, so the first time `StatDamage` reached `StatDamageMax` the
  cabinet became random scrap with no damaged stage in between. It now follows the vanilla air pump's
  two-stage chain: the working forms run `ACTSafePumpTestudoDamage` /
  `ACTSafePumpTestudoLooseDamage` and become the damaged condowner, spilling some of the components
  that repairing one costs; only the damaged forms run `ACTSafePumpTestudoDestroy`, which reduces
  them to `ItmSafePumpTestudoShell` (trash and steel).

  Side effect worth knowing: until now the damaged condowners were unreachable through gameplay
  damage entirely. The only thing that ever produced one was the derelict salvage roll, which is why
  the missing loose repair above survived four releases.

### Changed
- `strGameVersion` moves from `0.15.1.20` to **1.0.0.9**, the game's current build. Ostranauts has
  left the 0.15.x line; the plugin compiles clean against that build's `Assembly-CSharp.dll`.
- **The damaged forms are tougher than the working ones**, `StatDamageMax` 6 -> **16**, matching the
  shape of the vanilla air pump (4 working, 11 damaged). Now that the damaged stage is reachable, a
  flat 6 across all four forms would have meant a wreck was as quick to obliterate as an intact
  cabinet was to break.

### Notes
- The 0.2.0 entry below claims repair shipped "for both installed and loose forms". It did not. The
  loose half is what this release adds.

## [0.3.1] - 2026-07-28

Fixes a report from **Seth'cor** (Steam) that a powered cabinet with a canister would not fill
empty bottles, and that there was no indication where power hooks up.

### Fixed
- **Power now connects from any adjacent tile.** `mapPoints`/`aInputPts` go from two nodes to eight,
  covering every tile orthogonally touching the 2x2 footprint. Strictly additive, so any conduit that
  worked on 0.3.0 still works. 0.3.0 had cut the nodes from four (one per side) down to two, both
  below the cabinet, and `mapPoints` are rebuilt from the item def on every load (`JsonCondOwnerSave`
  does not persist them), so cabinets already installed in a save silently lost power on update.
- **The item descriptions no longer describe the 0.2.x layout.** They still told the player to load
  the canister into the rack, which `TIsFitContainerSafePumpO2Bottle` has forbidden (`IsRTA`) since
  0.3.0, and to install the cabinet "against a wall" when `aSocketReqs` wants a clear 2x2 of floor.
- **The self-heal log line is `Info`, not `Warning`,** so log-triage tools stop reporting it as a mod
  error, and it no longer claims a provenance it cannot know. It now explains the consequence that
  matters: until the `Power` ticker exists the sim never evaluates the cabinet's power at all, so it
  reads as permanently powered and fills for free; attaching the ticker makes it need a real conduit.
- Session state (`_healed`, `_lastStatus`) is keyed by `strID` rather than by `CondOwner`. Installing,
  uninstalling or repairing the cabinet builds a new `CondOwner` and copies `strID` onto it, so the
  same cabinet could self-heal and log more than once under one GUID, and the dead objects were held
  for the session.

### Art
- The power connectors are amber (`#e8b046`) and appear on all four edges. 0.3.0 marked them with
  `#3c4048` notches: the panel-side one protruded and read, the rack-side one sat against the dark
  base row and was invisible, so the cabinet advertised exactly one hookup. Damaged variant gets the
  same connectors in dead rust. Shared normal map regenerated from the new silhouette.

## [0.3.0] - 2026-07-20

### Changed
- **Canister is now an external, installed feed** (mirrors the EVA Locker XL pattern): instead of
  sharing the internal grid, the O2 Canister installs into a socket on the cabinet's carved front-right
  corner. The player installs a standard O2 Canister there with the game's own RTA-install action, and
  the plugin reads it at a new `O2Supply` map point via `Ship.GetCOsAtWorldCoords1` (vanilla
  `TIsRTAO2Installed`) - no bespoke canister item.
- **Internal container is now 1x3, O2 Bottles only** (`TIsFitContainerSafePumpO2Bottle`, `IsHandheld`
  and not `IsRTA`), so exactly three bottles fit and the canister can no longer be dropped inside.
- **Footprint carved to an L**: the installed/damaged item defs blank the front-right tile in
  `aSocketAdds`, freeing that tile for the installed canister; the 2x2 sprite's front-right quadrant is
  made transparent with a recessed socket ring so the canister shows in the cutout.
- **Power reduced to two nodes** on the cabinet's wall/back edge (`PowerA`/`PowerB`), down from four.
- Salvage now bolts a part-full O2 Canister onto the socket tile (installed `ItmRTAO2`) instead of
  loading it into the container.

### Art
- All sprites repolished around the new layout: the installed cabinet gets a cleaner 3-bottle rack, a
  readable control face (green readout + status LED + knob), the transparent front-right socket ring,
  and two wall-side power nubs; damaged variant reworked to match; loose crate refreshed with a
  product-view inset that now shows the socket, plus its damaged variant. Flat normal maps regenerated
  from each sprite's silhouette.
- `preview.png` rebuilt to show the cabinet with an O2 Canister installed in the socket, conveying the
  external-feed mechanic at a glance.

## [0.2.2] - 2026-07-20 (rolled into 0.3.0, never published standalone)

### Changed
- Damaged sprites overhauled to higher quality: the installed cabinet's pump module is ripped open
  showing a dark interior with exposed red/yellow/green wires, a broken pipe stub, a cracked/dulled
  gauge, a dead red LED and a shattered bottle; the loose crate gains a torn corner and a large panel
  rip spilling coloured wires, a broken bottle shard, a burn/rust stain and wire debris.
- Workshop `preview.png` simplified per feedback: cabinet sprite centred and lowered so it clears the
  title, and the "idea by pgames-food" line, the teal underline, the 99% badge, the O2 Canister, the
  arrow and the loose bottles all removed (pgames-food stays credited in the mod description).

## [0.2.1] - 2026-07-20 (rolled into 0.3.0, never published standalone)

### Changed
- Loose sprites (`ItmSafePumpTestudoLoose`, `ItmSafePumpTestudoDmgLoose`) reworked into the in-game
  "packaged" look - a beige flat-pack shipping crate with a packing strap, an inset panel showing the
  cabinet's O2 bottles + gauge, and a shipping label (palette matched to the vanilla loose-fixture
  crates); the damaged variant adds a torn corner, scuffs and a rust stain.

### Added
- Workshop `preview.png` (640x360) composited from the real game sprites: the cabinet hero on a dark
  deck grid, the O2 Canister -> O2 Bottles -> 99% flow, and the pgames-food credit.

### Notes
- GIMP MCP was connected but its paint operations (`fill_rectangle`, `fill_selection`) no-op under
  GIMP 3.2.4, so the sprites/preview were generated with System.Drawing to the same design.

## [0.2.0] - 2026-07-20 (rolled into 0.3.0, never published standalone)

### Added
- Project scaffold: mod folder, git repo, README, `mod_info.json`, deploy shim, BepInEx plugin
  (`Plugin.cs`, `AssemblyInfo.cs`, csproj), `WORKSHOP.bbcode` (single-source description crediting
  pgames-food).
- Data layer: the `Testudo Safe Pump` 2x2 fixture family (installed / loose / damaged / damaged-loose),
  a container (`TIsFitContainerSafePumpO2`, any `IsVesselO2` item) for O2 Bottles + an O2 Canister,
  wired power (`SafePumpTestudo01` powerinfo, four power nodes, `Power` ticker, `Electrical`), and the
  clean OFF/AUTO/ON `GUIAirPump` panel (Turbo/Reverse/Slow auto-hidden by omitting those conds; no
  `GasPump` command so the vanilla unsafe force-fill never runs).
- Full maintenance/build suite: HVAC install + uninstall, repair (damaged -> working), undamage/restore
  (worn -> pristine) and dismantle (-> component parts) for both installed and loose forms, with recipes.
- Plugin fill logic (`SafePump.cs`): each tick, for every powered installed cabinet, draws O2 from the
  stored canister into each stored bottle up to a configurable 99% of the bottle's max pressure
  (rate-limited so the gauge visibly rises), then stops - so a bottle can never burst. Uses the
  game-native `GasContainer.AddGasMols` so pressures stay consistent. Includes a power self-heal
  (re-attach a missing `Power` ticker, clear a stuck `IsSignalOff`) mirroring ShipsWater's Recycler,
  so save-loaded and salvaged units power correctly.
- Buyable: runtime kiosk stock (`KioskStock`) appends the loose cabinet to furnishing / supply /
  environment kiosk pools after data load (load-order-independent, no pool overrides).
- Salvage: `DerelictSpawn` Harmony postfix on `Ship.InitShip` installs a cabinet on some derelicts
  (deterministic per reg ID), sometimes damaged, sometimes with a part-full O2 Canister loaded.
- Custom 32x32 cabinet artwork (bottle rack + pump/gauge module), damaged variants, and flat normal
  maps, generated from the air pump concept.
- Config: fill target %, seconds-to-fill, tick interval, verbose logging, and derelict spawn / broken /
  canister chances.
