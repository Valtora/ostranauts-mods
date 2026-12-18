# Changelog

All notable changes to Hands Free Lamp are documented here. Format loosely follows
[Keep a Changelog](https://keepachangelog.com/); versions track `strModVersion`.

## [0.9.1] - 2026-11-20

Ostranauts 1.1 is now on the public branch (1.1.0.4 installed). Prompted by a Workshop report from
Cookiemaster & Co.: the clipped lamp gave no light, and neither did the EVA suit itself.

### Fixed
- **The clipped lamp stays lit in lit areas, like a lamp held in a hand.** 1.1.0.0 added
  `Crew.CheckLightVisibility`, which runs at the end of every `Crew.Update`. While any static light
  covers a crew member (`Visibility.IsCondOwnerLit`: within 0.7 of its radius and inside the bounds of
  its lit area), it sets `ForceDisabled` on every crew lamp registered in `Crew._visDict` without
  `SkipOverride`, and clears it when they leave the light. Vanilla registers the two hand lamps with
  `SkipOverride`; the headlamp, both arm lamps and the tool spark are not exempt. The belt light is
  `IsCrewArmRLamp`, so from 1.1.0.0 it went dark in any lit room while the same lamp held in a hand
  stayed on. The `Crew.Update` postfix now sets `SkipOverride` on the `IsCrewArmRLamp` entry for every
  crew member wearing a suit with the lamp slot, and clears `ForceDisabled` if the override had
  already set it (it marks every non-exempt lamp on entering light, so a suit put on in a lit room
  arrived with the belt light already off). All of it is reflected, since `CrewDTO` is a private nested
  type and every member involved is new in 1.1; on older builds the handles are null and the step does
  nothing. 0.9.0 was prepared against 1.1.0.0 by resolving references and re-checking definitions,
  neither of which can see a behaviour change inside a patched method.

### Notes
- The suit headlamp (`IsCrewHeadLamp`) is not exempt in vanilla 1.1 and switches off in lit areas.
  That is the "EVA suit doesn't emit any light" half of the report, and the mod leaves it as vanilla
  has it. The mod does widen it: the `WorkLamp01` light's `fRadius` 18 (vanilla default 6) means a
  lit work lamp on the floor counts as covering crew out to about 12.6 tiles instead of about 4.

## [0.9.0] - 2026-11-16

Ready for Ostranauts **1.1.0.0** (`public_test`), and still runs on 1.0.1.5.

### Changed
- **Every space suit gets the lamp slot, found by condition.** The slot went to a fixed list of five
  condowners: `OutfitPS01`, `OutfitPS01Dmg`, `OutfitEVA01`, `OutfitEVA01Off`, `OutfitEVA01Dmg`.
  1.1.0.0 moves those to `condowners_legacy.json` and replaces the suits a new game hands out: a second
  Bingham-12 (`OutfitEVA01A*`, which the coloured EVA cooverlays `OutfitEVA03A` to `OutfitEVA10` now
  sit on), the CDA Bastião do Céu EVA Suit (`OutfitEVA11*`), the Respirator Suit (`OutfitPS03*`, which
  the coloured `OutfitPS04` and `OutfitPS06` sit on) and the Guanghan Group Respirator Suit
  (`OutfitPS05*`). With the old list, a 1.1.0.0 game had the slot only on suits carried over from
  older saves. The suits are now every condowner whose `aStartingConds` carry `IsEVASuit` or
  `IsPSSuit`, the same test as vanilla's `TIsSpaceSuit`: 16 forms on 1.1.0.0, the five legacy ones
  included, and any suit another mod adds. Helmets carry `IsEVAHelmet` / `IsPSHelmet` and are not
  matched. The log line reports the number of suit forms patched, and a warning fires if it is zero.
- **The lit-lamp repair runs at vanilla's pace.** 1.1.0.0 made all work faster by moving vanilla
  installables onto faster progress loots; vanilla's own lamp repair, `ToolWorkLamp01Undamage`, went
  from `CONDUndamageProgress` to `CONDUndamageProgressx5`. `ToolWorkLamp01OnUndamage`, and every clone
  of it made for another mod's lamp, still named the old loot, so on 1.1.0.0 a lit lamp took five
  times as long to repair as an unlit one. Naming the new loot in data would stall the repair on
  1.0.1.5, where it appears not to exist, so the template now names this mod's own
  `CONDHandsFreeLampUndamageProgress` (`data/loot/`, shipped at the old rate), and the definition patch
  copies into it the `aCOs` of whatever loot `ToolWorkLamp01Undamage` names on the running game.
- The lamp description says it clips onto "any space suit" rather than "an EVA or Pressure suit",
  since the new pressure-type suit is the Respirator Suit.

## [0.8.2] - 2026-10-16

### Fixed
- **No definition patching when the data pack is missing.** The `DataHandler.PostModLoadMainThread`
  prefix patched vanilla definitions whether or not this mod's own data loaded. With the data missing,
  the five suit forms gained a `beltlamp` slot with no slot definition, every clippable lamp gained
  `ClipWorkLamp01On`/`Off` slot effects that did not exist, the lamp powerinfos were still multiplied
  by 10, and the `WorkLamp01` light was pointed at the missing `WorkLamp01Lit` color. The prefix now
  checks `dictSlots` for `beltlamp` and `dictSlotEffects` for both effects first, logs an error and
  patches nothing if any is absent. Found while fixing the same class of fault in Ship's Water v0.16.7;
  no player reports.

## [0.8.1] - 2026-10-12

Ready for Ostranauts **1.0.1.6** (public_test), and still runs on 1.0.1.5.

### Fixed
- **The belt light works on 1.0.1.6.** That build removed `Crew`'s per-lamp properties, including
  `ArmRLamp`, in favour of `Crew.SetVis(string condName, double value)` keyed by the lamp's cond
  (`IsCrewArmRLamp`). The 0.8.0 DLL called `set_ArmRLamp(double)` from the `Crew.Update` postfix, so on
  1.0.1.6 it would throw `MissingMethodException` inside every crew update and the belt lamp would never
  light. The postfix now calls a delegate bound once at startup to whichever exists: `SetVis` with
  `IsCrewArmRLamp` on 1.0.1.6, the `ArmRLamp` setter before. The engine itself only calls `SetVis` when
  a crew member gains or loses one of the lamp conds, so setting it every frame still owns the light.

### Changed
- `strGameVersion` 1.0.1.3 -> 1.0.1.5.

## [0.8.0] - 2026-08-14

Works with work lamps from other mods, with no patch needed on either side.
Prompted by a compatibility request for
[VerisimiliTooled](https://github.com/nemesis688/Ostranauts-VerisimiliTooled-Mod)
(Fohcs), which adds four brand-variant work lamps as new condowners.

### Added
- **Any work lamp can be clipped, not just the Phoebus.** `DefPatch` now finds
  lamps by scanning `DataHandler.dictCOs` for `IsWorkLamp01` + `IsClippable`,
  taking `IsOff` as the off state, instead of working from a hardcoded pair of
  condowner names. That is exactly what vanilla's own `TIsWorkLamp01On` /
  `TIsWorkLamp01Off` condtrigs test. Against vanilla plus VerisimiliTooled it
  resolves to ten lamp states, and it needs no reference to any other mod.
- **In-place repair for every lit lamp.** Vanilla ships undamage only for the
  off state, and mods that copy vanilla inherit the gap, so a modded lamp worn
  down on the suit could not be repaired while lit. The prefix now clones
  `ToolWorkLamp01OnUndamage` for each lit lamp that has no repair job of its
  own, into `DataHandler.dictInstallables` before `PostModLoadMainThread` walks
  it and calls `Installables.Create`, so the clones are built exactly like
  shipped data. Names follow vanilla's convention (condowner minus its `Itm`
  prefix, plus `Undamage`), and the vanilla lamp keeps its existing entry, so
  an in-progress repair in a save still resolves.

### Changed
- **The lit check is now a condition test.** The `Crew.Update` postfix matched
  `strName == "ItmToolWorkLamp01On"`; it now mirrors `TIsWorkLamp01On`
  (`IsWorkLamp01` above zero, `IsOff` not), which is how `CondTrigger` evaluates
  a req and a forbid.
- **The x10 power draw applies to every lamp's powerinfo**, not only
  `WorkLamp01`. Base values are cached per powerinfo so a data reload cannot
  compound the multiplier. Without this a modded lamp would inherit the wider
  beam at a tenth of the battery cost.

### Notes
- The `WorkLamp01` light is still the only one this mod rewrites. Every
  third-party lamp seen so far points its item def at that same vanilla light,
  so it inherits the wider beam; one shipping its own light keeps the look its
  author chose.
- Clipped lamps all use the one on-body sprite pair, so a brand recolor draws as
  the Phoebus at the chest. Brand art would mean hardcoding another mod's names
  for a difference that is a few pixels at paperdoll size.
- The stale **Compatibility** note in the README claiming this mod overrides the
  suits and the lamp was corrected. That has not been true since 0.7.0.

## [0.7.0] - 2026-08-11

Ostranauts 1.0 compatibility pass, prompted by Workshop reports of the lamp
clipping on but only lighting when held in a hand. 1.0 changed none of the
definitions this mod depends on (verified against the shipped copies field by
field) and the plugin's engine hooks are all intact. The reports are the
mod's own half-working failure mode: the data half loads with no BepInEx, so the
slot appears, the lamp clips in, and nothing ever lights it.

### Changed
- **The slot is now granted by the plugin, not by data.** A Harmony prefix on
  `DataHandler.PostModLoadMainThread` merges `beltlamp` into the five suit COs
  and the `beltlamp` slot effects and description line into both work lamp
  states, at the point where every mod's JSON has been loaded and before
  anything derived is built from it. Without BepInEx the mod now does nothing at
  all, instead of presenting a slot that can never light. The plugin logs a
  `Definitions patched:` line naming how many suits and lamp states it reached.
- **The power and light overrides moved with it.** The `WorkLamp01` powerinfo
  now takes a x10 multiplier applied to whatever core ships (rather than a
  hardcoded `fAmount`), and the `WorkLamp01` light gets `fRadius` 18 and the
  `WorkLamp01Lit` color, both written into the loaded defs. Behaviour is
  unchanged; a user without the plugin no longer gets the 10x battery drain with
  no hands-free light to show for it.
- **Deleted `data/condowners/`, `data/powerinfos/` and `data/lights/`.** These
  were the mod's only overrides of core objects. A JSON override is a whole copy,
  so it froze those seven definitions at game version 0.15.1.17 and would have
  reverted any later change Ostranauts made to the suits or the lamp. It also
  meant last-loaded-wins against any other mod touching them; merging into the
  loaded def composes instead. Everything left in `data/` defines a new object.
- **`strGameVersion` bumped to 1.0.0.9.** The MODS screen renders a mod's game
  version in orange when it is older than the running build, which 0.15.1.17 now
  is.

## [0.6.2] - 2026-07-22

### Changed
- **Wear rebased far gentler.** `WearRate` 1.0 now means a fresh lamp lasts about
  **7 game-days** of continuous lit use (was ~17 game-hours). An industrial work
  lamp shrugs off scuffs and bumps; battery drain is the intended upkeep hook. The
  0-10 slider is unchanged, just relative to this new, slower baseline.

## [0.6.1] - 2026-07-22

### Fixed
- **The lamp can now be restored (undamaged) while powered on.** Vanilla only
  ships an undamage action for the off-state work lamp (`ItmToolWorkLamp01`), so a
  lit lamp could not be repaired until switched off. Added an undamage installable
  for the on-state (`ItmToolWorkLamp01On`) that loots back to the on state, so the
  lamp stays lit after repair. Additive only, no core override; the target CT
  (`TIsUndamageableNotContained`) never gated on power.

### Changed
- **Wear config normalised** to a human-friendly `WearRate` multiplier (default
  1.0, slider 0-10), replacing the tiny `DamagePerSecond` (8E-05). 1 = the same
  rate as before (~17 game-hours of continuous lit use to break), 2 = twice as
  fast, 0.5 = half, 0 = off; the per-second base now lives in code. This renames
  the config key, so a customised `DamagePerSecond` resets to the `WearRate`
  default on first launch.

## [0.6.0] - 2026-07-22

Acts on Workshop feedback: the lamp now sits on the chest, not the belt.

### Changed
- **Lamp moved to the chest.** The on-body sprite, hitbox, and icon were all
  shifted up ~197px from the waist to the chest plate (users found the
  belt-buckle placement silly). The internal slot id stays `beltlamp`, so
  existing saves are unaffected. The light is plugin-driven and centred on the
  character, so its position is unchanged.
- **Wear cut to 20%** of the previous default: `DamagePerSecond` 0.0004 -> 0.00008,
  addressing reports of fast decay. Wear tracks game time, so heavy time-
  acceleration (common while EVA salvaging) compounded it.
- **Neutral wording.** Player-facing text no longer says belt/waist; the slot is
  now "Suit Lamp" and copy reads "clip-on" / "onto your suit".
- **Preview** regenerated with the lamp on the chest and a neutral tagline.

### Added
- **Wear rate is now a slider** in the BepInEx config: `DamagePerSecond` carries
  an `AcceptableValueRange` of 0 to 0.0004, so the config manager renders it as a
  drag slider (0 = no wear, 0.0004 = the old fast rate).

## [0.5.2] - 2026-07-20

Workshop-release polish. No behaviour change.

### Changed
- **Rewrote the store description** to lead with the motivation (hand slots are
  too valuable to spend on a lamp; a suit should just carry belt lighting).
- **Preview image**: removed the cyan underline beneath the title.
- **Work lamp in-game description** now notes it clips to an EVA or Pressure suit
  belt for hands-free light.

## [0.5.1] - 2026-07-20

### Fixed
- **Off-state belt sprite no longer whites out the view.** The 0.5.0 off sprite
  was exported flattened, which replaced its transparent background with a solid
  fill, so a clipped-and-off lamp painted a large opaque rectangle over the
  character. Re-exported with alpha preserved.

### Changed
- **Wear slowed ~10x.** `DamagePerSecond` default 0.004 -> 0.0004; it was
  deteriorating far too fast (wear tracks game time, so time-acceleration
  compounds it).
- **Light radius raised to 18** (from 15), matching a work lamp set on the floor.
  The softer falloff from 0.5.0 keeps the larger pool from reading as harsh.

## [0.5.0] - 2026-07-20

### Added
- **Distinct on/off belt sprite.** A clipped lamp now shows a darkened, unlit
  `bodyWorkLamp01BeltOff` sprite when powered off and the lit sprite when on,
  instead of the same lit image for both states. `ClipWorkLamp01Off` repointed.
- **Softer light falloff, configurable.** The plugin flattens the belt light's
  falloff so it bleeds outward gradually instead of snapping to a hard bright rim.
  Two new `[Light]` config keys drive it: `FalloffZ` (default 0.5; vanilla 0.25)
  and `Falloff` (default 2; vanilla 3). Applied to the crew `ArmRLamp` visibility
  by reflection, so only this mod's belt light is affected.

### Notes
- The engine has no soft-shadow (penumbra) feature — shadow *edges* are always
  hard polygons. The falloff softening changes how the glow fades, not the shadow
  geometry; radius (15) remains the other lever for shadow throw.

## [0.4.0] - 2026-07-20

Now a **data + code mod** — a BepInEx plugin takes over the belt light and the
wear model. The workspace folder finished renaming to `HandsFreeLamp` (the
earlier locked rename had completed to a second folder; consolidated back).

### Added
- **BepInEx plugin** (`plugin/`, `HandsFreeLamp.dll`): a `Crew.Update` postfix
  drives the belt light from live belt state and applies continuous belt-only
  wear. Config: light `Radius`, wear `DamagePerSecond`, optional extra battery drain.

### Fixed
- **Belt light no longer stays on after unclipping.** The old data path added a
  crew cond on clip and relied on an unslot interaction to remove it, which could
  be skipped (e.g. across the lamp's on/off mode-switch), leaving the glow stuck.
  The plugin now sets `Crew.ArmRLamp` every frame from whether a lit lamp is
  actually in the belt slot, so it can't linger.

### Changed
- **Uniform sphere, softer shadows.** Light stays `ArmRLamp` (`ItmLitSphere01`
  sphere), now plugin-driven; default radius lowered to 15 (from 18) as a
  compromise for softer-looking shadows, configurable.
- **Realistic wear.** Continuous `StatDamage` over time while belted and lit,
  replacing the per-clip proxy (removed `CONDClipLampWear` + the slot-interaction
  wear).
- Removed the data-side light wiring now owned by the plugin: `CONDClipLamp01`,
  `SLOTClipLamp01`/`UNSLOTClipLamp01` (deleted `data/loot` + `data/interactions`);
  `ClipWorkLamp01On` is now sprite-only.
- Description gains a full **Compatibility** section (BepInEx required; safe to
  add mid-save; unclip before removing).

## [0.3.0] - 2026-07-20

Renamed the mod to **Hands Free Lamp**. First on-body light confirmed working;
this pass makes it a uniform bright sphere and adds balance costs. (Workspace
folder is still `ClipMyLamp` — the editor/OneDrive had it locked at rename time.)

### Changed
- Mounted glow is now `IsCrewArmRLamp` (a uniform `ItmLitSphere01` sphere, not
  the `ItmLitCone04` head cone) at radius 18 — even, not occluded by the body,
  and as bright as the dropped lamp. `IsCrewArmRLamp` is unused by the base game,
  so no conflict with the head/hand/PDA lamps.
- Battery: the lamp's power draw (`WorkLamp01` powerinfo `fAmount`) raised ~10x,
  so it drains faster.
- Mod display name (`strName`) is now "Hands Free Lamp"; description updated.

### Added
- Wear from clipping: each time the lamp is clipped on, `SLOTClipLamp01` loots
  `CONDClipLampWear` (`StatDamage +0.05`) onto the lamp, so repeated clipping
  wears it down.

### Notes
- Continuous, belt-only wear/drain over time isn't expressible in pure data (no
  cond-gated over-time damage/drain update-command exists — confirmed in the
  decompile), so wear is modelled per-clip and the battery cost is global.

## [0.2.0] - 2026-07-19

Belt slot reworked to properly emulate the game's hand-slot rendering, after a
first smoke test showed the light not rendering and the lamp sprite covering the
whole character. Mechanics re-confirmed in the decompiled assembly.

### Changed
- The `beltlamp` slot is now a proper hold-slot with a **custom navel hitbox**
  (`HBbeltlamp` / `HBbeltlampIcon`) so it reads as a single slot at the belt,
  not at the thighs.
- `ClipWorkLamp01On` now uses a full-canvas belt sprite (`bodyWorkLamp01Belt`,
  the game's own lamp art repositioned to the navel) with `bWholeBody`, exactly
  like the hand slot — so the clipped lamp renders at the belt instead of
  stretching over the character. (Root cause: a null `strSlotImage` falls back to
  the item's own sprite stretched whole-body, per `GUIPaperDoll` in the DLL.)
- Mounted-glow magnitude set to `IsCrewHeadLamp=1.0x14` — a middleground between
  the dropped-lamp beam (radius 18) and the hand-held glow (radius 9).

### Added
- Custom paperdoll assets: `HBbeltlamp.png`, `HBbeltlampIcon.png`,
  `held/bodyWorkLamp01Belt.png` (all derived from the game's own sprites).

## [0.1.1] - 2026-07-19

Version bump to confirm the deployed build on the MODS screen ahead of the
in-game smoke test. No mechanical changes.

### Changed
- `preview.png` restyled to match the Tile Counter aesthetic (deep-navy grid,
  stylised letter-spaced monospace title, cyan accent) with the work lamp moved
  onto the suit's chest.

## [0.1.0] - 2026-07-19

Initial build. Belt-slot mount confirmed against the decompiled game assembly;
in-game smoke test pending.

### Added
- **Belt Lamp slot** (`beltlamp`) on all five space-suit forms (`OutfitPS01`,
  `OutfitPS01Dmg`, `OutfitEVA01`, `OutfitEVA01Off`, `OutfitEVA01Dmg`; colored EVA
  variants inherit via cooverlay). A switched-on Phoebus Work Lamp placed in it
  lights the wearer via the engine crew-headlamp system
  (`IsCrewHeadLamp=1.0x12`, matching the sealed EVA suit), wired through
  `ClipWorkLamp01On` -> `SLOTClipLamp01`/`UNSLOTClipLamp01` -> `CONDClipLamp01`.
- Wider dropped/held work-lamp beam: `WorkLamp01` light gains `"fRadius": 18`
  and a dedicated `WorkLamp01Lit` color.
- Workshop `preview.png` composited from the game's own EVA-suit and work-lamp
  sprites.

### Notes
- First attempt (never shipped) tried to light the vanilla "Clip Point"; the
  decompile showed that is a *container*, not a slot, and cannot emit worn light.
  Rebuilt around a real belt hold-slot, which is how the game's own worn lights
  (EVA headlamp, hand lamp, wrist PDA) work.
