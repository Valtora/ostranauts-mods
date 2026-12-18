# The mods

Published to the Steam Workshop under **Valtora**, for
[Ostranauts](https://store.steampowered.com/app/1022980/Ostranauts/) (Blue Bottle Games).
Each mod is a folder beside this one in the ostranauts-mods repository, and keeps its own `README.md`,
`CHANGELOG.md` and project notes. This folder holds only what applies across them.

`ConduitToggle`, `HandsFreeLamp`, `ShipsWater`, `TestudoSafePump`, `TileCounter`. All five are
code mods: a BepInEx plugin compiled against the live game's `Assembly-CSharp.dll`. The
middle three also ship a JSON data layer; `ConduitToggle` and `TileCounter` are plugin-only.

`AutoAirlock`, `AutoDock`, `AutoNavigate`, `EVALockers`, `MiuraEnergyShieldCapacitor`,
`OpenMyBackpack` and `PGFRepairWithRags` were retired on 2026-10-16: undeployed from the game
and their repositories deleted.

They share one architecture, so a bug found in one is usually latent in the others.
[item-lifecycle.md](item-lifecycle.md) holds the data-model traps that keep recurring, and is
the thing to read before adding or auditing any fixture. [game-updates.md](game-updates.md)
covers what a game update does to the built plugins and how to check and rebuild all of them.

## A plugin must switch itself off when its data is missing

`DataHandler.GetCondTrigger` returns the `Blank` trigger for an unknown name, `Blank` matches
every object, and a null trigger in a ship scan matches everything too. So when a mod's data
pack fails to load, a mod-defined trigger becomes "the whole ship", and anything the plugin
does to its matches lands in the save. ShipsWater v0.16.7, TestudoSafePump v0.3.5 and
HandsFreeLamp v0.8.2 gate every entry point (ticks, `LoadComplete` handlers, Harmony patches,
kiosk stocking, derelict spawns, definition patching) on their own data having loaded. Any new
data-backed mod needs the same gate.

## The game itself

Install: `C:\Program Files (x86)\Steam\steamapps\common\Ostranauts`. Vanilla data to diff
against is under `Ostranauts_Data\StreamingAssets\data`, and copying the closest vanilla
family is nearly always better than inventing structure.

The game's real version is the `bundleVersion` string inside
`Ostranauts_Data\globalgamemanagers`. The dev install flips between the public branch and the
`public_test` beta. 1.1 reached `public_test` as 1.1.0.0 on 2026-11-16 (after 1.0.1.6 and
1.0.1.10, on a public branch then at 1.0.1.5) and the public branch by 2026-11-20, at 1.1.0.4.
`BetaKey` in `steamapps\appmanifest_1022980.acf` names the branch installed.

Each mod's `mod_info.json` `strGameVersion` must be the **oldest** build the mod is confirmed
to run on, never a newer or beta build. Fight For Universe: Beyond Reach replaces the game's
mod loader and skips the data of any mod whose `strGameVersion` is newer than the running game
(`Ignoring mod '<Name>' - outdated Ostranauts version!`), while BepInEx still loads the DLL.
ShipsWater v0.16.4 to v0.16.6 declared 1.0.1.6 and lost its data for every FFU player on
1.0.1.5. Declaring an older version costs nothing: the vanilla loader never compares the
field, and the MODS screen only tints it below 1.0.0.0. So `deploy.ps1`'s "lags installed
game" warning, and `-Status` showing `LAGS`, are expected on a beta install and are not a
reason to bump.

## Writing for players

`CHANGENOTES.bbcode` in each mod is the Steam Workshop change note, a different document from
`CHANGELOG.md` with a much lower tolerance for detail and no code vocabulary. Rules and a
reference sample in [workshop-change-notes.md](workshop-change-notes.md). Name game concepts
as [terminology.md](terminology.md) says.
