# How the game works, for modders

Findings from building the mods in this repository, most of them checked against a
decompile of `Assembly-CSharp.dll`. They were verified on builds from 0.15 through 1.1, so
treat method names and behaviour as a starting point after a game update, not as settled.
Decompile with `ilspycmd <path to Assembly-CSharp.dll> -o out` and search the output, or
use dnSpy.

Start with the [Official Ostranauts Modding Guide](https://steamcommunity.com/sharedfiles/filedetails/?id=3748342946)
on Steam. It covers Workshop versus local mods, the data layout and uploading. The live
`StreamingAssets/data/` folder is newer than the guide and has several data types it never
mentions. [item-lifecycle.md](item-lifecycle.md) covers the install, repair and damage wiring
of fixtures, and is not repeated here.

## Where things are

| What | Path |
| --- | --- |
| Game install | `C:\Program Files (x86)\Steam\steamapps\common\Ostranauts\` |
| Core data, to copy from | `Ostranauts_Data\StreamingAssets\data\` |
| Core images | `Ostranauts_Data\StreamingAssets\images\` |
| JSON schemas | `StreamingAssets\data\schemas\` |
| Active mods and `loading_order.json` | `Ostranauts_Data\Mods\` |
| Sample mods | `SampleMod.zip`, `SampleWorkshopMod.zip` in the install root |
| Code to patch | `Ostranauts_Data\Managed\Assembly-CSharp.dll` |
| BepInEx plugins | `BepInEx\plugins\` in the install root |
| Log, settings, saves | `%USERPROFILE%\AppData\LocalLow\Blue Bottle Games\Ostranauts\` (`Player.log`, `settings.json`, `Saves\`) |

Never edit core files. Override them from a mod.

## The data model

Every folder under `data/<type>/` holds JSON arrays of objects keyed by `strName`. The game
loads `core` first, then every entry in `loading_order.json` in order, and a later object
with the same `strName` and type replaces the earlier one whole. There is no field merge.
To change one field of a core object, copy the entry, keep `strName` and the fields you
change, and load after `core`. To remove core data, add its path to `aIgnorePatterns`.

The vocabulary, in the guide's terms: `condowners` are nouns (every object and person),
`conditions` and `conditions_simple` are adjectives (stats), `interactions` are verbs,
`condtrigs` are tests such as `TIsRed` (with `TUp`/`TDn` raising and lowering stats), and
`condrules` raise conditions as others cross thresholds. `items` hold sprites and grid
placement, `ships` hold layouts and `cooverlays` hold variants of base parts.

Field names carry Hungarian prefixes: `str`, `n`, `b`, `a` for array, `map` for a key/value
list, `json` for a nested object. Condition strings are `"<Cond>=<value>x<count>"`, as in
`"IsSystem=1.0x1"`. The game rejects JSON with trailing commas, so validate strictly before
launching; `deploy.ps1` does.

A starting condition with a count of zero, such as `StatLiqH2O=1.0x0`, does nothing. The
parser skips zero amounts, and any condition whose count falls to zero is removed from the
object. So an empty tank carries no water stat at all, and the tooltip, which draws one row
per present stat, drops the gauge when a tank drains. ShipsWater keeps the row with a
tooltip patch (`ShipsWater/plugin/src/TooltipPatch.cs`); a small nonzero floor would leak
water into every calculation that reads the stat.

## Code mods

A code mod is a `netstandard2.1` class library referencing `Assembly-CSharp.dll` and the
BepInEx core DLLs, with a `[BepInPlugin]` class that applies Harmony patches. BepInEx is a
separate install; players get it from the
[BepInEx Mod Loader](https://steamcommunity.com/sharedfiles/filedetails/?id=3741030124)
Workshop item. Common patch targets are `Item`, `CondOwner`, `DataHandler`, `Character` and
`Ship`. The community wiki has a
[BepInEx modding guide](https://ostranauts.wiki.gg/wiki/Modding/BepInEx_Modding).

`DataHandler.LoadComplete` is a public static event that fires once per launch, after every
mod's data has merged. The data is never re-read in a session, so changes made to the
merged dictionaries in that handler last until the game closes. Most of the runtime tricks
below hang off it.

Avoid ALT in hotkeys. Holding ALT highlights every interactable object, so an ALT shortcut
flashes the overlay each time it is pressed. The mods here use CTRL.

Two `Config.Bind` calls with the same key name show as two rows in a config manager, even
in different sections. Give every entry its own name.

## Fixtures and items

**Use points.** Anything a character uses in place (a sink, a shower, a panel) needs a
`mapPoints` use point on a walkable tile beside it, or the action fails with "Can't get
to". The interaction names it through `strTargetPoint`. Offsets are pixels from the item's
anchor, 16 to a tile, so `"use,0,-16"` is one tile south. The core sink, `ItmSink01`, is the
model for a drinkable fixture.

**Approach side.** `aSocketForbids` marks the clear tile a character approaches from with
`TILObstructionDismount`. It has to sit on the same side as the use point and the open side
of the sprite. The socket masks are a ring one tile larger than the footprint on each side,
row-major, with row 0 at the top of the world; `aSocketAdds` covers only the footprint, and
its length sets the item's height. Placement rotates sprite and masks together, so a
mismatch in the default orientation carries through all four. Ship's Water's shower copied
the toilet's masks, whose use point is on the top, while the shower opens at the bottom, and
it could not be placed against a wall until the dismount tiles moved.

**Two forms, two sprites each.** Every installable is two condowners: the installed `ItmX`
and the loose `ItmXLoose`. Kiosks and inventories show the loose one, so an art change to
the installed sprite alone looks like it did nothing. Each form can also carry wear art in
`strImgDamaged` on its item definition, blended over the base sprite as `StatDamage` rises;
set `strDmgColor` to `DamageTintNone` to show the art without a colour wash. That is a
separate system from the swap to a `Dmg` condowner at full damage, which item-lifecycle.md
describes. A full art pass touches four sprites per item.

**Loose forms are their own objects.** Installing replaces the loose object with a fresh
one from the installed template, so conditions copied from the installed form onto the
loose one cause bugs. `IsHiddenInv` on a loose item makes it vanish inside any container.
Container fields on a loose item make it a container someone can fill. Model the loose form
on a plain core loose item.

**Drag handle.** A cumbersome loose item needs `"mapSlotEffects": ["drag", "Blank"]` or it
cannot be picked up or moved. Pocketable items use hand slots and do not need it.

**Liquid capacity.** A liquid container holds `nContainerWidth` by `nContainerHeight` cells
of 0.5 L each: 2 by 2 is 2 L, the core flask's 4 by 2 is 4 L. Any `StatLiqH2O` or
`StatVolume` stat on the same object is a separate number.

## Power

A powered consumer lists input nodes (`PowerA`, `PowerB` and so on) in `aInputPts` and
`mapPoints`. Each tick the game converts each node to a tile and draws from the generators
and batteries connected to it. A node only connects if its tile holds a conduit (`IsPowerPath`)
with an unbroken cardinal chain back to a live reactor or battery. A wall does not carry
power. Put nodes on the tiles just outside the body, where a conduit runs beside it, as
core devices do: the 2 by 2 heater `ItmHeater01` uses two nodes on its west edge, at
`-24,8` and `-24,-8`.

What has to line up for a device to latch `IsPowered`:

- `aTickers: ["Power"]`. The ticker grants `IsReadyUsePower`, which `strUsePowerCT`
  (`TIsReadyUsePower`) requires before any power is drawn.
- Non-null `strIntPowerOn` and `strIntPowerOff` in the `powerinfos` entry. The latch sets
  `IsPowered` only when the power need is met and `strIntPowerOn` is set. The interactions
  can be no-ops; the latch is set before they are queued.
- No `IsOverrideOff` or `IsSignalOff`. Either one forces the device off. The on/off panel
  writes `IsOverrideOff`, a signal wire writes `IsSignalOff`, and both persist in the save.
- For a device that takes signals as well, everything core devices carry together:
  `IsPowered` and `IsSignalable` in `aStartingConds`, `Electrical,Electrical` in
  `aUpdateCommands`, the Power ticker, `jsonPI`, and an `Electrical` entry in
  `mapGUIPropMaps`. Diff it field by field against `ItmHeater01` or `ItmAtmoScrubber02`.
  `strShutDownCT` appears in core data but the code never reads it.

The trap that cost the most time: **an object loaded from a save takes its tickers from the
save**, not the template. Adding `aTickers` to the JSON later never reaches units already
installed, so they never get `IsReadyUsePower` and never power on, with no error. Conditions
also come from the save, while `mapPoints`, `jsonPI` and `aUpdateCommands` reload from the
template each launch. Either reinstall the unit or add the ticker from a plugin;
`ShipsWater/plugin/src/Recycler.cs` does the latter.

A lit and an unlit look are two condowners (`ItmX` and `ItmXOff`) swapped by the power
mode-switch interactions. The `GUIOnOff` panel is two-state only; a third "auto" state is
not something data can build. In the power overlay, a grey bolt on every device means the
grid is down, usually a reactor switched off or batteries drained, before it means a mod
bug.

## Crew behaviour

Crew pick autonomous actions through two separate systems, and which one governs a need
decides what a mod can change.

**Pledges** handle drinking, eating, sleeping, breathing, suits and combat. They run every
tick regardless of shift. `PledgeDrink` and the eating pledge find a target through
`BasePledgeFindItem.FindItem`, which checks the character's own inventory first with no
reachability test, and only then searches the ship, taking the first match from an
unordered set. That is why crew drink from their pockets before walking to a sink. Changing
it takes a Harmony patch (`ShipsWater/plugin/src/DrinkPatch.cs`).

**`CondOwner.GetMove2`** handles everything without a pledge, hygiene and the toilet among
them. It picks from the history of interactions the character has learned for the need, and
only considers one with a negative learned average, `bOpener` true, `bHumanOnly` false and a
passing `CTTestUs`. A new interaction with no history is never chosen, and nothing in the
game explores. Of the candidates, it takes the first in dictionary order that has a
reachable target, so order decides the winner, not how negative each average is.

New characters copy their history from one shared profile in `data/ai_training/`: `Abner`
for every human, `Robot` for every robot. Crew loaded from a save keep their own. To get a
new interaction used, a plugin seeds it into the shared profile at `LoadComplete` and into
living crew each tick, ahead of the fallback and less negative than it.
`ShipsWater/plugin/src/Hygiene.cs` does this for the shower, and its opt-in diagnostic shows
how to observe the choice without changing it: `CheckWalk` moves the character and
`Interaction.Triggered` can reserve items, so a read-only check uses neither.

`GetMove2` only runs off the Work shift. A new game puts the player character on Work around
the clock, so the player eats and drinks but never showers or uses the toilet on their own,
while hired crew with free hours do. The fix is the player's schedule in the crew roster.

## Shops and loot

For a mod item to be sold at a kiosk:

1. Ship an item loot for it, such as
   `{ "strName": "ItmX", "strType": "item", "aCOs": ["ItmX=1.0x1"], "aLoots": [] }`. The
   game builds these only for core items, and a pool that references a missing one gets
   `Blank` (`Player.log`: "expected loot: ItmX but got Blank"). The item still spawns from
   the debug editor, which is the tell.
2. Add it to the kiosk's pool. A code mod can do this at `LoadComplete` by assigning a new
   array to the pool's `aLoots` (the setter re-parses it), which works in any load order;
   see `ShipsWater/plugin/src/KioskStock.cs`. A data-only mod has to override the whole
   pool and load after other mods that change it.
3. Restock the kiosk to see it: give it the `ForceRestock` condition, wait for the restock,
   or start a new save.

Appending at runtime is safe only for lists where order does not matter and a missing entry
is harmless, as in shop pools. Some lists are first-match-wins: the fast-forward tick list
`ACTFFWDContextPayloads` stops at the first payload whose trigger fires, so an appended
specialised entry sits behind the generic one and never runs. Keep those as data overrides,
where you control the position.

**Prices.** An item's price is `StatBasePrice` in its condowner's `aStartingConds`, written
`StatBasePrice=1.0x<price>`. The price a player pays at a kiosk is the vendor's
`DiscountSell` multiplier (above 1, usually 1.2 to 3) times 1.25 for pristine stock times a
market modifier times `StatBasePrice`. Mod items have a market modifier of 1. When selling,
the multiplier is `DiscountBuy` (0.4 to 0.75), and condition scales the price: pristine 1.25,
like new 1.0, used 0.75, worn 0.5, trashed 0.25. Because the vendor multiplier varies by
kiosk, pick a reference kiosk when setting a mod price.

**Derelict loot.** Ship templates place invisible `SysLootSpawner<Category>` objects. Each
points through a GUI prop map in `guipropmaps.json` to a pool `ItmLootSpawn<Category>` in
`loot/loot.json`, rolled when the derelict spawns. In a loot entry, `|`-separated units are
cumulative probability bands, one picked per group. Reactor parts are not loot: they are
fixtures baked into some templates, damaged or destroyed once per derelict by `Ship.BreakIn`,
whose strength is the derelict's `fBreakInMultiplier`.

**The economy.** Ship value is the sum of installed item prices, scaled by condition and by
room, and tripled if the ship has any O2 pump. Since the player mostly sells salvage, raising
prices across the board raises income as well as costs. Mortgage interest, the 17.5% late
fee per missed payment and the absence of repossession are in code; principals, licence
tiers, rewards and kiosk discounts are in data (`lifeevents`, `ledgerdefs`, `loot`).

## Runtime tricks

**Config into data.** To make a data value player-configurable, rewrite the merged loot at
`LoadComplete` and on `SettingChanged`:
`DataHandler.dictLoot[name].aCOs = new[] { "Cond=1.0x" + value.ToString(CultureInfo.InvariantCulture) }`.
The setter re-parses the units both loot paths read, and interactions hold the same `Loot`
instance. Keep the default in the data file so the mod still works without BepInEx.

**Counting events.** To react to a finished interaction from a timer tick without Harmony,
have the interaction raise a hidden persisted stat by one, then read and zero it in the tick.

**The refuel kiosk.** `GUIStationRefuel` hardcodes its services, so a data mod cannot add
one. It already has a dead "Blackwater" row: priced and counted in the totals, but set up
with zero capacity and no fill step. Ship's Water revives it as potable water with two
Harmony postfixes (`ShipsWater/plugin/src/KioskPatch.cs`).

## Deploying and the Workshop

- The MODS screen lists only mods registered in `loading_order.json`. A plugin-only code mod
  loads from `BepInEx\plugins\` but needs a shell folder in `Mods\` to be uploaded.
  `deploy.ps1` builds the shell and registers it as `<Name>|edit`, which turns the mod's
  Open Folder button into Upload.
- `loading_order.json` must stay a top-level JSON array. As a bare object, the game falls
  back to no mods and rewrites the file from Workshop subscriptions, dropping every local
  entry. PowerShell 7's `ConvertFrom-Json` unwraps a one-element array, which is how it
  broke once; read it with `-NoEnumerate`.
- The first upload writes `strWorkshopID` into the staged `mod_info.json`. Copy it back, or
  the next upload creates a second item. `deploy.ps1` does this.
- Steam shows `strNotes` as the item description, in BBCode. A BepInEx dependency cannot be
  declared in `mod_info.json`; add it on the Workshop page under Required Items.
- The upload sends the staged folder as it is on disk, including its DLL. Run
  `deploy.ps1 -Workshop` before every upload, or a stale DLL ships under a current version
  label. Players' `BepInEx\LogOutput.log` shows the real DLL version.
- Close the game before deploying a DLL, since the running game locks it. In mid-2026 builds,
  quitting after a save crashed and left a hidden `Ostranauts.exe` holding the lock, so a
  deploy kept the old DLL while data updated. If a code change seems to do nothing, check
  Task Manager.
