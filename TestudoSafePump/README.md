# Testudo Safe Pump

> **No longer maintained.** Development stopped in December 2026. Anyone may continue this
> mod under the [MIT licence](../LICENSE): see [Taking over a mod](../README.md#taking-over-a-mod).

A **code mod** (BepInEx) for [Ostranauts](https://store.steampowered.com/app/1022980/Ostranauts/)
that adds a **safe O2-Bottle filling cabinet**: store up to three O2 Bottles in its internal rack,
bolt a standard O2 Canister into its side socket, and while the cabinet is powered and switched on it
tops each bottle up to a safe **99%** and stops - so bottles never burst from overfilling.

> Original idea by **pgames-food** (Steam). Credited in the Workshop description.

## The problem it solves

Ostranauts' air pumps (`ItmAirPump02`, and the Air Pump and Turbo Air Pump the build menu offers,
`ItmAirPump03*` and `ItmAirPump01*`, which are cooverlays over it; all run the game's `GasPump`)
force-transfer gas into whatever they are filling **with no per-target pressure cutoff**. When you
fill an O2 Bottle (`ItmCanisterO2Small`, a tiny 0.003 m³ vessel that is full at exactly its
`StatGasPressureMax` of 20,684 kPa), the pump keeps pushing oxygen past full; the gas-exchange
routine then sees the bottle's pressure differential exceed `StatGasPressureMax + 150`, applies
`StatDamage`, and at full damage the bottle **bursts** (spraying `AModeCanisterShrapnel`). The only
vanilla defence is to switch the pump to Slow mode *and* slow the game clock and stop it by hand.

The Testudo Safe Pump replaces that manual nursing with an automatic, self-limiting fill.

## What it does

- **Never overfills.** For each stored bottle the plugin computes the exact oxygen needed to reach
  a configurable **99%** of the bottle's max safe pressure, counting every gas already inside, moves
  only that much, and stops. The burst threshold is never approached.
- **Three bottles in, one canister on the side.** The cabinet's internal rack is a 1x3 container for
  up to three empty O2 Bottles. The oxygen source is a standard O2 Canister you **install** into the
  open socket on the cabinet's carved front-right corner (using the game's own canister-install action),
  read back at the cabinet's `O2Supply` map point. It depletes as bottles fill; uninstall the empty and
  bolt in a fresh one. (This mirrors the EVA Locker XL's external-supply feed.)
- **Pump-style OFF / AUTO / ON panel.** Mirrors the familiar air-pump control knob.
  - **OFF** - unpowered, fills nothing, draws no power.
  - **AUTO** / **ON** - fills any stored bottle that is below target, up to 99%, then idles.
    (Functionally identical for this device; both stop safely at the target.)
- **Part of the ship.** A real wired appliance: a conduit on **any** tile touching the cabinet powers
  it, from any side, and amber connectors on its edges mark the hookups. Build it from the **HVAC**
  menu or buy the loose unit at station furnishing, supply and environment kiosks; install, uninstall,
  repair, restore (undamage) and dismantle it into components like any other fixture.
- **Salvage.** Some derelicts arrive with a cabinet already installed (rolled once per ship, on its first load),
  occasionally damaged, occasionally with a part-full O2 Canister still aboard.
- **Tunable.** Fill target %, fill speed, tick rate and the derelict odds are all config options.

## How it works (under the hood)

Two layers, following the same split as ShipsWater:

- **Data layer (JSON)** supplies the fixture and its behaviour the engine already understands:
  - A new installed cabinet condowner family (installed / loose / damaged) reusing a reworked air-pump
    sprite, with a **1x3 container** (`strContainerCT` = `TIsFitContainerSafePumpO2Bottle`) that accepts
    only O2 Bottles.
  - An **external canister socket**: the installed footprint carves its front-right tile out of
    `aSocketAdds` (leaving open floor under a transparent sprite corner), and an `O2Supply` map point
    sits over that tile. The player installs a standard O2 Canister there with the game's own RTA-install
    action; no bespoke canister item is needed.
  - Wired power via a `jsonPI` powerinfo (`Power` ticker + **eight** power nodes, one for every tile
    orthogonally touching the 2x2 footprint), so the sim latches `IsPowered` only when wired and
    switched on - exactly like ShipsWater's Water Recycler. `Powered.UsePower` walks every entry in
    `aInputPts`, so a conduit on any one of those tiles feeds the cabinet. `aInputPts[0]` is the
    panel-side node on purpose: that is the single tile the game's own `IcoPowerOff` overlay marks
    (`Powered.SetData` aligns it to the first input point only), and it is where the art puts a
    connector. `mapPoints` are rebuilt from the item def on every load - `JsonCondOwnerSave` does not
    persist them - so moving a power node relocates it on cabinets already installed in a save.
  - The `GUIAirPump` control panel for the OFF/AUTO/ON knob. The panel's Turbo/Reverse/Slow toggles
    auto-hide because the cabinet deliberately **omits** the `IsTurbo` / `IsReverse` / `IsSlowMode`
    conds, leaving a clean three-mode knob.
  - Crucially, the cabinet has **no `GasPump` update command**, so the vanilla unsafe force-fill
    never runs on it.
  - Buildable in the **HVAC** build tab (install/uninstall/repair interactions) and stocked at
    station kiosks.
- **Code layer (this plugin)** does the one thing JSON can't - a cross-object, self-limiting fill:
  each tick it finds every installed cabinet on the player ship, and for each that is powered and
  on, reads the bottles from its 1x3 container and the O2 Canister installed on its socket tile (via
  `Ship.GetCOsAtWorldCoords1` at the `O2Supply` point), then draws oxygen from the canister into each
  bottle up to the safe fraction and stops. Requires the **BepInEx Mod Loader**.

## Install / test

This mod deploys through the workspace's central **ModTools** pipeline (never copy files by hand):

```powershell
cd TestudoSafePump
.\deploy.ps1              # build plugin + validate JSON + sync into the live install + register
.\deploy.ps1 -DryRun      # print planned actions, write nothing
.\deploy.ps1 -Undeploy    # clean removal incl. the loading_order.json entry
```

Deploy only with **Ostranauts fully closed** (a running game locks the plugin DLL). After
deploying, launch the game, open **MODS** on the main menu to confirm load status, then build the
cabinet in-game (HVAC tab) or buy it at a station kiosk.

Requires the BepInEx Mod Loader (Unity Mono, 64-bit) - the safe-fill logic is a compiled plugin.

## Layout

```
TestudoSafePump/
  mod_info.json              # Workshop/MODS metadata
  deploy.ps1                 # thin shim -> ..\ModTools\deploy.ps1
  data/                      # the fixture, container, power, panel, build + shop data
  images/                    # the reworked cabinet sprites
  plugin/                    # the BepInEx code mod
    TestudoSafePump.csproj
    src/
      Plugin.cs              # BepInPlugin entry, config, Harmony, throttled tick
      SafePump.cs            # the safe-fill logic + power self-heal
      KioskStock.cs          # runtime kiosk stock (buyable)
      DerelictSpawn.cs       # Ship.InitShip postfix - salvage spawns
      JobSpeed.cs            # install/repair job speed follows vanilla's air pump
      AssemblyInfo.cs        # version single-sourced from Plugin.PluginVersion
```

## Credits

- **Idea:** pgames-food (Steam)
- **Mod:** Valtorra
