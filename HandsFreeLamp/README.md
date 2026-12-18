# Hands Free Lamp

> **No longer maintained.** Development stopped in December 2026. Anyone may continue this
> mod under the [MIT licence](../LICENSE): see [Taking over a mod](../README.md#taking-over-a-mod).

A **data + code mod** for [Ostranauts](https://store.steampowered.com/app/1170510/Ostranauts/) that adds a dedicated **Belt Lamp slot** to the space suits so you can mount a work lamp and light your way hands-free, with a bright even glow, a realistic wear model, and a wider dropped/held beam.

## What it does

- **Hands-free light.** Every space suit gains a **Belt Lamp** slot: the Pressure Suit and Bingham-12 EVA Suit, the new suits in Ostranauts 1.1 (the second Bingham-12, the CDA Bastião do Céu EVA Suit and both Respirator Suits), every form of each, and any suit another mod adds. Clip a switched-on work lamp into it and the wearer lights the area with a bright, uniform **sphere** of light, as strong as a lamp on the floor. Unclip it or switch it off and the light goes away — every frame the light is derived from the live belt state, so it can never linger.
- **Any work lamp, not just the Phoebus.** Lamps are matched on the conditions the engine's own condtrigs use (`IsWorkLamp01` plus `IsClippable`, with `IsOff` deciding the state), so a work lamp added by another mod is clippable, lights the suit, wears, and repairs in place, with no patch on either side.
- **Most useful on the cheap suits.** The plain Pressure Suit and the plain Respirator Suit have no built-in light of any kind, so the belt lamp is the affordable way to see in the dark without a 7,000-cr EVA suit.
- **Wears down.** A lit lamp clipped to the belt slowly accrues condition damage (abrasion from being worn). Hard-used belt lamps need repair or replacement.
- **Brighter dropped/held beam** and a heavier battery draw.

## How to use it in-game

1. Wear any space suit.
2. Switch a work lamp **on** (`ACTTogglePower`).
3. Open your inventory / paperdoll and place the lit lamp into the suit's **Belt Lamp** slot (at the waist).
4. The area around you lights up, hands free. Toggle the lamp off or unclip it to go dark again.

## How it works under the hood

Mechanics were confirmed by decompiling `Assembly-CSharp.dll`, not inferred from JSON. Two facts shaped the design:

1. An item's own `aLights` render only when it is a **world/tile object** (dropped/installed), never when worn — so the lamp's own light can't be the hands-free source.
2. Worn light is a separate system: setting the wearer's arm lamp (an engine crew light; `Crew.SetVis("IsCrewArmRLamp", radius)` from 1.0.1.6, the `Crew.ArmRLamp` property before) switches on a light attached to the character. The crew sphere lamps use the `ItmLitSphere01` cookie (uniform), while the head lamp uses a cone (`ItmLitCone04`) that the body occludes, so this mod uses **`ArmRLamp`** (a sphere, and unused by the base game, so no conflict with the EVA headlamp / hand lamps / wrist-PDA glow).

### Data side (new objects only)
Everything in `data/` **defines a new object**. Nothing overrides a core one, so the data half is inert on its own and cannot revert a future game change.

- **`slots/` — `beltlamp` (new).** A hold-slot with a **custom navel hitbox** (`HBbeltlamp` / `HBbeltlampIcon`, full-paperdoll masks opaque only at the waist) so it reads as one slot at the belt. Only the lamp fits it, because `Slot.CanFit` requires the item to declare a `mapSlotEffects` entry for the slot name, and only the lamp does.
- **`slot_effects/` — `ClipWorkLamp01On` / `ClipWorkLamp01Off` (new).** Draw a full-canvas belt sprite with `bWholeBody` so the lamp renders at the navel (the trick the hand lamp uses). No interactions — the plugin owns the light. (A null `strSlotImage` would make the engine fall back to the item's own sprite stretched over the whole body, so a real belt sprite is required.) Every lamp shares this one pair; brand recolors from other mods are near-identical at paperdoll size.
- **`colors/` — `WorkLamp01Lit` (new).** The dropped/held beam's color, so the shared `HeadLamp` color stays untouched. The plugin points the `WorkLamp01` light at it.
- **`installables/` — `ToolWorkLamp01OnUndamage` (new).** Repair for the lit lamp, and the template the plugin clones for any other lamp's lit state; see the design notes.
- **`loot/`: `CONDHandsFreeLampUndamageProgress` (new).** The repair's progress per work tick, shipped at the pre-1.1 rate; the plugin sets it to vanilla's current rate at load.
- **`images/paperdoll/`** — `held/bodyWorkLamp01Belt.png` (game lamp art repositioned to the navel on a 968x1200 canvas) + the `HBbeltlamp` hitbox/icon masks.

### Code side (`plugin/` — the BepInEx plugin)
`HandsFreeLamp.dll` (`com.taylan.ostranauts.handsfreelamp`) owns everything that touches an existing game object, plus everything data can't express:
- **Grants the slot, and everything else on core objects** (`DefPatch.cs`). A Harmony prefix on `DataHandler.PostModLoadMainThread` mutates the loaded definitions: `beltlamp` into every suit CO's `aSlotsWeHave` + `dictSlotsLayout` (found by condition, below; colored variants are cooverlays over a base suit, so they are covered), the `beltlamp` -> `ClipWorkLamp01On`/`ClipWorkLamp01Off` entries and the description line onto every lamp state, `fAmount` x10 on every powerinfo those lamps run on, and `fRadius` 18 + the `WorkLamp01Lit` color onto the `WorkLamp01` light. The hook runs once every mod's JSON is merged and before anything derived is built from it, so it behaves exactly like shipped data while **adding to** the defs rather than replacing them. Mutations are idempotent and each missing definition logs a warning instead of failing the mod.
- **Finds suits by condition, not by name.** A suit is any condowner whose `aStartingConds` carry `IsEVASuit` or `IsPSSuit`, the same test as vanilla's `TIsSpaceSuit`. Up to 0.8.2 the suits were a list of five names, and Ostranauts 1.1.0.0 moved those to `condowners_legacy.json` and replaced them with `OutfitEVA01A*`, `OutfitEVA11*`, `OutfitPS03*` and `OutfitPS05*`, so the list reached only suits from older saves. On 1.1.0.0 the match is 16 forms. Helmets carry `IsEVAHelmet` / `IsPSHelmet` and are not matched.
- **Finds lamps by condition, not by name.** `DefPatch` scans `DataHandler.dictCOs` for any condowner whose `aStartingConds` carry `IsWorkLamp01` and `IsClippable`, treating the ones that also carry `IsOff` as the off state. That is exactly what vanilla's own `TIsWorkLamp01On` / `TIsWorkLamp01Off` condtrigs test, so it picks up a lamp from any mod without naming it. The `Definitions patched:` log line reports how many it found.
- **Repairs the lit state of every lamp it finds.** Vanilla ships undamage only for the off state, and mods that copy vanilla inherit that gap, so a lamp worn until it wears down could not be repaired without switching it off. The prefix clones this mod's `ToolWorkLamp01OnUndamage` for each lit lamp with no repair job of its own, dropping the clones into `DataHandler.dictInstallables` before `PostModLoadMainThread` walks it and calls `Installables.Create`. The clone drops the condowner's `Itm` prefix and appends `Undamage`, matching how vanilla names these, and the vanilla lamp keeps its existing entry (and so its existing interaction name, which an in-progress repair in a save refers to). The template names this mod's own progress loot, `CONDHandsFreeLampUndamageProgress`, and the prefix copies into it the `aCOs` of the loot vanilla's `ToolWorkLamp01Undamage` names on the running game, so the repair keeps vanilla's pace on 1.0.1.x and on 1.1.0.0, which made all work faster by moving vanilla onto new, faster loots.
- **Owns the belt light.** A Harmony postfix on `Crew.Update` reads the wearer's belt slot each frame (`compSlots.GetSlot("beltlamp")`, which searches into the worn suit) and sets the arm lamp (`Crew.SetVis("IsCrewArmRLamp", …)`, or the `Crew.ArmRLamp` property before 1.0.1.6, bound once at startup to whichever exists) to the configured radius iff a lit lamp is clipped, else 0. "Lit" mirrors `TIsWorkLamp01On`: `IsWorkLamp01` above zero and `IsOff` not, which is how `CondTrigger` evaluates a req and a forbid. Because the light is a pure function of live belt state, it **cannot stay on after the lamp is unclipped or switched off** (the bug the old data-driven cond had).
- **Keeps the belt light on in lit areas.** Ostranauts 1.1 added `Crew.CheckLightVisibility`: while any static light covers a crew member, it switches off every crew lamp in `Crew._visDict` not marked `SkipOverride`, and vanilla marks only the two hand lamps. The same postfix sets `SkipOverride` on the `IsCrewArmRLamp` entry for any crew member with the belt slot, and clears `ForceDisabled` if the override had already set it, so a clipped lamp behaves like the same lamp in a hand. It is all reflection, because `CrewDTO` is private and the members are new in 1.1; on older builds it does nothing.
- **Softens the light falloff.** While lit, it writes the crew `ArmRLamp` visibility's private `fLightZ`/`nLightFalloff` fields (not exposed on the light def) by reflection, flattening the glow so it bleeds outward gradually instead of a hard bright rim. Only this belt light is touched.
- **Continuous, slot-only wear.** While a lit lamp is clipped in and the game isn't paused, it batches `StatDamage` onto the lamp (~once a second) — real wear over time, not a per-clip proxy.
- **Config** (`BepInEx/config/com.taylan.ostranauts.handsfreelamp.cfg`): light `Radius` (default 18, matching a floor lamp), `FalloffZ` (default 0.5; vanilla 0.25) and `Falloff` (default 2; vanilla 3) for softness, wear `WearRate` (a multiplier, default 1.0; an `AcceptableValueRange` slider from 0 to 10, where 1 ≈ 7 game-days of continuous lit use to break and the tiny per-second base lives in code), and an optional extra battery drain (off by default).

### Design notes / known limits
- **Shadows.** The engine has **no soft-shadow (penumbra) feature** — every light builds a hard-edged occluder mesh, so shadow *edges* are always crisp and there is no blur toggle. What the mod softens instead is the light's *falloff* (`FalloffZ`/`Falloff`), which makes the glow bleed outward gradually and read far less stark, so radius can sit at the full 18 (floor-lamp reach) without looking harsh. A carried light's shadows inherently shift as it moves; lower `Radius` and/or push `FalloffZ` higher if it still reads too harsh.
- The lamp renders on the **chest plate**. Position is baked into all four full-frame PNGs (on-body lit/off sprites, `HBbeltlamp` hitbox, `HBbeltlampIcon` icon) — `dictSlotsLayout` does not affect `bWholeBody` slot art, which the game stretches to the whole paperdoll frame. The internal slot id stays `beltlamp` (save-safe); only the art and player-facing labels moved off the belt.
- On an EVA suit, and on the Guanghan Group Respirator Suit, the wearer already has a headlamp, so the clip-on lamp adds a second (brighter) glow. The feature matters most on the Pressure Suit and the plain Respirator Suit. From 1.1 the headlamp switches off while the wearer stands in a lit area and the clip-on lamp does not; the mod leaves the headlamp as vanilla has it. A lit work lamp on the floor counts as lighting crew out to 0.7 of its radius, and the mod's radius of 18 (vanilla default 6) stretches that from about 4 tiles to about 12.6.
- **Repair while lit.** Vanilla only ships an undamage (repair) action for the *off* work lamp (`ItmToolWorkLamp01`), so a lit lamp couldn't be restored. The mod adds `ToolWorkLamp01OnUndamage` (`data/installables/`, additive) targeting `ItmToolWorkLamp01On` and looting back to the on state, so a lit lamp restores in place, and the plugin clones it for any other mod's lit lamps. The repair CT (`TIsUndamageableNotContained`) never gated on power — the on-state simply had no undamage entry.
- **Other mods' lamps keep their own beam.** The `WorkLamp01` light is the only one this mod rewrites. Every third-party work lamp so far points its item def's `aLights` at that same vanilla light, so they inherit the wider beam for free. One that ships its own light keeps whatever look its author chose, which is the right way round for a light this mod did not author. Their powerinfos *are* scaled, so a modded lamp does not get the brighter beam at a tenth of the battery cost.
- **No frozen copies of core.** Up to 0.6.2 the suits, the lamp, its powerinfo and its light were shipped as JSON overrides, which are whole copies of the core object: they froze those objects at the packaged game version and lost outright to any other mod touching them. They are now merged into the loaded defs by the plugin, so a later change to the suits or the lamp carries through and other mods compose. The mod does **not** touch the core human definition.
- **The plugin is the whole feature.** Without BepInEx no slot appears, rather than a slot that accepts the lamp and never lights it. That half-working state is what produced the 1.0-era bug reports: the data half loaded fine on its own, so the mod looked installed and simply did not work. The plugin logs `Loading [Hands Free Lamp]` and a `Definitions patched:` line, which is the first thing to check against a report of a missing slot.

## Install / test

Deploy with the game **fully closed** (BepInEx locks the plugin DLL while running):

```powershell
cd Mods\HandsFreeLamp
.\deploy.ps1              # build plugin + validate + sync data & DLL + register
.\deploy.ps1 -DryRun     # preview actions, write nothing
.\deploy.ps1 -Undeploy   # clean removal
.\deploy.ps1 -Workshop   # also stage the Workshop upload package
```

Requires the **BepInEx Mod Loader**. After launching, open **MODS** to confirm the data loaded, and check the BepInEx log for `Hands Free Lamp v… loaded.`

## Compatibility

- **Requires BepInEx.** The belt light and wear run in the plugin; without the loader the belt slot appears but does nothing.
- **Safe to add to an existing save.** A saved CondOwner rebuilds its slots from the current (modded) definition (`CondOwner.SetData` re-adds every `aSlotsWeHave` slot even for a loaded save), so suits you already own gain the Belt Lamp slot on load, and any existing or new work lamp can be clipped.
- **Removing it.** Unclip any belt lamp first, so it isn't stranded in a slot that no longer exists. Wear already taken by a lamp is a normal `StatDamage` cond and persists. The plugin sets `ArmRLamp` at runtime only (no saved cond), so no light lingers once the plugin is gone.
- **Overrides nothing.** Since 0.7.0 the mod ships no JSON copy of any core object; everything it needs on the suits, the lamps, their powerinfos and the `WorkLamp01` light is merged into the loaded defs by the plugin. Another mod changing the same objects composes rather than conflicting, and load order does not matter. Never touches the core character definition.
- **Other lamp mods.** Supported with no patch on either side, because lamps are matched on `IsWorkLamp01` + `IsClippable` rather than by name. Verified against [VerisimiliTooled](https://github.com/nemesis688/Ostranauts-VerisimiliTooled-Mod) (Fohcs), whose four brand lamps become clippable, light the suit, wear, and gain in-place repair. Their on-body sprite is the shared one, so a clipped Gott lamp draws as the Phoebus at the chest.
