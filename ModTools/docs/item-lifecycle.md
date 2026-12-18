# Item lifecycle: install, repair, damage, destroy

Every fixture in an Ostranauts mod is a family of **four condowners**: working installed,
working loose, damaged installed, damaged loose. Almost every bug found in the
[mods](mods.md) so far has been a hole in the wiring between those four, and none of them
produce an error anywhere. The action is simply absent in game.

## Gap 1: maintenance actions bind to one condowner each

An entry in `data/installables/` acts on exactly the condowner named in its `strActionCO`.
There is no inheritance and no fallback. Define repair for `ItmFooDmg` and the damaged
*loose* form has no repair action at all, however obviously it ought to.

The full matrix a complete family needs, verified against vanilla `ItmAirPump02*`:

| Action | Working installed | Working loose | Damaged installed | Damaged loose |
| --- | --- | --- | --- | --- |
| install | - | yes | - | yes (`strBuildType` empty, so not in the build menu) |
| uninstall | yes | - | yes | - |
| repair | - | - | **yes** | **yes** |
| undamage | yes | yes | - | - |
| dismantle | yes | yes | no | no |

Vanilla deliberately omits dismantle on the damaged forms, so that pair of blanks is
correct rather than another gap.

## Gap 2: damage is a two-stage chain, not one step

`aUpdateCommands` entry `Destructable,StatDamage,<ACT>,StatDamageMax,1.0` fires `<ACT>`
when `StatDamage` reaches `StatDamageMax`. `<ACT>` resolves through three hops:

```
ACT name          -> loot, strType "interaction", aCOs: ["MS... =1.0x1"]
MS... name        -> interaction with objLootModeSwitch: "<loot>"
<loot>            -> strType "item"; aCOs = the replacement condowner,
                     aLoots = whatever spills onto the deck
```

The trap is the engine's generic `ACTMechDestroy`. It is the obvious thing to reach for,
it resolves fine, and it turns the item straight into `ItmMechDestroyed` random scrap. Put
it on a **working** form and the item skips its damaged state entirely: full condition to
scrap in one hit. Only the **damaged** forms should point at a destroy ACT.

Vanilla's shape, worth copying literally:

- working form -> `ACT<Foo>Damage` -> becomes the damaged condowner, spilling a fraction
  of the components that repairing it will cost.
- damaged form -> `ACT<Foo>Destroy` -> becomes a small trash-and-steel shell loot.

Vanilla also gives the damaged form a **much larger** `StatDamageMax` than the working one
(air pump: 4 working, 11 damaged), so a wreck is harder to finish off than an intact unit
is to break. A flat value across all four forms is a balance bug once the damaged stage is
reachable.

## Why these two compound

Get the damage chain wrong and the damaged condowners become unreachable through normal
play. Nothing in the game can produce one, so every gap in *their* action coverage stays
invisible. In TestudoSafePump the missing loose repair survived four releases behind
exactly that: the only thing that ever created a damaged unit was the mod's own derelict
spawn code.

So when auditing a mod, check the damage chain **first**. It is what makes the rest of the
damaged-state surface testable at all.

## Gap 3: job speed is a loot name, and vanilla changes it

How fast an install, uninstall, repair, undamage or dismantle job advances is not
`fDuration` (0.001 on every vanilla and mod entry). It is the loot named in
`strAllowLootCTsThem`, applied each work tick: `CONDInstallProgressx25` is
`TUpInstallProgress=1x25`, `CONDUndamageProgressx5` is `TDnStatDamage=1x0.03125`, and so on.
Ostranauts 1.1.0.0 made "all work progress much faster" by moving every vanilla installable
to faster loots, while keeping the old ones defined:

| Job | Up to 1.0.1.x | From 1.1.0.0 |
| --- | --- | --- |
| install | `CONDInstallProgressx5` | `CONDInstallProgressx25` |
| uninstall | `CONDUninstallProgressx5` | `CONDUninstallProgressx25` |
| repair (damaged form) | `CONDRepairProgressx5` | `CONDRepairProgressx25` |
| undamage (restore) | `CONDUndamageProgress` | `CONDUndamageProgressx5` |
| dismantle | `CONDDismantleProgress` | `CONDDismantleProgressx5` |

The left column is what every mod installed here used through September 2026, copied from
vanilla at the time; nothing shows the right-hand names before 1.1.0.0. A mod that copied the
old names still works, at a fifth of the vanilla pace, with no error anywhere. So after a game
update, diff the progress loot of each mod installable against the vanilla entry for the same
job type, the same way as any other copied field.

Naming the new loots in data is not the fix while the oldest supported build lacks them:
`DataHandler.GetLoot` returns an empty `Loot` for an unknown name, and an empty loot adds no
progress, so every job would stall there. The data mods instead name loots they own
(`CONDShipsWater*Progress`, `CONDSafePumpTestudo*Progress`, `CONDHandsFreeLampUndamageProgress`),
shipped at the old rates, and the plugin copies into each one, at load, the `aCOs` of the loot
the vanilla fixture it was modelled on names on the running game (`Fridge01`, `AirPump02`,
`ToolWorkLamp01Undamage`). The `Loot.aCOs` setter re-parses the loot units, and interactions
hold the shared `dictLoot` instance, so the new rate reaches every job. A new fixture should
do the same.

## How to check it before deploying

`deploy.ps1` validates JSON **syntax only** (strict `System.Text.Json`, catching trailing
commas). It does not resolve names, so a reference to a condowner or loot that does not
exist deploys clean and fails silently in game.

Resolve the chain yourself: load the mod's `data/**/*.json` over the vanilla set at
`C:\Program Files (x86)\Steam\steamapps\common\Ostranauts\Ostranauts_Data\StreamingAssets\data`,
then walk every `Destructable` command through ACT, mode switch, loot and condowner and
assert each name exists. Vanilla's own `interactions/interactions_encounters.json` contains
a stray control character and will not parse with a strict reader, so skip it rather than
treating it as a finding.

Diff against the closest vanilla family before inventing structure. `ItmAirPump02*` is the
reference for a wired, powered, installable HVAC fixture.
