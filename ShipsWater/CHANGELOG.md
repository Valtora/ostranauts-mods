# Changelog

Player-facing change notes per Workshop upload. Paste the bracketed-list form into
Steam's change-note box (Change Notes → Edit on the matching update).

## v0.16.13 - 2026-11-29 (kiosk water fixes)

Three fixes to the refuel kiosk's water row, from Slomes' reports. Built and unit-tested; not yet tested in game.

```
[h1]v0.16.13 - Kiosk water fixes[/h1]
[list]
[*][b]Fixed:[/b] water bought at the refuel kiosk was not delivered when the same purchase also paid money back to you, which can happen with mods that let the kiosk buy from you. Water now arrives whenever you are charged for it.
[*][b]Fixed:[/b] with full water tanks, every Submit at the refuel kiosk paid you 0.01 cr. The water row can no longer pay out.
[*][b]Fixed:[/b] the water slider jumped back to empty after each purchase. It now starts at your current fill.
[/list]
Thanks to Slomes for the reports.
```

## v0.16.12 - 2026-11-23 (balance pass: realistic water use, cheap filters, resale fix, market price)

The first real balance pass, started by Slomes' question on Discord about why kiosk water cost so little next to the base game's drinking water. Defaults now follow NASA and ISS figures, and every balance change has its own setting. Tested in game on Ostranauts 1.1.0.4.

```
[h1]v0.16.12 - The balance pass[/h1]
Water use, recycling and prices now follow real spacecraft figures, and every change has its own setting. Thanks to Slomes for the question that started it.

[h2]New defaults[/h2]
[table]
[tr][th]Setting[/th][th]Was[/th][th]Now[/th][/tr]
[tr][td]Shower[/td][td]35 L[/td][td]6 L[/td][/tr]
[tr][td]Toilet flush[/td][td]6 L[/td][td]1 L[/td][/tr]
[tr][td]Drinking water per crew a day[/td][td]1.5 L[/td][td]2.5 L[/td][/tr]
[tr][td]Thirst Multiplier[/td][td]1.25[/td][td]1.0 (vanilla)[/td][/tr]
[tr][td]Recycler recovery[/td][td]60%[/td][td]98%[/td][/tr]
[tr][td]Recycler throughput[/td][td]120 L a day[/td][td]60 L a day[/td][/tr]
[tr][td]Filter life[/td][td]6,000 L[/td][td]130 L (about 2 weeks for one crew)[/td][/tr]
[tr][td]Filter price[/td][td]3,000 cr[/td][td]450 cr[/td][/tr]
[/table]
Settings you never changed move to the new defaults when you load in. Values you set yourself are kept.

[h2]Water[/h2]
[list]
[*][b]Drinking water feeds the recycler.[/b] 95% of each drink taken aboard goes to the waste tank ([b]Drinking Water Returned As Waste[/b]).
[*][b]Tap drinks cost more tank water.[/b] 0.42 L each ([b]Water Per Drink[/b]). Rations still hold 0.25 L.
[*][b]Tap water can't be resold.[/b] Sink and fountain water is worth 0 to vendors and no longer stacks with bought water ([b]Tap Water Has No Resale Value[/b]).
[*][b]New tanks arrive empty.[/b] Fill them at a refuel kiosk.
[*][b]Lowering a tank capacity keeps your water.[/b] An over-full tank just takes no more until you use it down.
[/list]

[h2]Filters and salvage[/h2]
[list]
[*][b]Filter Life[/b] is now a setting. Filters you already own rescale to it.
[*]Derelicts can carry 1 to 3 spare filters ([b]Derelict Spare Filter Chance[/b]), and salvaged recyclers usually have one loaded. You can run on scavenged filters alone.
[*]Kiosks stock 20 filters at a time.
[*]Fixed: a salvaged filter could hold more than a new one.
[/list]

[h2]Prices[/h2]
[list]
[*]Tanks cost 150 cr per tile: Small 150, Medium 600, Large 1,350. Waste tanks 120, 480 and 1,080. Shower 600.
[*][b]Hardware Price Multiplier[/b] scales the price of every Ship's Water item.
[*][b]Water Price Multiplier[/b] now goes up to 120x.
[*][b]Water Price Source[/b]: set it to Market to price kiosk water from the station's cargo market, for economy mods. It has its own [b]Market Water Price Multiplier[/b].
[/list]

[h2]Other[/h2]
[list]
[*][b]Crew Prefer Shower[/b] lets crew wash with wipes as in the base game.
[*]The config manager is reordered with clearer descriptions. Debug options are under Tools and Debug.
[*]Verbose Logging is now off by default.
[/list]
```

### Design record - tap water has no resale value

**Cause.** `Plumbing.StockDispenser` mints vanilla `LiquidWater` (`StatBasePrice` 150 for 0.25 kg) into ship sinks, the Small and Medium tank fountains, and the plain sinks of docked stations, and tags each serving `IsShipsTapWater`. A serving costs 0.25 x 5.6 x 1.5 = 2.1 cr of kiosk water at the default price, and the station servings cost nothing. Every vendor buy trigger chains `TIsBarter`, and several accept anything it does not forbid, so a serving sold at the OKLG supply kiosk (x0.4-0.5), every station scrap kiosk (x0.25-0.7), the Aerostat scrap kiosk (x0.9-1.25), the Flotilla Broker (x0.4-0.9) and Organizer (x0.5-1.0) and the furnishings kiosks (x0.08-0.2), before the station's `AnyWater` market modifier. The cargo-pod market holds abstract stock filled only by the station, so there was never a route from a physical serving into a pod.

**Fix.** `TapWaterValue` adds two postfixes while `Kiosk > Tap Water Has No Resale Value` is on (the default). `CondOwner.GetBasePrice(string)` returns 0 for an item carrying `IsShipsTapWater`. Every vendor row, the tooltip, the PDA price overlay and room and ship value read the instance price through it, after `StatBasePrice` and the market modifier, so one override covers every buyer, mod vendors included. The price is exactly 0 rather than the kiosk cost, because a cost price still profits at the Aerostat scrap kiosk and on free station water. `CondOwner.CanStackOnItem(CondOwner)` returns 0 when exactly one of the two items is tagged. Stacking is decided by `strCODef` alone, and the trade window keys a row, tests the vendor's buy rule and prices the whole stack from the head item (`GUITrade.AddSingleRow`, `GUITradeRowBase.GetPrice`), so without the guard a tap serving under a vanilla head would sell at 150. Tap with tap and vanilla with vanilla stack as before. Both postfixes read the toggle on every call, so it switches live with no re-patching, and both are gated on `ModData.Loaded` like every other patch.

The serving stays `LiquidWater` with the same conds, so `PledgeDrink`, `SeekDrink`, dispensing, hygiene, `DrinkPatch` and `UninstallWaterPatch` are unchanged. Existing saves need no migration: the tag is on every serving the mod has minted, and the save writes conds per instance and the loader restores them. Vanilla water, including the self-restocking trader sinks this mod skips, is untouched. If the mod is removed, tagged servings go back to 150.

**Install.** Applied by hand (`TapWaterValue.Install`, from `Plugin.ApplyPatches`), not by `[HarmonyPatch]` attributes. Each target is looked up by exact parameter and return type through `System.Reflection`. A missing or changed `GetBasePrice` logs a warning and installs neither patch, because the stack guard alone would only split stacks for no benefit. A missing `CanStackOnItem` logs a warning and keeps the price fix. Both signatures were checked against the installed 1.1.0.4 `Assembly-CSharp.dll`: `double GetBasePrice(string targetMarket = null)` and `int CanStackOnItem(CondOwner objIncoming)`, public, non-virtual.

**Known edges.** A stack that already mixes tap and vanilla water in a save keeps its mixed state and sells at its head item's price until it is split. The same goes for stacks formed while the toggle was off. A vendor still holding tap servings it bought before this change would sell them back at 0 (inferred from the price path, not tested). Each is bounded by servings that already exist and none of them mints new value.

### Design record - realistic water use, drinking water to waste, recycler and filter

**Sources.** Shower 6 L: the NASA Ames brine-processing test, a water-limited shower of about 6 kg per event (ICES-2015-202, Table 3). NASA's Baseline Values and Assumptions Document (BVAD, NASA/TP-2015-218570 Rev 2, 2022, Table 4-20) gives 1.08 kg a crew-day for showering on a footnote that assumes one shower a week, about 7.6 L a shower; the game washes about daily, so 6 L a wash is a playable middle rather than BVAD's daily total (about 1.1 L). Flush 1 L: marine and aircraft vacuum toilets use about 0.8 to 1.5 L a flush (Evac, Wartsila, a US Coast Guard table; manufacturer figures seen as search excerpts only), and the game flushes once a day, on defecation. Drinking 2.5 L a day: NASA-STD-3001 Vol 2 sets a minimum of 2.5 L a crew member a day for drinking and food rehydration, and BVAD Table 4-20 splits it as 2.00 kg drinking plus 0.50 kg food water. The game has no food water, so the whole 2.5 L is drunk. Recovery 98%: NASA reports 98% total water recovery on the ISS with the Brine Processor Assembly, 93-94% without it (the ISS stream is urine, humidity condensate and flush water, not shower water). Drinking water returned: BVAD puts ISS urine at 1.2 and crew humidity condensate at 2.27 kg a crew-day against about 2.5 drunk, and the ISS recovers both, so nearly all drinking water reaches the waste stream; 0.95 leaves a little for what the model does not track. Filter 3,600 L: the ISS multifiltration bed passed its first ionic breakthrough at about 8,000-9,000 lb (3,600-4,100 L), its second at 5,700-7,300 L (ICES-2022-098, and the 2026 ISS water status paper). Throughput 60 L/day is not a sourced figure: it sizes one recycler for six crew at about 9 L of waste each a day, between the ISS's actual 24.5 L/day and its about 106 L/day ceiling.

**Defaults.** Shower 35 -> 6 L, flush 6 -> 1 L, thirst 1.25 -> 1.0, recovery 0.60 -> 0.98, throughput 120 -> 60 L/day, all keeping their keys and ranges. New: `Balance > Water Per Drink` (0.25-2.0, default 0.42), `Recycler > Drinking Water Returned As Waste` (0-1, default 0.95) and `Recycler > Filter Life` (500-20,000 L, default 3,600; the filter pass record below moved it to 50-20,000 L, default 130). The two water-loop keys sit in Recycler, next to Recovery Fraction and Water Processed Per Day, because they only matter to a ship running a waste tank and recycler; Water Per Drink sits in Balance with the other per-use costs. Per crew-day that is about 2.5 L drunk, 5.8 L showering and 1 L flushing (at the vanilla cadence of about 0.96 washes and flushes a day), and about 9.1 L to waste. `Plugin.MigrateBalanceDefaults` moves each of the five changed entries still exactly on its old default, and keeps any tuned value, for config files stamped v0.16.11 or earlier (unstamped files too, a no-op on a fresh install). It gates on 0.16.12, so the release must carry PluginVersion 0.16.12 or later; until the bump a dev build re-runs it each launch. Reset All Settings To Defaults and the config self-heal cover the new keys with no change, because both walk every bound entry.

**Drinking volume.** `Plumbing.StockDispenser` gates and draws `Balance.DrinkLitres()` per tap serving instead of a fixed 0.25 L. The serving is still vanilla `LiquidWater`, so a drink is still one item: the drink AI, `DrinkPatch`, `TapWaterValue` and the satiety per drink are unchanged, and the extra litres are the serving's real volume. The setting cannot go below 0.25 because `UninstallWaterPatch` folds each serving back at 0.25 L, so a fold-back never refunds more than the serving cost and free station servings can't be laundered into tank water. Pocket rations stay 0.25 L a drink, so a crew on rations drinks about 1.5 L a day; the gap is invisible in play. Each serving minted from the tanks is stamped with what it cost (`StatShipsTapLitres`, a hidden stat defined in `conditions_shipswater.json`, saved per item). A hand-wash with a tap serving costs the same as a drink.

**Thirst.** 1.25 did not raise drinking: a drink removes 5 hydration (`CTDrinkAllowThem`) and the overshoot below zero is lost, so 1.0 and 1.25 both drink every 4 h (6 a day). It only shortened time to death without water from about 72 h to 57.6 h. The data override `CONDTickHydration` x1.25 is deleted rather than set to 1.0: a no-plugin install gets vanilla either way, and deleting it drops one core override, so another mod's hydration change now wins in data. In the plugin, `Balance` captures the vanilla `CONDTickHydration` and `CTDrinkAllowThem` as loaded and puts them back exactly while thirst is 1.0. Away from 1.0 it writes the tick as `StatHydration=1.0x<thirst>` as before, and rewrites the drink's `TDnHydration` 5 -> 4 in memory, only if it is still 5, so drinks a day follow the thirst (7.5 at 1.25, from `WaterMath.DrinksPerDay`) instead of stepping at 1.334, 2 and 4. Another mod's drink value is left alone and logged. No separate key; it rides on Thirst Multiplier.

**Drink return.** `DrinkReturn` patches `Interaction.ApplyEffects(List<string>, bool)`, where every water drink's reply `SeekDrinkAllowWater` (in the `aInverse` of `SeekDrink`, `SeekDrinkHydratorNotThirstyPlayer` and `SeekDrinkAirtight`) applies `CTDrinkAllowThem` to the drinker and removes the water. The prefix compares `strName` and, for a water drink, records the drinker's ship and the litres (the serving's `StatShipsTapLitres`, else its `StatMass`, capped at 2 L) while the item is still in `aLootItemRemoveContract`. The postfix deposits `share x litres` through the new `Plumbing.DepositWaste` once the removal loop has run (it nulls the contract), and only if the ship is one of `PlayerShips`. So the return never exceeds what the drink cost: free station servings, servings minted before this change and rations return a share of 0.25 L. A drink on a station or an NPC ship, or with no Waste Water Tank aboard, returns nothing. Nothing is saved. Coffee is not counted (the coffee machine draws no tank water). Applied by hand like `TapWaterValue`: an exact-signature lookup plus a type check of `strName`, `aLootItemRemoveContract`, `objUs` and `objThem`, checked against the installed 1.1.0.4 `Assembly-CSharp.dll` (`public void ApplyEffects(List<string> aLog = null, bool isCancelIa = false)`, non-virtual; two public fields and two public properties of the expected types). A mismatch logs a warning and disables only this. Both bodies run in their own methods inside try/catch, so a member a future build reshapes throws inside the catch, not in every interaction. Not verified on 1.0.1.5, where the same check applies.

**Recycler.** The arithmetic moved out of `Recycler.ProcessOne` and its private `DrawStat`/`FillPotableTanks` into `WaterMath.Recycle`, over the shared `Plumbing.CoTank` adapters. The rules are unchanged: process `min(throughput x dt, waste, filter litres, room / recovery)`, deposit `processed x recovery` largest tank first, wear the filter by the litres processed, hard stop at 0. The fill still runs down to 0.0001 L, which `WaterMath.Deposit` now takes as an optional stop (its default stays 0.01 for the shower and toilet), because one tick at 60 L/day is about 0.002 L.

**Filter life.** A filter's wear is its own `StatWaterFilterLife`, saved per item (6,000 on a fresh one, worn one point per litre until now). The stat stays on that scale and is read in litres at the configured life (`WaterMath.FilterLitres`, `FilterStat`), so changing Filter Life rescales every filter at once, loaded or in storage, each keeping its share. At the 3,600 default a fresh filter from an older save holds 3,600 L and one with 3,000 points left holds 1,800 L. The alternative, keeping saved filters at their absolute litres, would have needed a per-filter rating stamp and left spares in storage reading the old scale until loaded. The tooltip gauge rescales the shown number (`Patch_NumbElement_SetData`), the recycler log shows litres, the description quotes the live value (`Descriptions`), and derelict filters spawn with a share of a new filter's life (see the config pass record below). The filter pass record below moved the default to 130 L; the scale and rescaling are unchanged.

**Water.** With every default, a crew member costs about 0.3 L a day net while the recycler keeps pace and the potable tanks have room, and a 3,600 L filter lasts about 400 crew-days (both inferred; at the filter pass's 130 L, about 14). `WaterMath` gained `ServingLitres`, `DrinksPerDay`, `ReturnedLitres`, `Room`, `Recycle`, `FilterLitres` and `FilterStat`, with tests, including a randomised loop test that drawing servings, returning a share, washing, flushing and recycling never leave the tanks and waste together with more water than before any step.

### Design record - config pass: soft tank cap, empty new tanks, salvaged filter, layout, Crew Prefer Shower

From a full audit of the 32 config entries. Every entry reached its effect and every code clamp matched its declared range; the faults were hazards, wording and layout. No key was renamed and no entry changed its saved section.

**Soft tank cap.** `Plumbing.RunShip` called `WaterMath.ClampToCapacity` on every potable and waste tank each tick, and capacities are read live, so dragging a capacity slider below a tank's level, or Reset All Settings To Defaults on a tank above its default, destroyed the excess. The clamp is gone. A tank over its cap is drawn from as usual, and every path that adds water already measured room as capacity minus contents and skipped a tank with none: `WaterMath.Deposit` (shower, toilet and drink waste, recycler output, and now the kiosk sale), `RefillBuffers` and `Room`, which feeds the recycler's room check. The Fill All Water Tanks trigger skips a tank at or over its cap. The kiosk row used the sum of capacities as its ceiling, so an over-full tank's excess ate into the room offered in the others, and `GUIStationRow.Init` hides the slider once on-board exceeds the ceiling; it now uses `WaterMath.FillCeiling`, each tank's capacity or its contents when more, so it offers exactly the room in tanks under their cap. A player sees the real litres on an over-full tank's tooltip (100.0 L on a tank described as 75 L, say), the kiosk row with that on board and no room from that tank, and `100/75L` in the Verbose census. Nothing reads negative or NaN. `UninstallWaterPatch` folds fountain servings back without a cap check on purpose: the servings came from the tanks, and a full Small tank nearly always has one in its fountain, so a cap would drop it on the floor on most uninstalls. A tank can end a serving over its cap, which the soft cap tolerates. The v0.16.0 tank migration note below is history and still describes that release.

**Empty new tanks.** The installed Small, Medium and Large Water Tanks carried `StatLiqH2O` 50, 120 and 200 in `aStartingConds`, 67%, 20% and 10% of their default capacities. The loose forms carry none, and kiosks sell loose tanks, so the water arrived when `ModeSwitch` built the installed form on first install. The same gift reached a tank repaired from a freshly spawned damaged form and any installed tank spawned straight from its template. The three lines are removed, so every fresh tank starts at 0 and its tooltip shows the pinned 0.0 L row (`Patch_NumberModule_SetData`). Derelict tanks still set their own fill (`TrySpawnWaterTank` sets the stat to its roll, 0-50% of capacity). Saves store conds per instance, so tanks already in a save keep their water, and `ModeSwitch` still carries water across install and uninstall. The toilet's 20 L starting cistern is unchanged; it is a fixture buffer, not a tank.

**Salvaged filter.** `TrySpawnRecycler` gave a derelict filter 150-750 L at the configured Filter Life, so below 750 L of life it held more than a new filter (750 L against 500 at the floor). It now gets `WaterMath.SalvagedFilterShare`, 2.5% to 12.5% of a new filter's stat, the share 150-750 L was of the original 6,000 L. It reads the same single `NextDouble`, so every other roll on the wreck is unchanged. (The filter pass record below renamed it `RecyclerFilterShare` and widened it to 25% to 100%.)

**Layout.** `ConfigurationManagerAttributes` gained `Order`, `Category`, `IsAdvanced` and `HideDefaultButton`, checked by name and type against the installed ConfigurationManager.dll (Workshop 3745492729): `SettingEntryBase` has `Order` int, `Category` string, `IsAdvanced` bool? and `HideDefaultButton` bool. That it copies matching non-null fields from the tag, as the standard manager does, is inferred: `Browsable` and `DispName` already work that way, and the copy method was not decompiled. Sections list alphabetically: Balance, Kiosk, Recycler, Salvage, Tanks, then Tools and Debug, which is the `Debug` section under a `Category` and also holds `Plumbing > Refill Interval Seconds` as "Plumbing Update Interval (seconds)". `Waste Tank Capacity` shows as "Large Waste Tank Capacity". The interval, Verbose Logging, both AI debug logs and the derelict recycler broken and filter chances are advanced; the three triggers hide the default button.

**Interval.** It was described as fixture refills but has always driven the whole plumbing, recycler and hygiene tick (`Plugin.Update`). The range is now 0.5-10 s (was 30), since nothing depends on a slower tick and at 30 s with time warp a wash could be charged against tanks that ran dry in between; BepInEx clamps a saved value above 10 on load. `Update` also caps the running countdown at the current interval, so a shortened value applies at once.

**Descriptions.** Every description was rewritten to give the default, the unit and range, the effect and when it applies. New warnings: Thirst Multiplier rewrites global loots, so it reaches every character, station NPCs included; Tap Water Has No Resale Value off lets a serving that cost about 3.5 cr, or nothing at a station, sell for up to about 150 cr; derelict salvage settings only reach derelicts not yet visited, because each rolls once on its first full load (`Ship.bPrefill`); the capacities and Reset say tanks keep their water.

**Verbose Logging.** Default false. `MigrateBalanceDefaults` gained a bool `MigrateIfUntouched` and moves an entry still reading true to false for files stamped v0.16.11 or earlier. As with the v0.16.9 sink migration, a bool on its old default can't be told from a chosen one, so a player who had it on deliberately gets it switched off once; turning it back on afterwards sticks once the release stamps 0.16.12.

**Crew Prefer Shower.** New `Balance > Crew Prefer Shower` (default true), live. On is the old behaviour. Off, `Hygiene.ApplyProfile` puts the Abner profile's `StatHygiene` history back exactly as loaded: it is captured per profile instance before the first seed, and `PersonSpec.MakeCondOwner` gives crew deep clones (`CondHistory.Clone`), so nothing else writes to it. Crew aboard the player's ships are unpinned once by the per-tick pass (`UnpinPerson`), which removes `SeekShower` only while it still has the pin's signature (one iteration, no cond scores; `RememberInteractionEffect` adds cond scores when it learns an entry, and the save keeps `mapScores`) and restores the profile's own `SeekHygiene`, keeping every other learned entry. From then on the engine learns normally, so a shower the player orders is never undone. The sink water-wash strip runs either way. The startup log line reports the setting.

### Design record - filter pass: hardware prices, short-lived filters, scavenged filters

**Prices.** From the hardware pricing research (R8, scheme A): tanks are fixtures, and vanilla prices fixtures at 110 to 200 cr a tile (fridge 194, toilet 156, bunk 152, sink 117), while per-litre pricing has no vanilla anchor (0.15 to 10 cr per unit of capacity). So every water tank is 150 cr a tile: Small 150 (was 288), Medium 600 (664), Large 1,350 (1,040), and waste tanks 0.8 of that, 120 (220), 480 (510) and 1,080 (800). The shower goes to the same 150 a tile, 600 (175, which was 44 a tile against 117 to 156 for the sink and toilet). The recycler stays 7,000. The filter goes to 450 (3,000), because it is now a fortnightly consumable rather than a once-a-year part. Every form carries its own `StatBasePrice`, so the loose forms match the installed ones and each damaged form keeps its old ratio to its base, rounded to the credit: Small 23, Medium 90, Large 208, shower 96, waste 19, 73 and 162, filter 68 (all about 15%; the recycler's 1,250 is unchanged). These are base prices. Vendors sell at base x `DiscountSell` x 1.25, because `Trader.AddNewItems` stamps every restocked item that is not damaged or food `IsPristine`: about x1.5 to x1.6 at the supply kiosks and TSDO stores and x2.5 to x3.75 at the furnishings kiosks. The README's old 9,400 cr filter and 22,000 cr recycler were furnishings prices quoted as if they were base; it now gives base prices with a note on the markups.

**Hardware Price Multiplier.** New `Kiosk > Hardware Price Multiplier` (0.1-10, default 1.0, read live). The data keeps the shipped prices, so a no-plugin install has them, and `HardwarePrice` multiplies the result of `CondOwner.GetBasePrice(string)` (public, non-virtual, `double GetBasePrice(string targetMarket = null)`, checked by reflection against the installed 1.1.0.4 `Assembly-CSharp.dll`). Every trade row, tooltip, PDA overlay, room value and container total reads the instance price through it after the pristine, damage and market factors, all multiplicative, so buy and sell scale together and the multiplier reaches items already in a save at once, including ones a save kept at a pre-pass `StatBasePrice` (an item whose conds changed is saved with its own cond list rather than `DEFAULT`, so it keeps the price it was saved with). Re-stamping `StatBasePrice` at load instead would have reached only templates and `DEFAULT` items. Hardware is told by template name: `WaterMath.IsHardwareName` matches the `ItmWaterTank`, `ItmShower01`, `ItmWaterRecycler` and `ItmWaterFilterWater` prefixes, which cover all 34 mod templates and nothing in vanilla 1.1.0.4, and not `ItmToilet01`, the core override (a test reads `data/condowners` to hold that). The names are resolved into a set on each `LoadComplete`, so a call costs a float compare at 1x and one hash lookup otherwise. It is its own postfix beside `TapWaterValue`'s rather than a branch of it, so each keeps its own install check and warning; the two never overlap, since tap water is `LiquidWater`. It reuses `TapWaterValue.Find`, the exact-signature lookup, and a mismatch logs a warning and disables only the multiplier. Not covered: `DataCO.GetBasePrice()`, used only by the greyed-out unavailable trade rows.

**Filter life.** `Recycler > Filter Life` defaults to 130 L (was 3,600) and runs 50 to 20,000 L (was 500), the floor lowered so the default fits. At about 9.1 L of waste a crew-day that is about 14 days for one crew member and 2.4 for six; multi-crew ships changing a filter every couple of days is accepted. The stat stays on the 6,000 data scale and is read in litres at the configured life (`Balance.FilterLitres`), so the change rescales every filter in a save by the same share: a fresh filter now holds 130 L, and one with 3,000 points left 65 L. The filter's description (both forms) is rewritten in the mod's voice and quotes "about 130 L of waste water", which `Descriptions` swaps for the live value as before; its "roughly two weeks for one crew member" is flavour and does not follow the setting.

**Migration gate.** `MigrateBalanceDefaults` gates on the config version being below 0.16.12, and `PluginVersion` is already 0.16.12, so a config a dev launch has stamped 0.16.12 would skip a default added to it now. The two defaults this pass moves go in a new `MigrateRevisionedDefaults`, gated on a hidden `Meta / Defaults Revision` integer (default 0) that only this method writes. Revision 1 moves an untouched `Filter Life` 3,600 -> 130 and `Derelict Recycler Filter Chance` 0.33 -> 0.75, then stamps 1. So a v0.16.11 file (which has no Filter Life key at all, so it binds 130 directly, and holds 0.33 since v0.7.0), an unstamped file and a dev file already stamped 0.16.12 all move once, and a value set back to an old default afterwards sticks. Reset All Settings To Defaults skips the counter, as it skips the version stamp, so a reset never re-arms the migration. A future default move adds a revision step instead of a version gate.

**Scavenged filters.** Two sources, both shares of a new filter's life (`WaterMath.FilterShare`), so none beats a new filter at any Filter Life. A working derelict recycler's loaded filter is now 25% to 100% (`RecyclerFilterShare`, was 2.5% to 12.5%), with `Derelict Recycler Filter Chance` now 0.75. New `Salvage > Derelict Spare Filter Chance` (0-1, default 0.35, Order 25, not advanced, since it is a top-level roll like the tank and recycler ones) leaves 1 to 3 loose filters (`SpareFilterCount`, equally likely) at 40% to 100% each (`SpareFilterShare`), with no `StatDamage` wear (unlike other salvage), because a filter's condition is its remaining life and damage risks it not fitting the recycler's filter slot. The share ranges are constants, not settings: the chances are the player's lever, and four more sliders for ranges would crowd the Salvage section for little gain. The roll is a fourth `TrySpawn` behind the same `bPrefill` first-visit gate, on its own salted hash (`regID|filters`), so it is one roll per derelict, ever, and it changed no other roll. Each filter takes its own tile from `FindSpot(ship, rng, 1)` (a free, sealed floor tile in a non-void room, wall-adjacent and clear of doorways where possible) and is placed the way the game drops loose loot: `Item.ResetTransforms` at the tile, `Ship.AddCO(co, true)`, `ResetTransforms` again, as `TileUtils.DropCOsNearby` does. `AddCO` with tiles applies the filter's `TILItemAdds`, which marks the tile `IsItemTile`, and `FindSpot` skips such tiles, so each filter gets its own. The tile is found before the filter is created, so a wreck with no free floor creates nothing; a filter that throws during placement is destroyed (the `StockDispenser` leftover pattern) so no `CondOwner` is left registered with no home. Both are logged under Verbose Logging. A container was the alternative, but a derelict's containers each take different things (the toilet carries `IsNotValidDrop`, liquid tanks a liquid-only fit), and a floor tile needs no such test. At the defaults a derelict averages about 68 L of filter life (64 L in spares, 4 L in recyclers), so about four derelicts a month keep a one-crew recycler going (inferred).

**Kiosk stock.** `KioskStock.OurEntries` entries such as `ItmWaterFilterWater=1.0x10` sit in each pool's `aLoots`, where every entry is its own roll group: chance 1.0 always stocks it, and the number after `x` is how many copies (`Loot.ParseLootDef`, `GetCOLoot`). `Trader.Restock` destroys the current shelf and re-rolls the whole pool, so the count is what a kiosk holds just after each restock. Ten filters meant a stack of ten emptied a kiosk, so it is now 20. A kiosk whose display zones and own inventory are full destroys the extra copies at restock (`Trader.AddNewItems`), so a crowded kiosk may show fewer; mod entries are appended last, so they are the ones that miss out.

**Economics (inferred, defaults).** A filter reclaims 127 L, worth about 1,070 cr of kiosk water. At base price it costs 3.5 cr a litre processed against 8.2 cr of water saved. At a supply kiosk (filter about 703 cr, recycler about 10,900) the recycler pays back in about 71 days for six crew and 426 for one; on salvaged filters, 24 and 146 days. At a furnishings kiosk (filter about 1,400 cr) a bought filter costs more than the water it reclaims. Hardware Price Multiplier is the lever for anyone who wants it otherwise.

### Design record - kiosk water price from the cargo market
**Why.** A player writing an economy-overhaul mod prices goods through the cargo market and never touches `GasPrices`, so the kiosk's water ignored his economy. Research R9 traced the market's price for one unit of a CoCollection.
**Settings.** `Kiosk > Water Price Source` (enum `WaterPriceSource`: `GasPrices` default, `Market`; Order 25). The value is `Market` rather than `AnyWater` because the collection is a setting: `Kiosk > Market Water Collection` (string, default `AnyWater`, advanced, Order 17). `Kiosk > Market Water Price Multiplier` (0.01-10, default 1.0, Order 18) applies only to the market price; `Water Price Multiplier` (Order 20) stays the GasPrices multiplier and also prices every fallback. One shared multiplier was rejected: the two sources differ by about 107x in vanilla (600 against 5.6 cr/kg), so switching the source would have multiplied the price by that, and no one range serves both. All four are read on each `SetupFields`, with no SettingChanged handler, and Reset All Settings To Defaults covers them with no special case.
**Price.** `KioskPatch.ReadMarket` reads the station hosting the kiosk (`GUIStationRefuel.COSelf.ship`; the private `ship` field is the docked vessel, which has no market): `MarketManager.GetShipMarket(regId)`, `DataHandler.GetDataCoCollection(name)`, and, only when `ShipMarket.PriceModifiers` has the collection as a key, `GetPriceModifierForCategory`, `DataCoCollection.GetAveragePrice()` and `GetAverageMass()`. The key check comes first because `GetPriceModifierForCategory` returns 1 for a collection the station does not trade, which would give a plausible 600 cr/kg from no market at all. `WaterMath.ChooseWaterPrice` turns that reading into the price: average price x modifier / average mass x the clamped market multiplier, the same unit price `ShipMarket.GetMarketReport` gives the bulk trade panel for a one-unit trade, with no Visa adjustment. It falls back to the GasPrices price (with `Water Price Multiplier`, and the vanilla 5.6 floor) when the kiosk has no station, the station has no market, the collection is not loaded, the station does not trade it, the average mass is not a finite number above 0, or the result is not one. The reason is a `WaterMath.MarketFallback` value, unit-tested with the arithmetic.
**Label and log.** The row reads `Potable Water (kg, market)` only when the market price is in use. `GUIStationRow.Init` sets the TMP label text with no length check, and the width is fixed in the prefab, which was not inspected; at 26 characters the label is shorter than three the base game puts in the same column (`Blackwater Pumping (t) - Out of Order`, this row's own vanilla label, at 37). One Info line is logged each time the outcome changes (source, station, price per kg, fallback reason), so the refresh after a sale and reopening at the same station add nothing.
**Fail-soft.** Every market call is in `ReadMarket`, marked `NoInlining`, so on a game build missing one of those members the failure is thrown when that method is compiled, inside the caller's try. Any exception there logs one warning a session (naming a missing member when that is the cause) and the kiosk uses the GasPrices price. All the members were checked by reflection against the installed 1.1.0.4 `Assembly-CSharp.dll`.
**Known edges.** A collection's averages are cached by the game on first read and never refreshed, and a member with `StatBasePrice` 0 drops out of the price average but not the mass average (R9 section 2); vanilla AnyWater has one member, so neither applies. Buying water at the kiosk does not move the market's stock or price.

## v0.16.11 - 2026-11-16 (job speed follows vanilla; toilet keeps drops out; ready for 1.1.0.0)

No player reported either fault. Both came to light in the review against the Ostranauts 1.1.0.0 `public_test` beta.

```
[h1]v0.16.11 - Ready for Ostranauts 1.1[/h1]
[list]
[*][b]Water gear works at the game's new pace.[/b] Ostranauts 1.1 made installing, uninstalling, repairing and dismantling much faster, but the water tanks, shower, recycler and waste tanks kept the old speed and took about five times as long as a fridge. They now work at the same speed as a fridge on whichever version of the game you run.
[*][b]Fixed: dropped items and loot could land inside the toilet.[/b] The base game stopped that in version 1.0.1.7, but Ship's Water's toilet never picked up the fix, so junk could pile up in a toilet with no way to get it back out. Toilets on your ships are fixed when you load in.
[/list]
```

### Design record - job speed follows vanilla

**Cause.** How fast a job advances is the loot an installable names in `strAllowLootCTsThem`, applied every work tick, not its `fDuration` (0.001 on every vanilla and mod entry). 1.1.0.0 made all work faster by moving every vanilla installable onto faster loots and keeping the old ones defined: `Fridge01Install` went from `CONDInstallProgressx5` (`TUpInstallProgress=1x5`) to `CONDInstallProgressx25`, uninstall and repair the same way, `Fridge01Undamage` from `CONDUndamageProgress` (`TDnStatDamage=1x0.00625`) to `CONDUndamageProgressx5` (`1x0.03125`), and `Fridge01Dismantle` from `CONDDismantleProgress` to `CONDDismantleProgressx5`. The 83 water installables, copied from `Fridge01` in v0.12.1, still named the old loots, so every job ran at a fifth of vanilla pace.

**Fix.** Naming the new loots in data would stall every job on 1.0.1.5, where they appear not to exist: `DataHandler.GetLoot` returns an empty `Loot` for an unknown name, and that adds no progress. So the installables now name five loots this mod owns (`CONDShipsWater{Install,Uninstall,Repair,Undamage,Dismantle}Progress`, in `loot_shipswater_maintenance.json`), shipped with the pre-1.1 vanilla values. On every `LoadComplete`, `JobSpeed` gives each one the `aCOs` of the loot its `Fridge01` counterpart (`Fridge01Install`, `Fridge01Uninstall`, `Fridge01DmgRepair`, `Fridge01Undamage`, `Fridge01Dismantle`) names on the running game. The `Loot.aCOs` setter re-parses `aCOLootUnits`, and `Interaction.LootCTsThem` holds the shared `dictLoot` instance, so a job already in progress picks up the new rate too. A missing reference leaves that loot at its shipped rate with a warning. On 1.0.1.x the references name the old loots, so nothing changes there; on 1.1.0.0 the log reads `Job speed: 5/5 water gear jobs match vanilla Fridge01 (TUpInstallProgress=1x25; ...)`.

### Design record - the toilet override and `IsNotValidDrop`

**Cause.** Vanilla 1.0.1.7 added `IsNotValidDrop` to `ItmToilet01` and `ItmToilet01Loose`. `TileUtils` skips any container carrying it when it places dropped items and spawned loot, and that keeps them out of the toilet's 3x3 container. The toilet has no Inventory action, so nothing put there can be taken out. This mod overrides `ItmToilet01` to add its cistern, and its copy predates the fix: diffed against 1.1.0.0, the missing cond was the only difference beyond the mod's own `IsWaterFixture`, `StatVolume` and `StatLiqH2O`. The game's save patch `1.0.1.7_Toilet_Container_Desto_Fix` stamps the cond only on saves older than 1.0.1.7, so a toilet spawned or installed from the override since then lacks it.

**Fix.** The override carries `IsNotValidDrop=1.0x1` in vanilla's position. The plumbing tick stamps it on any installed toilet on the player's ships still missing it (`TIsToilet01Installed`, vanilla's trigger), the same way it stamps `IsHiddenInv` on showers.

## v0.16.10 - 2026-11-09 (one salvage roll per derelict; runs on the 1.0.1.10 beta)

No Ship's Water player reported either fault. The salvage respawn came to light while fixing the same bug in Testudo Safe Pump 0.3.6, where gayonne reported it; Testudo's `DerelictSpawn` was modelled on this one. The beta fault came to light in the reference check run before release.

```
[h1]v0.16.10 - Salvage Respawn and Beta Fixes[/h1]
[list]
[*][b]Fixed: a looted derelict grew its water gear back on every visit.[/b] Uninstall a water tank, waste tank or recycler from a wreck, take it home, come back, and an identical one was installed in the same spot, with the same wear and the same water in it. Each derelict now gets one chance at salvage, on your first visit. Wrecks you have already been to won't spawn any more, and copies that already appeared stay where they are. Nobody has reported this for Ship's Water; it came to light while fixing gayonne's report of the same bug in Testudo Safe Pump.
[*][b]Fixed: errors on the 1.0.1.10 beta when crew looked for a drink.[/b] The beta changed how the game records what an item is stored in, which Ship's Water uses to tell fountain water from stored bottles. On the beta, v0.16.9 logged an error each time and crew drank whatever water was nearest. This version works on the current game and on the beta.
[/list]
```

### Design record - one salvage roll per derelict

**Cause.** `Patch_Ship_InitShip` is a postfix on `Ship.InitShip`, which runs on every load-state change, and a Harmony postfix fires even when the original returns early. The only guard against a second spawn was a presence check per item: `ShipHasCond` for `IsVesselWater`, `IsVesselWasteWater` and `IsWaterRecycler`. Uninstalling the item and carrying it off cleared that check, so the next full load of the wreck won the same roll, seeded from the registration ID, and rebuilt the item in the same spot with the same wear and fill. The three rolls did this independently.

**Fix.** The rolls are gated on the game's own first-load flag, the private `Ship.bPrefill` (decompiled on 1.0.1.10). `InitShip` sets it when it mints a ship from a template (`bTemplateOnly`), restores it from `json.bPrefill` on a save load, and clears it at the end of the `bPrefill && nLoad >= Loaded.Edit` block that runs `PreFillRooms` and the derelict's `BreakIn`. `GetJSON` writes it back, and nothing else touches it. A prefix records the flag in `__state`, and the postfix spawns only when it went in set and came out cleared, with one gate ahead of the three `TrySpawn` calls. `CreateRooms` runs earlier in the same call for any load above `Shallow`, which is every load that can clear the flag, so the rooms the placement needs exist and a first visit spawns exactly as it did before. The flag is read through `AccessTools.FieldRefAccess`, resolved once, instead of `___bPrefill` injection. If a game update renames it, salvage switches off with an error that names the field, and never falls back to the presence check. Injection would have failed only this patch class (`Plugin.ApplyPatches` applies classes one at a time), with an error that doesn't say why. The presence checks stay, and now only catch a template that already carries the item. Outcomes are still seeded from the registration ID, so reloading a save from before the first visit resolves the wreck the same way.

Existing saves need no migration. Every derelict already visited has `bPrefill` false and never rolls again. Items that already respawned are ordinary items and stay. The Testudo Safe Pump fix checked the flag against save data: a derelict has `bPrefill` true and `fFirstVisit` 0 before its first visit, and `bPrefill` false in every save after it.

### Design record - `CondOwner.objCOParent` on 1.0.1.10

**Cause.** 1.0.1.10 (`public_test`, `Assembly-CSharp.dll` dated 2026-11-07) turned `CondOwner.objCOParent` from a public field into a property over a private `_objCOParent`, whose setter also re-points the item's `Clock`. Source that names it compiles against either build, but the DLL binds to one shape. v0.16.9 emits `ldfld CondOwner::objCOParent`, so on 1.0.1.10 `DrinkPatch.IsHeldByInstalledTap` throws `MissingFieldException` when it is JIT-compiled, which happens whenever a drink search finds tap water. `FallbackToVanilla` on the coroutine build and the legacy prefix both catch it, log the stack trace and restart as vanilla's search, so crew drink the nearest water and Drink Water Priority has no effect. Rebuilding on 1.0.1.10 reverses the problem: the DLL then calls `get_objCOParent()`, which 1.0.1.5 and 1.0.1.6 don't have. Found by diffing the new DLL's references into `Assembly-CSharp` against the deployed v0.16.9's. Not observed in game.

**Fix.** `DrinkPatch.Parent` reads it through a `Func<CondOwner, CondOwner>` resolved once against the running game: an open delegate over the property getter where there is one, a `FieldRefAccess` over the field otherwise. The lookup uses `System.Reflection` directly, because `AccessTools` logs a warning for whichever shape is missing. If neither exists, it logs an error and returns null, `IsHeldByInstalledTap` returns false, and drinking defers to vanilla. Every former direct read (`IsHeldByInstalledTap`, `FormatCensus`, `UsePointGeometry`, `Source`) goes through it.

**Checked against.** The new DLL's member references into `Assembly-CSharp` are v0.16.9's 127 less the `objCOParent` field read. It therefore binds wherever v0.16.9 did, and it was compiled against 1.0.1.10. `objCOParent` appears in its IL only as string literals. `strGameVersion` stays 1.0.1.5, the oldest supported build. No other mod in the workspace reads `objCOParent`.

## v0.16.9 - 2026-10-28 (loose tanks take their full space; sinks plumbed by default)

Reported on Discord. cdreNightshift found the loose Large Water Tank blocked only one tile on the floor, and Blaik79 found other 3x3 items could be stacked onto it on a dolly. Slomes and bagelfast reported sinks that never drew from their tanks and had no Water Fixture tag. ThePotato pointed both of them at the sink setting, which was off by default.

```
[h1]v0.16.9 - Loose Tanks and Sink Plumbing[/h1]
[list]
[*][b]Fixed: loose tanks only blocked one tile.[/b] A loose Large, Medium or Waste tank took up a single tile on the floor and on a dolly, so other items could be placed right on top of it. Every loose tank now blocks the space it is drawn on. Thanks to cdreNightshift and Blaik79.
[*][b]Changed: the sink is now plumbed to your tanks by default.[/b] The Workshop page has always said the sink draws from your tanks, but since v0.8.0 that has been an option and it was off by default, so a sink just kept the water it came with. It is now on. Your config is switched over once on this update; if you had it off on purpose, switch it off again in the config manager.
[*][b]Renamed: Allow Drinking From Sink is now Plumb Sink To Tanks.[/b] The old name suggested switching it off stopped crew drinking from the sink. What it actually controls is whether the tanks refill the sink. Off leaves the sink as the base game has it. Your saved setting carries over.
[*][b]New: a Plumbed tag on the sink.[/b] A sink fed from your tanks now shows a [b]Plumbed[/b] tag, so you can see it is connected. Thanks to Slomes and bagelfast for the reports, and to ThePotato for helping out.
[/list]
```

### Design record - loose footprints

**Cause.** The four bulk tanks (Medium, Large, Waste, Medium Waste) shipped their loose forms with `nCols: 1`, one `TILItemAdds` and a 3x3 forbid grid, the template of the 1x1 Small tank. The installed forms were correct, and the sprites were drawn at 32 or 48 px. `Item.SetData` sets `nWidthInTiles = jid.nCols` and `nHeightInTiles = aSocketAdds.Count / jid.nCols`, and reads the forbid and requirement arrays with a one-tile border around that. The inventory grid (`GUIInventoryItem`) and container space (`Container`) size an item from the same two fields, so the floor and the dolly reports have one cause (decompiled on 1.0.1.5). The damaged loose forms in `items_shipswater_maintenance.json` copied the same template. The shower and recycler loose forms were already right.

**Fix.** All eight entries now follow the vanilla loose-furniture pattern (`ItmBed01Loose`, `ItmAtmoScrubber01OffLoose`): `nCols` equal to the side, one `TILItemAdds` per tile, `TILItemForbids` over the interior of the padded grid, and no floor requirement. A sweep of every loose item against its sprite size now finds no mismatch.

### Design record - sink plumbing

**Cause.** The code did what it was built to do. With the setting off, `Plumbing.RunShip` only removes the mod's own tagged serving (`DrainDispenser`) and never refills the sink, so the sink stays vanilla, with its own 6 L of water. A sink never has `IsWaterFixture`: that cond marks the toilet and shower and routes a fixture into the cistern top-up. Two documents disagreed with the code. The Workshop page and README said the sink always draws from the tanks, and the setting's name, Allow Drinking From Sink, read as though off blocks drinking, which it never did. Slomes's log screenshot also showed the data pack loading normally on 1.0.1.8 (the toilet had its tag and its 20 L cistern), so the game build was not involved.

**Fix.** The default is now on. The config key stays `Allow Drinking From Sink` so saved values survive, and `ConfigurationManagerAttributes.DispName` shows it as Plumb Sink To Tanks; the startup log line uses the same name. `Plugin.MigrateSinkDefault` follows `MigrateTankDefaults`: for a config file stamped before v0.16.9 it turns the setting on once and logs how to undo it. A bool on its old default can't be told apart from a deliberate choice, so a player who had turned it off on purpose has to turn it off again. The plumbing tick sets `IsSinkPlumbed` ("Plumbed", Neutral, not `bPersists`) on each installed ship sink while the setting is on and clears it when it is off. `ModeSwitch` only carries `bPersists` conds, so an uninstalled sink drops the tag. Station sinks are mains-fed and never tagged. The behaviour with the setting off is unchanged from v0.16.8.

## v0.16.8 - 2026-10-19 (no more walks to alcohol; plumbing runs while you're off the ship)

Reported by Qalam on the Workshop page: crew kept trying to drink booze, carried or stored, as if it were water, and it never quenched their thirst. Looking into it turned up the second fix: the plumbing only ran on the ship the player's character was standing on.

```
[h1]v0.16.8 - Thirst and Plumbing Fixes[/h1]
[list]
[*][b]Fixed: thirsty crew kept walking to alcohol when there was no water in reach.[/b] When the base game finds no water for a thirsty crew member, it falls back to anything drinkable, rice wine and vodka included, and then won't let them drink it, so they walk to the bottle, give up and try again a minute later. An empty fountain is a normal state with this mod, so it came up a lot. Aboard your ships they now stay put and get thirsty, so you can see you're out of water. Thanks to Qalam for that one.
[*][b]Fixed: your ship's water stopped working while you were off it.[/b] Fountains, showers, toilets and the recycler only ran on the ship you were standing on, so while you were at a station or on a derelict, crew left aboard could run out of drinking water with full tanks. Every ship you own now keeps its water running wherever you are.
[/list]
```

### Design record - the drink pledge's emergency search

**Cause (vanilla, decompiled on 1.0.1.5, 1.0.1.6 and 1.0.1.7).** `PledgeDrink.Do` runs `FindItem` with `TIsHydratorGood` (`IsHydrator`, forbids `IsLiquor` and `IsBlood`) and, if that returns nothing, runs it again with `TIsHydrator` (`IsHydrator` alone). Both calls search the same ships under the same reachability test, so the second can only add what the first forbids. No vanilla item carries both `IsHydrator` and `IsBlood`, which leaves `LiquidRiceWine` and `LiquidVodka`. The pledge queues `SeekDrink` on the result. `CondOwner.QueueInteraction` runs no trigger test, so the crew member paths to the bottle; `Interact()` then applies `SeekDrink` without testing it and takes a reply from its `aInverse`. With the item as reply "us", only `SeekDrinkAllowWater` (`TIsWater`) and `SeekDrinkAllowCoffee` (`TIsCaffeine`) accept, so liquor gets `SeekDrinkDeny` (`CTConsumeFailThem`, mood only). The bottle stays and thirst is unchanged. `IsSeekDrinkCooldown` lasts 0.017 h, so the walk repeats about once a game minute, pockets first and then ship containers. With a helmet on, `SeekDrinkAirtight` is the first reply to pass and its own list includes `SeekDrinkAllowLiquor`, whose loot (`CTDrinkAllowLiquorThem`) is 0.07 hydration against water's 5, plus `StatDrunk` and alcohol poisoning. That branch is read from the data and was not observed in game. `TIsHydrator` appears once in the game assembly and nowhere in vanilla data, so this fallback is its only use.

Vanilla crew seldom reach the fallback because bottled water is usually aboard. Here a dry or missing fountain is routine, sink drinking is off by default, and the "bar" sinks on pleasure yachts come full of wine and vodka (see the v0.12.3 record below), so the loop became common. The tap preference never caused it: `DrinkPatch` only handles the `TIsHydratorGood` search and, with no tap, steps vanilla's own search into the same result.

**Fix.** `DrinkPatch.SkipsEmergency` matches the drink pledge's `TIsHydrator` search for characters aboard any of the player's ships (`PlayerShips`, below), in every Drink Water Priority mode. `DrinkPatchLegacy` returns null and `DrinkPatchCoroutine` returns an empty enumerator, leaving `result.Value` null (the pledge only runs this search when it already is), so no drink is queued and the crew member stays thirsty. Ownership rather than the tap preference's "ship the captain stands on": crew left aboard while the captain is at a station are covered, and station NPCs keep vanilla drinking as the Workshop Compatibility section says. The tap preference (`Applies`) keeps its old scope. A data-only override of `TIsHydrator` was rejected: it would change every NPC and still run the second search as a copy of the first. The Drink AI Debug line now reports a miss as `nothing (no reachable drinkable water; TIsHydrator search skipped)`.

**Checked against.** Public 1.0.1.5 and the 1.0.1.6 beta: every Assembly-CSharp member the DLL binds to exists on 1.0.1.6, and on 1.0.1.5 only `IteratorResult<>` is missing, referenced solely from `DrinkPatchCoroutine`, which never loads there. A data audit over vanilla and an 18-mod load order found no other item the second search can reach, no override of the condtrigs or `SeekDrink` chain, and no runtime grant of the conds involved. FFU: Beyond Reach 0.6.1 patches pledge loading only (`patch_JsonPledge`) and ships no drinks. With water or coffee reachable, the first search returns it and the second never runs, so normal drinking is unchanged. On 1.0.1.6+ the two searches are a few frames apart, so water appearing between them waits for the next attempt, about a game minute later.

### Design record - which ships the ticks run on

**Cause.** `Plumbing.Run`, `Recycler.Run`, `Hygiene.Run` and the two debug triggers all used `CrewSim.coPlayer.ship`. `CondOwner.ship` is the ship a character is on, and `Pathfinder` hands a character over (`ship.RemoveCO`, `other.AddCO`) as soon as they step onto another ship's tile, so with the captain at a docked station, on a derelict or on EVA, the player's own ship got no tick. A fountain holds one serving minted on demand, so after one drink crew aboard had no tap water until the captain came back, even with full tanks, and fell through to bottles or, before the fix above, the liquor loop. Showers and toilets went unsettled and the recycler paused, then re-baselined its clock on the no-recyclers path, so the time away was never processed. Meanwhile the per-ship pass ran on the module the captain stood in: on a plain station sink it removed the mod's mains-stocked serving (Allow Drinking From Sink off), and it seeded the shower policy into station NPCs' `mapIAHist`. `CrewSim.shipPlayerOwned` was no help, since it is only set in arena mode and by `MoveCO` with `bPlayerShip`.

**Fix.** `PlayerShips.Loaded()` returns every ship in `CrewSim.GetAllLoadedShips()` (added at `Loaded.Edit` or above, removed by `Ship.Destroy`) that `CrewSim.coPlayer.OwnsShip` and is not `bDestroyed`. That is the game's own test: its AI checks `coPlayer.aMyShips`. Stations are filtered out of the owned set too (`IsStation(true)` or `IsSubStation()`): `ClaimShip` refuses `IsStation`/`IsStationHidden` but not sub-stations, and ownership restored from a save is never checked, while a station on both passes would have its sink drained and restocked every tick. If no owned ship is loaded, which a transit trip causes (`_TeleportCO` sends the origin ship to `SaveToShallow`, which goes through `Ship.Destroy`), it falls back to the captain's current ship unless that is a station. Plumbing runs `RunShip` per ship on that ship's tanks, keeps the census and the gas-sim migration per registration, and runs mains once (`RunMains`) over the station modules docked to any player ship plus the whole complex the captain stands in, deduplicated and never including a player ship. Mains still runs when no player ship is loaded but the captain is at a station, as it did before. Each ship and the mains pass, and each ship in the recycler and hygiene ticks, has its own try/catch, since claimed derelicts with arbitrary contents are now in the set and one ship that throws must not stall the rest. The recycler keeps one game clock, gathers units across the ships, prunes its caches against the union, and has each ship reclaim into its own tanks. Hygiene seeds the captain and the humans aboard each ship, and its debug line only pairs the captain with the ship they stand on. A second owned ship nearby now gets its own plumbing, and a derelict or NPC ship the captain is aboard is no longer plumbed from its own tanks.

## v0.16.7 - 2026-10-16 (switch off when the data pack is missing)

Reported by Stick: on v0.16.6 the log said the data pack was missing, and the save threw `GasContainer.CheckPressureDifference` NullReferenceExceptions alongside thousands of recycler self-heal lines. ThePotato and Stick both found that setting `strGameVersion` back to 1.0.1.5 made it load.

```
[h1]v0.16.7 - Save Protection Fix[/h1]
[list]
[*][b]Fixed: Ship's Water could damage your save when its game data failed to load.[/b] When that happens, the BepInEx log says "VERSION MISMATCH" and that the data pack is missing. The mod then treated every object on your ship as part of the water system: rooms, suits and gas canisters could stop holding air, items on the floor could vanish from the inventory window, and water levels were written onto things that don't hold water. Now, if the data is missing, Ship's Water switches itself off for that session and leaves your ship alone.
[*][b]Fixed: the mod's data didn't load for players using Fight For Universe: Beyond Reach on the current game (1.0.1.5).[/b] Since v0.16.4 the mod listed the 1.0.1.6 beta as its game version, and Beyond Reach skips any mod that lists a newer game than the one you're running. It now lists 1.0.1.5 and still runs on both. Thanks to Stick for the log and to ThePotato for spotting the workaround.
[*]I'm sorry about this one. If you saw that error at any point since 15 October, when v0.16.6 went up, please load a save from before 15 October. Saves made while the error was showing keep the damage, and this update can't repair it. If you never saw the error, your saves are fine.
[/list]
```

### Design record - the match-everything triggers

**Cause.** Every system in the plugin finds its objects through CondTriggers the data pack defines (`TIsWaterVesselInstalled`, `TIsWaterFixtureInstalled`, `TIsVesselWaterAny` and seven more). `DataHandler.GetCondTrigger` never returns null for a name it does not have: it logs `No such CT` and returns the `Blank` trigger, and `CondTrigger.Triggered` returns true for any object when the trigger is blank. The call sites only guarded against null, so with the data pack missing every scan matched every top-level object on the player ship, and `Ship.VisitCOs` also visits each room's CondOwner. Per plumbing tick that meant: `StripGasSim` (once per session, deep) zeroed `IsAirtight` and `StatGasTemp` and destroyed the `GasContainer` on every object and room, which is the `Ship.CheckRoomPressure` NRE; the v0.16.5 shower migration stamped `IsHiddenInv` on everything; the recycler self-heal added a `Power` ticker to every object (Stick's log counted 4,763 "tanks"); and the fixture and fountain passes wrote water stats onto non-tanks and minted servings into containers. Conds and tickers persist per object, so a save made during such a session keeps the damage. Passing null instead would not have helped: `CondOwnerVisitorCondTrigger.WrapVisitor` returns the bare visitor for a null trigger, so `Ship.GetCOs(null, ...)` also visits everything, and `KioskPatch.Tanks` and `Recycler.GetFilter` passed a possibly-null trigger straight through.

**Fix.** Two layers. `ModData.Loaded` is set by `VersionCheck` on each `LoadComplete` (it is the first subscriber, so the later handlers see it) and gates every entry point: the plumbing, recycler and hygiene tick, the kiosk stock, balance, description and AI-seed `LoadComplete` handlers, the two debug triggers, and every Harmony patch (derelict spawn, kiosk refill, tooltip gauges, uninstall water fold, drink priority via `DrinkPatch.Applies`). `ModData.Trigger` replaces all 26 `GetCondTrigger` calls and returns null for a name absent from `dictCTs`; `KioskPatch.Tanks` and `Recycler.GetFilter` now treat null as "nothing matches". The second layer covers a data pack that loads but predates a trigger the DLL asks for. No repair pass: which objects were airtight before the strip cannot be recovered from the save, so the change note sends affected players back to a save from before 15 October, when v0.16.6 went up (v0.16.5 reached most players earlier the same day, when the version ranges were cleared).

**Why the data pack was missing.** Stick runs Fight For Universe: Beyond Reach v0.6.1.8 on game 1.0.1.5. FFU replaces the game's mod loader, and its log line `Ignoring mod 'Ship's Water' - outdated Ostranauts version!` shows it skips a mod whose `strGameVersion` is newer than the running game. v0.16.4 moved `strGameVersion` to 1.0.1.6 (the beta), so from the moment public players received it on 15 October, FFU users on 1.0.1.5 got the DLL without the data. The vanilla loader never compares the field to the game (it only tints the MODS-screen label when the declared version is below `CrewSim.aReqVersion`, 1.0.0.0, decompiled on both 1.0.1.5 and 1.0.1.6), which is why only FFU players were hit. `strGameVersion` is back to 1.0.1.5, the lowest build this DLL runs on. Declare the oldest supported build, not the one installed on the dev machine. Data Addon Merge, also installed, was ruled out by decompiling it: it only merges each mod's `data/addons/` folder after load, and Ship's Water has none.

## v0.16.6 - 2026-10-15 (version check fix, Workshop delivery unblocked)

Reported by MakeItSo: on v0.16.5 the BepInEx log reported a VERSION MISMATCH against a v0.16.3 data pack, and Steam kept serving them v0.16.2 (v0.12.1 on the public_test beta).

```
[h1]v0.16.6 - Version Check Fix[/h1]
[list]
[*][b]Fixed: a false "VERSION MISMATCH" error in the BepInEx log.[/b] v0.16.4 and v0.16.5 labelled their game data as v0.16.3, so the log reported a mixed install when nothing was wrong. Nothing in game was affected.
[*][b]Fixed: Steam was holding most players on an older version.[/b] A setting on the Workshop page kept most players on v0.16.2, and some beta players on v0.12.1, after newer updates went up. It's cleared, so this update also brings the v0.16.3 to v0.16.5 fixes: showers no longer grant Charismatic, installed showers can't be dragged into your inventory, and the mod runs on the 1.0.1.6 beta. Thanks to MakeItSo for tracking both down.
[*]If you copied the mod in by hand to get round this, delete steamapps/workshop/content/1022980/3757331189 and let Steam download it again.
[/list]
```

### Design record - the stale marker and the pinned Workshop revisions

**Marker.** The `IsShipsWaterDataVersion` cond was not bumped in v0.16.4 or v0.16.5, so `VersionCheck` compared plugin 0.16.5 against data 0.16.3 and logged a mismatch on every load. The check only logs, so nothing else changed. `.githooks/pre-commit` now reads the staged `PluginVersion`, `strModVersion` and marker and refuses the commit when they differ. The hook is installed by copying it to `.git/hooks/pre-commit`.

**Workshop delivery.** Seven revisions on the Workshop change-notes page carried a game-version range ("Works with game version"), set from that page's dialog. The game's uploader never calls `SetRequiredGameVersions`. Steam sends a client the newest revision whose range covers its branch, ahead of newer revisions with no range: v0.16.2 was pinned to `public` (which the page labels "Latest Version"), and v0.10.3 and v0.12.1 to "Latest Version and older". An anonymous `steamcmd +workshop_download_item` returned v0.16.2 while `GetPublishedFileDetails` reported the v0.16.5 package size. Clearing every range puts the item back on Steam's default of serving the latest upload to everyone. The other mods never had ranges and were unaffected.

**Manual installs.** MakeItSo's hand-copied v0.16.5 had four files (`mod_info.json`, both condowners files, `loot_shipswater.json`) written over the v0.16.2 copies without being cut to length, so each ended with the last 25 to 37 bytes of the old file. The leftover bytes broke the JSON parse of `condowners_shipswater_maintenance.json`.

## v0.16.5 - 2026-10-13 (installed showers stay put)

Reported by Cerbis: with the inventory screen open, an installed shower could be picked up and moved like a loose item.

```
[h1]v0.16.5 - Installed Showers Stay Put[/h1]
[list]
[*][b]Fixed: an installed shower could be dragged into your inventory.[/b] With the inventory screen open, an installed shower showed up among the items on the floor and could be picked up and moved like a loose item, skipping the uninstall. Installed showers are now fixed in place like every other fitting, including ones already built in your saves. Thanks to Cerbis for the report.
[*]The shower's description no longer mentions the confidence boost that v0.16.4 removed.
[/list]
```

### Design record - the missing IsHiddenInv

**Cause.** `GUIInventoryWindow.FillGroundInventory` builds the inventory window's ground grid from every CondOwner on the nearby tiles, skipping only `IsHiddenInv`, `IsHuman`, `IsDragged` and the selected CO. Anything it lists can be dragged. Every vanilla installed fixture (sink, toilet, bunk) and every other installed item in this mod carries `IsHiddenInv`; `ItmShower01` and `ItmShower01Dmg` were the only two installed defs without it.

**Fix.** Both defs now start with `IsHiddenInv=1.0x1`. `aStartingConds` only reach newly spawned instances, so `Plumbing.Run` also stamps the cond on any installed shower missing it (`TIsShower01Installed`, which matches the intact and damaged variants; the fixture scan would miss the damaged one, which has no `IsWaterFixture`). It runs every tick over top-level installed items only, so a second owned ship boarded mid-session is covered too. The loose defs stay without the flag, so uninstalled showers can still be carried.

## v0.16.4 - 2026-10-13 (showers no longer hand out a personality trait)

Reported by 4wheel: showering gave crew a trait for free. The trait is Charismatic (the report called it Leader; nothing in the mod or in vanilla grants Leader from hygiene).

```
[h1]v0.16.4 - Showers No Longer Grant Charismatic[/h1]
[list]
[*][b]Fixed: showering could give a crew member the Charismatic trait permanently.[/b] Cleanliness was meant to give a temporary charisma buff, but a bug in how the chance was set up turned it into a random roll for the permanent Charismatic trait on each shower, with a separate chance of losing it when they got dirty again (even crew who started with it). Being clean now only speeds infection recovery. Thanks to 4wheel for the report.
[*]Crew who already picked up Charismatic this way keep it. The game does not record where a trait came from, so the mod cannot tell those crew apart from ones who were born with it.
[/list]
```

### Design record - why the buff became a trait lottery

**Cause.** The mod overrides vanilla `CONDDcHygiene01` (the Well-Groomed tier, `StatHygiene` 0 to 24) and added `IsCharismatic=0.2x1` to it. `CondRule` applies a threshold loot with coefficient +1 when the stat enters the band and -1 when it leaves, and `CondOwner.ParseCondEquation` rolls the entry's chance on each call. A 0.2 chance therefore adds the trait on 20% of entries and removes it on an independent 20% of exits, so it does not fade with hygiene as intended. `IsCharismatic` is the vanilla personality trait (`fDuration` 0, clamped at 1), which also meant a removal roll could strip a trait the character was generated with, and setting the chance to 1.0 would have done the same on every exit.

**Fix.** The entry is removed. `IsHygienic` and `StatInfectionHealRate` stay, both at chance 1.0, so they come off exactly as they went on. Leaving the tier after the update applies the loot as it is now defined, so no trait is removed from anyone.

## v0.16.3 — 2026-10-12 (ready for Ostranauts 1.0.1.6)

The public_test build 1.0.1.6 stopped most of the plugin from loading (reported by Frederoo). This build runs on both 1.0.1.5 and 1.0.1.6, so it can go up before 1.0.1.6 reaches the default branch.

```
[h1]v0.16.3 - Ostranauts 1.0.1.6 Ready[/h1]
[list]
[*][b]Fixed: the mod broke on the Ostranauts 1.0.1.6 beta.[/b] The kiosk water refill, the tank gauges, your water settings and the crew's preference for the fountain all stopped working. This version works on both the current game and the beta, so nothing breaks when the update arrives. Thanks to Frederoo for the report.
[*][b]Compatible with Ostranauts 1.0.1.5 and 1.0.1.6.[/b]
[/list]
```

### Design record — surviving the 1.0.1.6 pledge rewrite

**Cause.** 1.0.1.6 moved pledges onto time-sliced coroutines (`Pledge2`) over async pathfinding. `BasePledgeFindItem.FindItem(CondOwner, CondTrigger)` returning `CondOwner` became `IEnumerator FindItem(CondOwner, CondTrigger, IteratorResult<CondOwner>)`, and `IsReachable` became a coroutine too. The `[HarmonyPatch]` attribute on the drink patch named the old signature, so `Harmony.CreateAndPatchAll` threw at that class. Every patch class after it went unapplied (kiosk refill, tooltip gauges, the ModeSwitch fountain guard), and the throw left `Plugin.Awake`, so `VersionCheck`, `KioskStock`, `Balance`, `Descriptions` and `Hygiene` never installed either. Separately, `DataHandler.GetTicker(string)` became `GetTicker(string, CondOwner)` (it now stamps `fEpochStart` from that owner's clock), which would have thrown `MissingMethodException` in the recycler's Power-ticker self-heal.

**Fix.**
- `Plugin.ApplyPatches` replaces `CreateAndPatchAll` with one `CreateClassProcessor(type).Patch()` per `[HarmonyPatch]` class, each in its own try/catch. A removed target now costs one feature and is named in the log.
- `DrinkPatch.Install` reads `FindItem`'s signature at startup and applies `DrinkPatchLegacy` (the unchanged synchronous prefix, 1.0.1.5 and earlier) or `DrinkPatchCoroutine` (1.0.1.6+). The coroutine prefix returns its own enumerator: it steps `FindItem` for the tap condtrig, then either writes the tap to `result` or steps vanilla's own search into it. Vanilla is reached by calling the patched `FindItem` behind a `[ThreadStatic] _bypass`. The guard only has to cover the call, because a prefix runs when the method is called, not when its enumerator is stepped. A throw mid-search restarts as vanilla's search (`FallbackToVanilla`). The coroutine class is only loaded through a non-inlined `InstallCoroutine`, so a build without `IteratorResult<>` never resolves it.
- Drink AI Debug: on 1.0.1.6 the drunk item is `result.Value`, so the vanilla re-invocation is gone; the tap census pathfinds per serving as a coroutine and counts not-carried with the build's own trigger (`TIsNotCarriedNotInstalled` on 1.0.1.6, `TIsNotCarried` before).
- `Recycler` resolves `GetTicker` by reflection, preferring `(string, CondOwner)`.

**Checks.** A Mono.Cecil pass resolving every game member reference and Harmony target in the new DLL against the 1.0.1.6 `Assembly-CSharp` is clean (the only misses are the intentional 1.0.1.5 fallbacks). No vanilla entry the data overrides changed in 1.0.1.6; that update touched only `attackmodes.json`, `condtrigs.json` and `tickers.json`, and the `Power` ticker is unchanged.

## v0.16.2 — 2026-09-28 (the recycler gets the full damaged lifecycle)

A damaged Water Recycler could not be uninstalled. The only way to move one was to repair it where it stood (reported by Blaik79). Separately, a recycler that wore out was destroyed outright, while every other water item drops to a repairable Damaged state.

```
[h1]v0.16.2 - Recycler Repairs[/h1]
[list]
[*][b]Fixed: a damaged Water Recycler can now be uninstalled.[/b] Haul it away and repair it loose, or reinstall it damaged and repair it in place. Thanks to Blaik79 for the report.
[*][b]A worn-out recycler no longer vanishes.[/b] Like the tanks and shower, it now drops to a repairable Damaged state. A filter that was loaded stays in its inventory.
[*][b]Compatible with Ostranauts 1.0.1.5.[/b]
[/list]
```

### Design record — recycler damaged lifecycle

**Cause.** The v0.12.1 maintenance pass gave every item a damaged installed form, a damaged loose form, `DmgInstall`/`DmgUninstall`/`DmgLooseRepair`, and a wear mode-switch chain, but deliberately left the recycler on its pre-existing derelict-only `ItmWaterRecyclerDmg` (repair in place, nothing else). The normal `WaterRecyclerUninstall` is gated by `TIsWaterRecyclerInstalled`, which forbids `IsDamaged`, so a damaged unit had no uninstall at all. The working recycler's `Destructable` still pointed at `ACTMechDestroy`.

**Fix (data only).** Mirrors the tanks and core `AtmoScrubber01`:
- `TIsWaterRecyclerInstalledDmg` / `TIsWaterRecyclerUninstalledDmg` condtrigs.
- `ItmWaterRecyclerDmgLoose` CondOwner and item def (reusing the already-shipped `ItmWaterRecyclerDmgLoose` sprite and the loose recycler's 2x2 sockets).
- `WaterRecyclerDmgUninstall`, `WaterRecyclerDmgInstall`, `WaterRecyclerDmgLooseRepair` (same parts as the in-place repair).
- Working and loose recycler `Destructable` repointed to `ACTWaterRecycler[Loose]Damage` → `MSWaterRecycler[Loose]Damage` → `ItmWaterRecycler[Loose]Damage` → the damaged form.

**The filter.** `CondOwner.ModeSwitch` moves the old CO's container contents into the new CO and drops whatever doesn't fit. The old `ItmWaterRecyclerDmg` was not a container, so a loaded filter would have landed on the floor. Both damaged forms now keep `IsContainer`, `TIsFitContainerWaterFilter` and `Inventory`, the same as core `ItmAtmoScrubber01Dmg`. The plugin still only runs recyclers matching `TIsWaterRecyclerInstalled`, so a filter in a damaged unit is never consumed.

**Damage headroom.** `StatDamage` persists across the switch, so the damaged form's `StatDamageMax` went from 8 to 24 (3× the working 8, matching the tanks' and the scrubber's ratio). At 8, a recycler that wore out would have been destroyed straight after turning into the damaged form. Damaged recyclers already in a save keep their stored conds and so gain no filter slot, but the new uninstall applies to them because it keys on `IsWaterRecycler` + `IsInstalled` + `IsDamaged`, which they already have.

## v0.16.1 — 2026-09-15 (hotfix: Ostranauts 1.0.1.3 compatibility)

Ostranauts 1.0.1.3 broke the plugin on load. Rebuilt against the new game, no gameplay changes.

```
[h1]v0.16.1 - Ostranauts 1.0.1.3 Fix[/h1]
[list]
[*][b]Fixed: the mod broke after the latest Ostranauts update.[/b] Plumbing stopped working, errors filled the log, and some saves would not load. The mod is rebuilt for the new game version, and your ships and saves are untouched. Thanks to Xarian, Okies and You Made It wierd for the reports.
[*][b]Compatible with Ostranauts 1.0.1.3.[/b]
[/list]
```

### Design record — the 1.0.1.3 break

**Cause.** 1.0.1.3 changed `DataHandler.GetCondTrigger(string)` to `GetCondTrigger(string strName, bool bClone = true)`. The optional parameter keeps source compatibility, so the code compiles unchanged, but a DLL built against 1.0.0.17 references the one-argument method by exact signature and the runtime no longer finds it. Player report: `MissingMethodException: Method not found: CondTrigger DataHandler.GetCondTrigger(string) at ShipsWater.Plugin.Update`. Every mod built against the old assembly that calls it fails the same way, which matches reports of most mods breaking at once.

**Why the try/catch blocks did not contain it.** The exception is raised when the JIT compiles the calling method, before any of its body runs, so it surfaces in that method's caller. The plumbing tick was caught one level up in `Plugin.Update`, which is why the trace names `Update`. `Patch_ModeSwitch_KeepFountainWater.Prefix` calls `GetCondTrigger` too, and there the caller is the Harmony wrapper around the game's own `CondOwner.ModeSwitch`, so the exception escapes into the game's item swap path. That is the most likely route to the reported save that would not load.

**Fix.** Recompiled against the 1.0.1.3 `Assembly-CSharp.dll`. The IL of the built DLL now references `GetCondTrigger(string, bool)` at all 23 call sites. The default `bClone = true` reproduces the old behaviour, which always returned a clone.

**Audit, so it does not get re-checked.** The clean rebuild has no errors or warnings. The public static API of `DataHandler` differs from 1.0.0.17 only in this method. All Harmony targets resolve with matching parameter names (`Ship.InitShip`, `BasePledgeFindItem.FindItem`, `GUIStationRefuel.SetupFields`/`OnSubmit`, `CondOwner.ModeSwitch`, both `NumbElement.SetData` overloads, `NumberModule.SetData`), as do all reflected private members (`ship`, `rowLifeBlack`, `UpdateFields`, `CondOwner.aTickers`, `BasePledgeFindItem.IsReachable`, `_tfNumbContainer`, `_numberElement`, `_numbList`, `_IsMarkedForDestroy`). The four overridden core entries are still supersets of their 1.0.1.3 versions apart from this mod's own intended edits (`DefecationFinish` gains `CTToiletFlush`, `CONDTickHydration` carries the thirst magnitude).

## v0.16.0 — 2026-09-15 (tank capacities scale with size; descriptions follow the config)

The tank defaults are rebalanced so a bigger tank is always worth its floor space, and every number quoted in an item description now follows the config. Both came from Workshop feedback (Xarian): at 200 / 600 / 1,000 L the 1x1 held 200 L per tile against the 3x3's 111, so a block of Small tanks beat a Large on every measure, and the descriptions kept quoting the shipped defaults whatever the config said.

```
[h1]v0.16.0 - Tank Rebalance[/h1]
[list]
[*][b]Bigger tanks are now worth the space.[/b] Small 75 L, Medium 600 L, Large 2,000 L, and the waste tanks match. Before this a block of Small tanks held more than a Large in the same floor space. Thanks to Xarian for that one.
[*][b]Descriptions show your settings.[/b] Tank capacities, water per shower and the recycler's recovery rate in item descriptions now match what you've set in the config, and update as you change them.
[*][b]Upgrading.[/b] If you never changed a tank capacity, it moves to the new default. If you did, your value is kept. A Small tank holding more than 75 L loses the excess when you load, so set Small Tank Capacity back to 200 first if you want to keep it.
[*][b]Compatible with Ostranauts 1.0.0.17.[/b] The version label on the MODS screen is no longer flagged red.
[/list]
```

### Design record — capacities

**Scaled by volume, not by Xarian's exact figures.** The suggestion was 75 / 1,200 / 2,000. That fixes Small against Large but makes the 2x2 the densest tank (300 L per tile against the 3x3's 222), which moves the dominant choice rather than removing it. Treating each footprint as a cube gives 1x, 8x and 27x the Small: 75 / 600 / 2,025, rounded to 2,000. Litres per tile then rise with size (75 / 150 / 222), so no block of smaller tanks ever out-holds a larger one. The Medium keeps its old 600. The waste tanks mirror the potable sizes, as before. Prices are unchanged (288 / 664 / 1,040 cr), which makes the Large far cheaper per litre; that was left for a later pass rather than folded in.

**Migration.** BepInEx keeps whatever the `.cfg` holds, so without help every existing player would sit on the old numbers until they found Reset. `MigrateTankDefaults` runs in `Awake` before the `SettingChanged` handler is attached and before the self-heal stamps the new version. When the file's `Config Version` stamp is missing or older than 0.16.0, any tank entry exactly on its old default (Small and Small Waste 200, Large and Waste 1000) moves to the new default, and one log line lists what moved. A value that differs from the old default was chosen by the player and is left alone. The version gate means a player who sets 200 on purpose after upgrading is never overridden. An unstamped fresh install is migrated as well, which is a no-op because it already holds the new defaults.

**Shed water on upgrade.** `WaterMath.ClampToCapacity` trims every tank to its configured capacity each tick, so a migrated Small tank above 75 L loses the excess on the first tick after load. That is the existing, documented behaviour of lowering a capacity, and the change note tells players how to avoid it.

### Design record — descriptions

**Where the text lives.** `CondOwner.SetData` copies `strDesc` from its `JsonCondOwner` template at spawn, and the mega tooltip's `ItemModule.SetData` prints `co.strDesc`. `Interaction`'s constructor copies `strTooltip` from its `JsonInteraction`, and `DataHandler.GetInteraction` builds a fresh one on each call. So `Descriptions` re-stamps the templates in `dictCOs` and `dictInteractions`, which covers anything spawned or loaded afterwards, and sweeps `DataHandler.mapCOs` so objects already in the world update when a slider moves. No Harmony patch is involved.

**The JSON stays the source of the wording.** Each description quotes its value at the shipped default, so a no-BepInEx install still reads correctly. The plugin formats the config entry's `DefaultValue` the same way the JSON writes it (`#,##0.#` + ` L`, or a whole percentage), finds that text and swaps in the live value. Originals are recaptured on every `LoadComplete` and each apply substitutes from them, so repeated applies never compound. If a description stops quoting its default, which is what a future default change without a matching text edit would look like, a warning names the entry and its text is left as shipped.

**Scope.** The six tank capacities (installed, loose, damaged and damaged-loose templates of each), the shower cost (the shower templates plus the `SeekShower` and `SeekShowerLowNeed` tooltips) and the recycler recovery fraction. The toilet description quotes no flush volume, and the filter's 6,000 L life is data, not config.

**Stale text fixed on the way.** The shower description still claimed a reservoir, which v0.7.4 removed; it now says the water comes straight from the tanks. The recycler description, its panel tooltip, its Auto status text and the `Recovery Fraction` config description all said reclaimed water goes to the Large tanks, but the recycler has filled any installed tank, largest first, since v0.7.0. The Small tank also dropped "about a week of water for a lone spacer", which no longer holds at 75 L.

**Game version.** `strGameVersion` moved from 1.0.0.11 to 1.0.0.17, the installed build as reported by the deploy check. Cosmetic: it clears the red MODS-screen flag and is not a fresh compatibility audit.

## v0.15.1 — 2026-08-20 (maintenance: startup log reports the drinking config, 1.0.0.11 label)

Housekeeping only. Nothing about the water system's behaviour changes, on your ship or anywhere else. A Workshop report of a sink not drawing from the tanks turned out to be `Allow Drinking From Sink` sitting at its default of off, which is the designed behaviour, but confirming that took a read of the source: neither that toggle nor `Drink Water Priority` appeared anywhere in the log, so an attached log could not answer the single most common question asked of this mod. Both now print on the startup line. The compatibility label is also caught up to the current game build.

```
[h1]v0.15.1 - Maintenance[/h1]
Housekeeping. Nothing changes on your ship.
[list]
[*][b]Compatible with Ostranauts 1.0.0.11.[/b] The version label on the MODS screen is no longer flagged red.
[*][b]The log now records your drinking settings.[/b] If you send me a log when something looks wrong, it now shows whether Allow Drinking From Sink is on and where thirsty crew look first, which is the answer to most "my sink won't draw from the tanks" reports. The sink itself behaves exactly as before.
[/list]
Safe to add mid-save, and safe to skip if nothing has been troubling you.
```

### Design record — the diagnostic gap

**The report that prompted it.** A user's sink was not drawing from the tanks. The log was complete enough to clear every other suspect: the DLL and data pack handshake matched at v0.15.0, the plumbing census showed the mod detecting the sink (`sinks=1`) with 200 L available (`potable=1(200/200L)`) on a ship whose Small Water Tank was also serving as its fountain (`fountains=1`), and there were no exceptions anywhere. What it could not show was the one field that decided the outcome. `Allow Drinking From Sink` defaults to off, and the off path does not merely skip the sink: `Plumbing.Run` calls `DrainDispenser` on it every tick, so the sink is actively cleared of the mod's own tagged serving. Nothing about the symptom hints at a setting, which is what makes the default read as a fault.

**Why these two fields and not a full config dump.** `Drink Water Priority` shares the property that makes the sink toggle worth printing: it is behaviour-shaping, it is invisible everywhere else in the log, and its symptom ("my crew ignore the fountain") reads as a bug. Everything else is either already observable (tank capacities appear in the plumbing census as the denominator of `potable=N(x/yL)`) or does not change behaviour in a way a user would report. The values are printed under their exact config-manager key names so a reader can map them straight to the F1 panel rather than guessing which setting a friendlier phrasing referred to.

**Deliberately not added.** `Verbose Logging` state. A log with no `[Plumbing]` census lines is currently ambiguous between a broken mod and a user who never turned verbose on, so there is a real case for it, but it is a separate judgement from the drinking knobs and was left for its own release rather than folded in here.

**Game version.** `strGameVersion` moved from 1.0.0.7 to 1.0.0.11, read from `bundleVersion` in `Ostranauts_Data/globalgamemanagers` rather than assumed. This is cosmetic and clears the false red flag on the MODS screen; it is not a claim that a fresh audit was run against 1.0.0.11, and the v0.15.0 audit against 1.0.0.7 remains the last full compatibility pass.

## v0.15.0 — 2026-08-09 (Ostranauts 1.0 compatibility pass + two behaviour fixes)

The game reached **1.0.0.7**, so this is a full audit against the new assembly plus the two real faults it turned up. Nothing in 1.0 breaks the mod: every Harmony patch target, reflected member and data override still resolves, and the plugin was already loading cleanly on 1.0.0.7 before a line of this was written. What 1.0 *did* do is add roughly a dozen stations the kiosk stocking had never heard of, and the audit separately found that the crew's shower preference had been ordered backwards.

```
[h1]v0.15.0 — Ostranauts 1.0 ready[/h1]
Checked against 1.0.0.7 top to bottom, plus the two problems the check found.
[list]
[*][b]Compatible with Ostranauts 1.0.[/b] Nothing broke. Every hook the mod uses still works, your save and everything installed on your ship carry over untouched, and the version label on the MODS screen is no longer flagged red.
[*][b]Fixed: water gear missing from the new 1.0 stations.[/b] 1.0 brought a lot of new stations, and each one has its own shop stock, so tanks, showers, recyclers, waste tanks and filters were only on sale at the handful of stations that existed before. The mod now finds every furnishings, supply and general-store kiosk in the game by itself — 47 of them instead of 11 — and will pick up any station a future update adds without needing a patch from me.
[*][b]Fixed: crew reaching for a wipe with a working shower aboard.[/b] The crew's learned preference was ordered the wrong way round, so a hygiene wipe beat the shower whenever one was to hand, and they only showered when they ran out. This is very likely what was behind the long-standing "my crew won't use the shower" reports. They now head for the shower whenever it is built, has water and is reachable, and fall back to wipes only when it isn't.
[*][b]Fixed: water still on sale after the universe empties.[/b] In the endgame's empty universe the refuel panel's water row now goes dead alongside every other service, instead of being the last shop open.
[/list]
Fine to add mid-save. If your crew have been stubbornly wiping, this update fixes them in place — no reinstall needed.
```

### Design record — the 1.0.0.7 audit

**Verified, so it does not get re-checked:** the plugin compiles clean against the 1.0.0.7 `Assembly-CSharp.dll`; all seven Harmony targets resolve with matching signatures and no new ambiguous overloads (`Ship.InitShip`, `GUIStationRefuel.SetupFields`/`OnSubmit`, `BasePledgeFindItem.FindItem`, `CondOwner.ModeSwitch`, `NumberModule.SetData`, `NumbElement.SetData`); every reflected private member still exists (`rowLifeBlack`, `ship`, `UpdateFields`, `_tfNumbContainer`, `_numberElement`, `_numbList`, `_IsMarkedForDestroy`, `CondOwner.aTickers`, `BasePledgeFindItem.IsReachable`); the engine did not move (only `Assembly-CSharp.dll` and `StreamingAssets/data` changed, every Unity assembly is untouched at 6000.3.10); 1.0 adds no water system of its own, so none of `StatLiqH2O`, `IsVesselWater`, `IsShower01` or `IsWaterRecycler` collides; `GasPrices["H2O"]` is still 5.6; the data schemas are unchanged and there are no new toilet or sink variants to miss; and all four core entries the mod overrides (`ItmToilet01`, `DefecationFinish`, `CONDTickHydration`, `CONDDcHygiene01`) are still exact supersets of their 1.0.0.7 versions, so no dev change is being quietly reverted.

**`NumbElement.SetData` gained a second overload** taking a `Tuple<string,string>` and an update callback. It delegates to the five-argument one, and our prefix pins the type array, so the one-decimal litre trim is unaffected.

**A trap avoided rather than hit.** 1.0's `NumberModule` multiplies every displayed value by `Condition.fConversionFactor`, and `Condition`'s constructor copies that straight from `JsonCond` with no fallback — unlike `fDuration` and `fClampMax`, which get an infinity default when zero. `JsonCond.fConversionFactor` is a plain auto-property, so **any modded `nDisplayType: 1` condition that omits it renders as `0.000`**. All three of this mod's gauge conditions already declare `"fConversionFactor": 1.0`, so the water, waste and filter-life rows are fine. Worth carrying to the other mods in the suite.

**The refuel panel gained a vessel dropdown** (`ddVessel` over `Ship.GetDockedShips()`), so the panel can be pointed at any docked ship. Both kiosk patches read the panel's own `ship` field rather than the player ship, so they follow the selection for free and are null-safe when nothing is docked. Separately, the devs have now *priced* the blackwater row (`dictPrices["rowLifeBlack"] = 130.9f`) while still initialising it dead and depositing nothing on submit — the feature is still ours to finish, but a priced row is the sort of thing that precedes finishing it, so a future patch implementing blackwater is a live compatibility risk to watch.

### Design record — the kiosk sweep

**A hardcoded pool list has a shelf life, and 1.0 was the expiry date.** `KioskStock` carried eleven pool names covering OKLG, San Diego, BCER and BCRS. 1.0 added `Station_EJDR`, `HQCH`, `JATL`, `JFTS`, `MHNG`(+`_BBL`), `MSUZ`(+`_RB`), `MTRS`, `MVOL`, `SVIR`, `VCBR`, `VENC_Port` and `VNCA_Port`, each with its own `ItmFurnishingsKiosk<FAC>Inv`, `ItmSupplyKiosk<FAC>Inv` and `ItmTrader<FAC>KioskTSDOInv`. Nothing failed and nothing logged: the eleven named pools still resolved, so the mod reported `11/11` stocked while covering under a quarter of the map. That silence is the actual defect — a coverage regression that a "stocked N/N pools" line cannot express.

**Match, don't list.** Pools are now resolved by running a pattern over `DataHandler.dictLoot`: `^Itm\w*(?:FurnishingsKiosk|SupplyKiosk)\w*Inv$` and `^ItmTrader\w*TSDOInv$`. Against 1.0.0.7 that resolves **46** pools, plus `ItmTraderSanDiegoKangInv` as a named extra (Kang sells environment systems and its pool is named after the storefront, not the family), for 47. Validated against the live core data: it matches all eleven previously-stocked pools and produces **zero** specialist false positives — no `Med`, `Faction`, `Scrap`, `Cargo`, `FoodCart`, `Clothes` or `Shoes` pool matches, because the family names (`FurnishingsKiosk`, `SupplyKiosk`, `TSDO`) are specific enough that the anchors do the rest. A `PoolDenyList` is there so a future patch that names something unwanted into a family is a one-line data change rather than a regex rewrite.

**It runs against the merged `dictLoot`**, so a pool another mod introduced is stocked on exactly the same terms as a core one, and the existing "the loaded pool is missing N vanilla entries" gap notice still works per pool. Resolution is sorted so a coverage change between two launches reads as a diff rather than a reshuffle. The per-pool log line moved behind `Verbose Logging` (47 Info lines at startup is noise, not diagnostics); the summary, the gap notices, a missing named extra, and a pattern that matches *nothing at all* are always logged, the last as a warning, because that is what a future rename of the game's shop pools would look like.

### Design record — the shower/wipe ordering

**`GetMove2` does not walk the hygiene history in dictionary order, and the mod's model said it did.** The candidate list is built by inserting each negative-average entry at the **front** whenever its average is `<=` the current head, and otherwise appending it on a 20% roll. The head is therefore always the most negative entry, with a tie going to whichever was seeded last; selection then commits to the first entry in that list with a valid target and breaks. Preference is decided by **magnitude**, and seeding order is only the tie-break.

The pin seeded `SeekShower` first at −10 against `SeekHygiene` at −20, on the documented (and wrong) assumption that dictionary order carried through. Traced against a real save, the resulting evaluation order was `[ACTSeekHygieneAllowTrash(−45.5), SeekHygiene(−20), SeekShower(−10)]`: the shower last. Crew took a wipe whenever one was reachable and showered only when none was — the exact inverse of the intent, and the most likely cause of the "crew keep preferring wipes" reports that v0.8.2 investigated and closed as by-design fallback. **This is a long-standing mod fault, not a 1.0 regression.** It could not be dated: Steam keeps no copy of the previous `Assembly-CSharp.dll` and the depot cache holds only manifests, so there is nothing to diff the old `GetMove2` against. It is fixed on the assumption it was always wrong, which is the safe reading either way.

**The fix is three things, all load-bearing.** `SeedHygiene` now seeds the crew member's *other* learned hygiene entries first and leaves their values alone; gives `SeekHygiene` and `SeekShower` the **same** average, `PinMargin` (10) below the most negative of those others; and seeds the shower **last**. Each pinned opener then satisfies the `<=` front-insert in turn, and the shower wins the tie, so the list resolves to `[SeekShower, SeekHygiene, …others]` deterministically. The wipe is at index 1 by front-insertion rather than by the engine's 20% append, so the fallback is guaranteed rather than probabilistic. Simulated against the seeding and the engine's rule for five cases — the real logged save, a fresh `Abner`, no history at all, a trash-wipe reinforced to −500, and a third-party hygiene opener at −60 — the shower is at the head and the wipe present in every one.

**The pin is computed per crew member, per tick, not fixed.** The engine reinforces whatever the crew actually do, so a learned entry drifts arbitrarily negative and would eventually overtake any constant; deriving the pin from the current most-negative entry means it cannot be outrun. Nothing but the two openers is rewritten, so learning continues everywhere else, and robots (no `StatHygiene`, `Robot` profile) are still skipped.

**`Hygiene AI Debug` now prints the order the engine will evaluate**, replaying the front-insert rule over the history, rather than raw dictionary order. It could not previously have caught this: it printed `SeekShower(-10.0), SeekHygiene(-20.0)` and the surrounding note called that a correct read. A correct read is now equal magnitudes with the shower first. The one thing it does not model is the 20% append, so a tail entry it shows may be absent from a given evaluation; the head, which is what decides the choice, is exact.

### Design record — the empty universe

1.0 added `Endgame.IsEmptyUniverse`, and `SetupFields` initialises every vanilla fluid row with no station inventory and a zero ceiling while it is set, which leaves the slider dead but still shows what is aboard. The water row advertised `STATION_WATER_INV` unconditionally, so it became the only refuel service still trading after the universe empties. It now zeroes both to match. No guard was needed on the deposit side: with the ceiling at zero the slider cannot be dragged, so `fPurchased` stays 0 and the existing `<= 0f` early-out in the submit prefix covers it.

## v0.14.1 — 2026-08-02 (new: 2x2 Medium tanks, plus drinking/salvage fixes)

A requested middle size, and the fixes a review of the drink AI turned up straight after. The 3x3 tank does not fit every ship, and stacking 1x1 tanks to make up the capacity looks like a row of drinking fountains, so both tank lines now have a 2x2 in between. The potable one is a fountain in its own right, so a single 2x2 replaces a block of 1x1s.

The first Workshop upload since **v0.12.3**, so it bundles the v0.13.0 and v0.14.0 work, both of which were built and committed but never published.

```
[h1]v0.14.1 — Medium (2×2) tanks + drinking fixes[/h1]
Both tank lines gain a middle size, on request, and crew are better at deciding where to drink.
[list]
[*][b]New: Medium Water Tank.[/b] A 2×2, 600 L potable tank — the step between the 1×1 (200 L) and the 3×3 (1,000 L), for ships that can't spare a 3×3 bay. Like the Small tank it doubles as a [b]drinking fountain[/b], so one of these replaces a block of 1×1 fountains instead of a row of them.
[*][b]New: Medium Waste Water Tank.[/b] The 2×2, 600 L waste counterpart, so the reclamation side has the same three sizes.
[*]Both are sold at the same furnishing, supply and general-goods kiosks as the rest of the line, salvage off derelicts, and support the full repair, restore and dismantle lifecycle.
[*][b]Better derelict salvage placement.[/b] A wreck that rolls a bulk tank now takes the 3×3 where a 3×3 bay is free and the 2×2 where only a 2×2 is, instead of dropping straight to the 1×1.
[*][b]Fixed: crew walking past the fountain to drink from a locker.[/b] Water you drew off at the fountain yourself stayed marked as "tap water" for the rest of its life, so once you'd stashed a container of it somewhere, thirsty crew would head for that instead of the fountain — the exact behaviour Fountain First exists to stop. Only water actually sitting in a fountain or sink counts now.
[*][b]Fixed: salvaged tanks ignoring your capacity settings.[/b] A tank found on a wreck was filled against the built-in tank size rather than the capacity you'd configured, so a raised setting under-filled it and a lowered one lost the difference on the next tick.
[*][b]Performance:[/b] the drink preference no longer runs for every NPC in the game — it now only applies aboard your own ship, where your taps actually are. Stations with large crowds should tick a little lighter. The Water Recycler also stops holding on to bookkeeping for units you've uninstalled or dismantled.
[*]New config: [b]Medium Tank Capacity[/b] (600 L) and [b]Medium Waste Tank Capacity[/b] (600 L).
[/list]
Fine to add mid-save, and nothing you already have aboard changes.
```

Thanks to **Ithalan** on the Workshop for the request.

### Design record — the Medium tanks

**Sprite resolution is not a free choice.** The world renderer derives an item's tile footprint from its texture, not from its data: decompiled `Item.SetData` computes `vScale = round(texture.width / 16f)` and assigns `_tf.localScale = vScale`, and every texture loads `FilterMode.Point`. `nCols` only builds the socket/clearance grid (`nWidthInTiles = jid.nCols`, `nHeightInTiles = aSocketAdds.Count / nCols`), which is why core's `ItmCanisterLH02` can carry a 7-wide socket mask on a 48 px (3-tile) sprite. A 2x2 fixture is therefore a 32x32 texture, full stop; a 64x64 one would render as a 4x4 object overhanging two tiles of deck on each side. Across the 1,027 core item defs, 959 sit at exactly 16 px/tile and the 64 px/tile outliers are all `nCols: 1` decorative overhangs. The detail budget went into density instead: the new tanks are drawn to the Shower/Recycler standard on the same canvas (bevelled plate, bracket corners, panel seams, hazard chevrons, plumbing riser, level sight gauge, stencilled label, dispensing tap) rather than as a scaled-up 1x1 dome. The body plate is tinted toward the fluid colour, because the 1x1 and 3x3 both read as water at a glance only because their dominant surface *is* the fluid.

**Two fountain condtrigs, not one shared cond.** The obvious refactor is a shared `IsWaterFountain` cond on both fountain tanks with a single condtrig. It is wrong: `aStartingConds` are applied when an instance is *spawned*, and a saved `CondOwner` keeps the conds from the save, so a Small tank already installed in someone's game would never gain the new cond and would stop dispensing the moment they updated. `Plumbing` scans `TIsWaterTankSmallInstalled` and `TIsWaterTankMediumInstalled` separately for that reason.

**`EnsureFountainUsePoint` was 1x1-only.** `SeekDrink` is `fTargetPointRange: 0`, so the crew stand *on* the fountain's `use` tile and it must be an exact tile centre. The v0.12.0 self-heal probed the four tiles at `pos ± 1` world unit, which is correct only for an odd footprint centred on a tile. A 2x2 is centred on a tile *corner*, so `± 1` lands on the midpoint of the tank's own edge, inside the object: the probe would have found nothing walkable and left the fountain unreachable. The probe is now footprint-aware, testing `±(n/2 + 0.5)` on one axis with a `±0.5` lateral offset for even sizes (two candidates per side, four sides). The authored `use` offset for the 2x2 is `-8,-24` for the same reason, not the `0,-16` the 2x2 shower gets away with at range 1.

**Everything else is the established per-item pattern**, applied twice: size cond, installed/loose CondOwners and item defs, install/uninstall installables, item loot, and the full v0.12.1 maintenance set (damaged CondOwners and item defs, `…Dmg` condtrigs, `MS…Damage` mode-switches, dismantle/damage loots, and the eight Undamage/Dismantle/Repair/DmgInstall/DmgUninstall installables). Stats are interpolated on litres between the shipped Small and Large values rather than invented, and `StatVolume 0.6` was chosen so `StatVolume × 1000` matches the configured 600 L default.

### Design record — the drink-AI review

Three findings from a read of the whole plugin against the decompiled game, done straight after the tanks shipped.

**1. A stale `IsShipsTapWater` tag made any stashed water a permanent "tap".** The tag is applied once, when `Plumbing.StockDispenser` mints a serving, and nothing removes it. It outlives the fountain twice over: `ACTDispenseLiquid` **moves** the existing CondOwner (its loot `CTACTDispenseLiquidUs` only applies mood conds, so the transfer is engine-side), and the cond is written to the save regardless of `bPersists` (that flag only gates `ModeSwitch` transfer and zero-tracking; the save writer serialises every entry of `mapConds`). So filling a flask at the fountain and stowing it in a locker created a ship-wide tap that `FountainFirst` then sent crew across the ship to reach, which is precisely the behaviour the setting exists to prevent. The Drink AI Debug line reported it as `TAP:`, so the diagnostic would have pointed at a fountain fault that was not there. Rather than chase every path water can leave a dispenser by, the tag is now **advisory**: a candidate must be held by an installed dispenser (`IsWaterTankSmall`/`IsWaterTankMedium`/`IsSink`, all with `IsInstalled`, matching what the plumbing stocks). A serving in the crew member's own pockets fails that and defers to vanilla, whose inventory-first tier returns the same item anyway. The census gained `inDispenser=` so a stale tag is distinguishable from a dry or unreachable fountain.

**2. The tap preference ran for every character in the simulation.** The `FindItem` prefix gated only on the pledge type and the condtrig name, so each station NPC paid for a second `FindItem` on every drink evaluation: a `bSubObjects: true` walk of every container plus a `Pathfinder.CheckGoal` per candidate, which for a station NPC can only ever return empty. `PledgeDrink.Do` throttles behind `IsSeekDrinkCooldown` (`fDuration 0.017`), so it was bounded rather than per-tick and never got reported, but it is the same cost shape v0.12.1 removed ~298 ms/tick of. Now gated to characters aboard `CrewSim.coPlayer`'s ship.

**3. Derelict salvage filled tanks against the data volume, not the configured capacity.** `TrySpawnWaterTank` read `StatVolume * 1000` while every other consumer reads `Balance.TankCapacity`. They agree exactly at the shipped defaults (0.2/0.6/1.0 → 200/600/1000 L), which is why it never showed, and diverge the moment a player retunes.

**4. The recycler's per-unit caches were only released at the main menu.** `_lastStatus`, `_lastHeartbeat`, `_sessionProcessed` and `_tickerChecked` are keyed by `CondOwner`, and were cleared only on the no-player-ship path, so a recycler uninstalled or dismantled mid-session left an entry pinning a dead Unity object until the player quit to the menu. `PruneCaches` now drops anything absent from the live scan, and runs *before* the no-recyclers early-out so removing your only unit still releases it. A player has a handful of recyclers at most, so it scans the live list with `List.Contains` rather than building a `HashSet` per tick, and allocates the dead list only when there is something to remove, i.e. never in the steady state.

`DrinkPatch._lastDrink` and `Patch_Ship_InitShip._logged` share the shape and are deliberately left alone: both are string-keyed rather than holding game objects, `_lastDrink` is written only when Drink AI Debug is on and is now bounded by one ship's crew (finding 2), and `_logged` is bounded by the derelicts visited in a session. Adding lifecycle management to either would be machinery without a problem to solve.

**Checked and cleared, so they do not get re-investigated:** `Hygiene.StripSinkWash` cannot mutate the template (`CondOwner` builds `aInteractions = new List<string>(jid.aInteractions)` per instance); `EnsureFountainUsePoint` cannot cross-contaminate fountains (`mapPoints` is a per-instance dictionary rebuilt from the item def); the tap tag is not lost across a save (the seventh field of a simple-cond tuple is `bInvert`, not `bPersists`, and the save writer ignores `bPersists` anyway); and damaged water gear correctly leaves the plumbing scans, so `TIsShower01Ready` cannot select a broken shower.

## v0.12.3 — 2026-07-20 (fix: "bar" sinks draining tanks + sinks swallowing poured water)

Two sink fixes, both reported from the Workshop. A sink found full of wine or vodka (the "bar" sinks on pleasure yachts is just the normal sink pre-filled with a non-water liquid) no longer bleeds your water tanks dry, and sinks no longer silently swallow water you pour in by hand.

```
[h1]v0.12.3 — sink fixes[/h1]
Two fixes for how the plumbing treats sinks, both from your reports.
[list]
[*][b]Fixed: a "bar" sink full of alcohol drained your water tanks into nothing.[/b] With Allow Drinking From Sink on, an installed sink topped off with wine or vodka (the ones you find on pleasure yachts) had no room for a water serving, so the plumbing charged your tanks for water it could never place. Every tick it bled a little more, quietly emptying your tanks with nothing to show for it. The plumbing now only draws from the tanks when the serving is actually dispensed, and leaves the sink's wine/spirits completely alone.
[*][b]Fixed: water poured into a sink vanished with nothing in return.[/b] With Allow Drinking From Sink off, the sink used to clear out all water each tick, so anything you poured in by hand disappeared. It now only clears the tap serving the mod itself stocked, so water (or any other liquid) you put in a sink stays put.
[/list]
No action needed, and existing saves are unaffected.
```

### Design record — v0.12.3

**Bug 1 — the tank drain.** The "bar" sinks are not a distinct item: they are the vanilla `ItmSink01` (a 4x3 = 12-cell `TIsFitContainerLiquid`) that spawned full of `LiquidRiceWine` / `LiquidVodka` (conds `IsLiquor`/`IsLiquid`, not `IsWater`). `Plumbing.StockDispenser` counts only `IsWater` contents into `have`, so a wine-full sink reads `have == 0` forever and enters the mint loop every tick. There it called `WaterMath.Draw(tanks, 0.25L)` *before* checking the `AddCO` result. Into a full container `AddCO` returns the un-placed serving (`leftover != null`), so no water was ever dispensed, yet the tank was already debited. Worse, `DataHandler.GetCondOwner("LiquidWater")` spawns a real Unity `GameObject` registered in `DataHandler.mapCOs`, and the un-placed serving was dropped without `Destroy()`, leaking a GameObject and a dict entry per tick alongside the water. Requires Allow Drinking From Sink on (the off path never stocks). The fountain and docked-station sink paths shared the same latent leak.

**Bug 1 fix.** Reordered `StockDispenser`: check `leftover` first. If placement failed, `Destroy()` the serving (which de-registers it from `mapCOs` and tears down the GameObject) and break without drawing. `WaterMath.Draw` now runs only after a confirmed placement, so a non-water-full sink costs zero tank water and zero leaked objects, and its contents are never touched.

**Bug 2 — poured water vanishing.** With Allow Drinking From Sink off, the sink path called `DrainDispenser(sink, waterCT)` where `waterCT = TIsWater`, removing *every* `IsWater` unit in the sink each tick, not just the mod's own auto-stocked serving. The only serving that ever needs clearing is the tagged one left behind by a live toggle-off, so this over-reached and deleted water the player deliberately poured in.

**Bug 2 fix.** The drain now filters on `TIsShipsTapWater` (the `IsShipsTapWater` tag every stocked serving already carries) instead of `TIsWater`. Leftover mod servings are still cleared on toggle-off; hand-poured water (untagged) and any non-water liquid stay. Trade-off accepted: crew can now reach and drink player-placed water sitting in a sink even with the option off, but that is player-initiated, not the mod auto-stocking a tap.

## v0.12.2 — 2026-07-16 (fix: derelict salvage error during load)

A small robustness fix. The derelict salvage pass threw a caught error on every ship-init pass that ran before a crew existed (world-gen and save loading), filling the log with red and leaving that pass to spawn nothing. Salvage placement no longer depends on load timing.

```
[h1]v0.12.2 — derelict salvage fix[/h1]
A small fix for a noisy error in the log.
[list]
[*][b]Fixed: derelict salvage error during world-gen and save loading.[/b] The pass that installs water gear on wrecks asked "is this the player's ship?" before the game had picked a crew, which threw an error and skipped that pass. A later pass usually still placed the gear, so salvage itself generally worked — but the log filled with errors and, depending on load timing, a wreck could miss out. The check is now null-safe, so the pass runs cleanly the first time. No action needed, and existing saves are unaffected.
[/list]
```

### Design record — v0.12.2

**The bug.** `Patch_Ship_InitShip.Postfix` guarded with `!__instance.IsDerelict() || __instance.IsPlayerShip()`. The game's `Ship.IsPlayerShip()` is `this == CrewSim.GetSelectedCrew().ship` with no null guard, and `GetSelectedCrew()` returns `aSelected[0]` (a single selected human) or falls back to `coPlayer` — both null until a player crew exists. `InitShip` is a load-state transition that fires during world-gen and save loading, well before crew selection, so the `.ship` dereference threw an NRE that the postfix's own try/catch swallowed as `Derelict salvage spawn failed: …`, aborting that pass' three spawn rolls. `IsDerelict()` was never at fault (it only reads `DMGStatus`), and the existing `aRooms` guard does not help: the crash window is a pass that *has* rooms but not yet a crew.

**Why it mostly still worked.** The spawn is idempotent and derived deterministically from the reg ID, and `InitShip` re-fires on every load-state change, so a later pass (once `coPlayer` is set, e.g. when the wreck loads in near the player) resolved the same rolls and placed the same gear. The failure was therefore usually invisible in play and loud in the log — but a wreck whose only rooms-populated pass fell inside the pre-crew window silently got nothing.

**The fix.** `IsPlayerShipSafe(Ship)` mirrors the game's own null-safe idiom (`CrewSim.shipCurrentLoaded` checks `GetSelectedCrew() != null` before touching `.ship`): no selected crew yet simply means this wreck is not the player's ship. The same un-guarded call was fixed in the Miura Energy Shield Capacitor and Economy Overhaul mods, which had copied the pattern from here.

## v0.12.1 — 2026-07-12 (repair/restore/dismantle, configurable drinking & fixes)

The first Workshop release since v0.10.3, so it bundles everything in between. Water hardware is now fully maintainable (repair, restore, dismantle), crew drinking is configurable, a fountain-reachability bug is fixed, and a periodic performance stutter is gone. The bracketed note below is the Steam change-note for this upload (covers 0.10.3 → 0.12.1).

```
[h1]v0.12.1 — repair, restore & dismantle + configurable drinking + fixes[/h1]
The first update in a little while, with a big one: all water hardware can now be maintained the way the rest of the ship can, crew drinking is yours to tune, and a couple of bugs are squashed.
[list]
[*][b]New: Repair, restore & dismantle for all water hardware.[/b] Every tank, the shower, the waste tanks, the recycler and the filter can now be serviced like core furniture. [b]Restore[/b] a worn item back toward pristine with just tools, [b]repair[/b] a worn-out one with a few parts (they now degrade to a repairable Damaged state instead of vanishing), or [b]dismantle[/b] any of it into component parts for reuse.
[*][b]New: Drink Water Priority setting.[/b] Choose where thirsty crew look for a drink first. [b]Fountain First[/b] (default) keeps them on the ship's fountain over pocket and stored water; [b]Inventory First[/b] lets a flask you keep on them be drunk before they trek back to the fountain (great for salvaging or mining far from base); [b]Nearest[/b] is plain vanilla drinking. Retunes live.
[*][b]Fixed: crew ignoring the fountain.[/b] A fountain placed with its front against a wall left the water it dispenses unreachable, so crew walked past it to a stored bottle (and you couldn't drink from it manually either). Fountains now automatically use a clear walkable tile beside them, so an already-placed one just starts working — no reinstall needed.
[*][b]Fixed: periodic micro-stutter.[/b] The background water tick was scanning the whole ship's — and, while docked, the whole station's — container contents several times every few seconds. It now looks only at installed fixtures, removing a recurring frame hitch that was worst on large ships and at big stations. (Thanks to the player who profiled it and pinned it down.)
[*][b]New: Drink AI debug log.[/b] An optional Debug toggle that logs exactly why crew do or don't use the fountain — handy for troubleshooting.
[/list]
```

### Design record — v0.12.1

**The gap.** ShipsWater items carried `StatDamageMax` (so they wore and, at max, were destroyed by the auto-added `ACTMechDestroy`), but shipped none of the installable-driven maintenance operations core items have: no `Undamage` (restore), no `Dismantle`, and no repair path except the recycler's derelict-spawned `ItmWaterRecyclerDmg`. So nothing could be restored or repaired, and worn items just disappeared.

**The model (copied verbatim from core `Fridge01`).** Three operations, all `installables` keyed to the item by `strActionCO`:
- **Restore** = `<Item>Undamage` / `<Item>LooseUndamage` (`ACTUndamageTEMP`, `strJobType: repair`, `aInputs: []` tools-only, `strProgressStat: StatDamage`, gated by `TIsUndamageableNotContained` = has a `StatDamage` cond). Grinds wear back down; unavailable on a pristine item (no `StatDamage` cond yet).
- **Repair** = `<Item>DmgRepair` / `<Item>DmgLooseRepair` (`ACTRepairTEMP`, real `aInputs`, gated by `TIsRepairableNotContained` = `IsDamaged`). Loots the working form back.
- **Dismantle** = `<Item>Dismantle` / `<Item>LooseDismantle` (`ACTDismantleTEMP`, gated by `TCanBeDismantled` = has `StatDismantleProgressMax`), `strLootOut` a new `Itm<Item>Dismantle` component bundle. Enabled by adding `StatDismantleProgressMax` to the working condowners.

**Degradation to the damaged state (mode-switch chain).** A working item's `Destructable` update-command was repointed from `ACTMechDestroy` to a per-item `ACT<Item>Damage` loot → `MS<Item>Damage` interaction (`objLootModeSwitch`) → `Itm<Item>Damage` item-loot → swaps the condowner to its `Itm<Item>Dmg` form. So at max wear an item becomes Damaged (repairable) rather than destroyed; the damaged form then destroys normally if neglected further. Damaged variants reuse the pre-made `…Dmg`/`…DmgLoose` sprites the mod already shipped, add `IsDamaged` + `StatRepairProgressMax`, and **drop their functional cond** (`IsVesselWater` / `IsVesselWasteWater` / `IsWaterFixture` / `IsWaterFilterReady`) so a broken unit stops working. `IsDamaged` was also added to the `aForbids` of the per-item `…Installed` condtrigs so a damaged unit is excluded from the plumbing scans (notably the fountain, keyed on `IsWaterTankSmall`) and offers only its damaged install/uninstall.

**The recycler** keeps its existing derelict-spawned `ItmWaterRecyclerDmg` + `WaterRecyclerDmgRepair`; it only gains Restore + Dismantle (no second damaged variant / mode-switch).

**Performance: the background tick no longer deep-walks inventory.** A user profiler trace (BepInEx SimpleMonoProfiler) showed `Plumbing.Run()` at ~298 ms every ~3 s (plus Hygiene/Recycler ~36 ms each), causing a periodic micro-stutter. Root cause: every ship-wide scan passed `bSubObjects: true` to `Ship.GetICOs1`/`GetCOs`, and `Ship.VisitCOs` always visits top-level objects directly but with `bSubObjects` *also recurses into the full contents of every container* — and the docked-station pass repeated that across the entire station complex. The plumbing did ~9 such deep scans per tick. Since every target (installed tanks, fixtures, fountains, sinks, recyclers) is a top-level ship object (`objCOParent == null`), the descent was pure waste. All the per-tick installed-fixture scans in `Plumbing`/`Recycler`/`Hygiene` (and the on-open `KioskPatch` tank scan) were switched to `bSubObjects: false`, and the one scan that legitimately needs the descent (the pre-v0.5.0 gas-sim strip, which can reach a loose tank in cargo) now runs once per session behind a `_gasMigrationDone` flag instead of every tick. The shower census already used `false`, confirming top-level reachability.

**Authoring.** ~115 interlocking objects (Dmg condowners/items, mode-switch loots+interactions, undamage/dismantle/repair/dmg-install installables, condtrigs, dismantle bundles) were emitted by a generator from a per-item spec + the exact core templates, written to new `*_shipswater_maintenance.json` files (existing files untouched apart from the working-condowner edits and the six condtrig forbids). Every reference (action CO, CTThem, loot, sprite, mode-switch chain) was cross-checked against the merged mod+core data before shipping.

## v0.12.0 — 2026-07-12 (choose where crew drink from first)

Crew drinking priority is now a setting. By default they still prefer the ship's fountain over stored and pocket water (the behaviour that stops them wandering to a random locker for a bottle), but you can now flip that: **Inventory First** makes them sip from a flask you keep on them before trekking back to the fountain, which is what you want when salvaging or mining far from base. A third **Nearest** mode restores plain vanilla drinking. Prompted by a Discord request for keeping a personal flask on crew during salvage runs.

```
[h1]v0.12.0 — choose where crew drink from first[/h1]
[list]
[*][b]New: Drink Water Priority setting.[/b] A new option in the Balance section controls where thirsty crew look for a drink first. [b]Fountain First[/b] (default, the old behaviour): they prefer the ship's fountain/sink over water in their pockets or in ship containers. [b]Inventory First[/b]: water carried in their own pockets (a flask or ration you keep on them) is drunk before they walk to the fountain — handy when salvaging or mining far from the fountain, so they sip from the flask instead of making trips. [b]Nearest[/b]: vanilla drinking, no fountain preference at all — they drink whatever reachable water the game finds first (this is a first-match, not a true shortest-walk, so it can pick a farther source). In the first two modes, stored ship containers are always the last resort. Changes apply live.
[*][b]New: Drink AI Debug log.[/b] A new Debug option logs one line each time a crew member's drink decision changes — who, the active mode, whether they carry water and whether a reachable fountain was found, the decision, and the exact source they drink (TAP / POCKET / STORED container / GROUND). Turn it on if crew seem to ignore the fountain; the log says precisely why.
[*][b]Fixed: crew ignoring a fountain they couldn't quite reach.[/b] A fountain (installed Small Water Tank) placed with its front tile against a wall left the water it dispenses unreachable — so crew walked past it to a stored bottle even on Fountain First, and it couldn't be drunk from manually either. The plumbing now automatically points the fountain's drink spot at a clear walkable tile beside it, so an already-placed fountain just starts working (no reinstall needed).
[/list]
```

### Design record — v0.12.0

**The request.** A player keeps a small flask on their crew so they drink on the spot during salvage/mining runs, but the mod's tap preference (added to stop crew raiding random lockers for bottles) made them ignore the flask and trek back to the fountain. Both behaviours are legitimate, so the priority became a config choice rather than a fixed order.

**Vanilla drinking order.** Autonomous drinking is `PledgeDrink.Do → BasePledgeFindItem.FindItem(coUs, ctItemType)`: it first checks the crew member's own inventory (`coUs.GetCOs(false, ctItemType)`, returns `[0]` immediately) and only then does an *unordered* ship-wide `GetCOs(..., bSubObjects: true)` where the first reachable/not-carried match wins. So vanilla is inventory-first, then nearest-anything — the "nearest-anything" tier is what dragged crew to lockers.

**Implementation (`DrinkPatch.cs`).** The existing `FindItem` prefix on the drink pledge's primary `TIsHydratorGood` search now branches on a new `DrinkPriority` enum config (`Balance > Drink Water Priority`, read live from `Plugin.DrinkWaterPriority`):
- **Nearest** — return `true` immediately, pure vanilla `FindItem`.
- **InventoryFirst** — replicate vanilla's inventory check (`coUs.GetCOs(false, ctItemType)`); if the crew member carries good-hydrator water, defer to vanilla (its inventory tier returns that pocket item before any ship search). Only when they carry none does it fall through to the tap preference. Net: pocket > tap > stored.
- **FountainFirst** (default) — the pre-existing behaviour unchanged: try a reachable `IsShipsTapWater` item first, else defer to vanilla. Net: tap > pocket > stored.

The tap-preference tier still reuses `FindItem` (exact reachability/not-carried/inventory logic) and still falls through to vanilla whenever no reachable tap exists, so no one dehydrates on dry taps. The enum entry needs no `SettingChanged` handler — the prefix reads `.Value` on every search, so it retunes live for free. Emergency drinking (`TIsHydrator`) and non-drink pledges remain untouched.

**Diagnostic log (`Drink AI Debug`, `DrinkPatch.LogDrink`).** Testing surfaced that the drink decision was opaque - crew appeared to ignore the fountain with no way to see why. The prefix now optionally logs one `Drink[name]` line per decision: mode, pocket count, whether reachable tap water was found (or `not-checked` on the Nearest / InventoryFirst-with-pocket short-circuits), the decision, and the classified source the crew member actually drinks (`TAP` / `POCKET` / `STORED:<container>` / `GROUND` / nothing). It de-dupes per crew member by decision signature like the Hygiene diagnostic, so a steady state logs once. Naming the *actual* vanilla pick when we defer means re-invoking the patched `FindItem` with the same `TIsHydratorGood` condtrig, which would re-enter the prefix; a `[ThreadStatic] _inDiag` guard makes the prefix a pure pass-through during that recomputation so it returns the untouched vanilla result and cannot recurse. A `Fountain First` crew that drinks a stored bottle logs `tap=none`, which reads directly as "no fountain installed / empty / unreachable" - the common cause is simply no stocked, reachable fountain, so the tap preference correctly falls through to vanilla.

**Tap census (added while diagnosing a live report).** First in-game testing showed crew ignoring an installed fountain in every mode, with the drink log reporting `tap=none` but no way to tell whether the fountain held no tagged water or held some that was unreachable. Two probes were added: the always-on plumbing census (`Verbose Logging`) now reports `fountains=/sinks=` counts, and the `Drink AI Debug` line appends `shipTapped=/notCarried=/reachable=` (tagged servings scanned ship-wide into containers) with the first few holders when the decision consulted the tap. `shipTapped=0` isolates a stocking/tag fault; `reachable=0` isolates a pathing/use-point fault. (A ship-wide tapped-serving count was briefly in the always-on census too, but it toggles on every drink as the just-in-time fountain serving is drunk and re-minted, so it was dropped from that line to avoid churn - the on-demand `shipTapped` covers it.) The census re-runs `FindItem`'s own scan and reachability probe read-only (`Ship.GetCOs` + the private `IsReachable`), and it is not affected by the `_inDiag` guard because it never calls the patched method.

**The real bug the diagnostic found: fountains with an unreachable use point.** In-game testing showed crew ignoring an installed fountain in every mode. The tap census pinned it: `shipTapped=1 notCarried=1 reachable=0 [Small Water Tank:noReach]` — the fountain was detected and stocked with a tagged serving, but `IsReachable` failed. Both the drink pledge and the manual Drink queue `SeekDrink`, which stands on the target's `use` tile at range 0 (`fTargetPointRange=0`). A contained item delegates `GetPos("use")` to its holder, so the water's use tile is the fountain's. The core sink guarantees that tile is walkable through its install socket (`TILWall` behind + `TILFloor` in front); our `ItmWaterTankSmall` only requires `TILFloor` under itself, so it can be installed with its authored `use` tile (one south) against a wall — leaving the water undrinkable (autonomously *and* manually) and the whole fountain preference silently dead for that placement.

**Fix: repoint the fountain's use tile to a walkable neighbour (`Plumbing.EnsureFountainUsePoint`).** Each tick, for every installed fountain, if the current `use` tile is not walkable (`Tile.IsWalkable` against the player as reference), scan the four cardinal neighbours and repoint `mapPoints["use"]` at the first walkable one, converting the world direction back into the fountain's local offset for its current facing (`value = 16*Rot(-θ)*(dx,dy)`, inverting `GetPos`). Idempotent (a walkable tile early-outs next tick), needs no persistence (re-applied each session, so save-loaded fountains self-heal), and fixes already-placed fountains without a reinstall. Chosen over a data socket-constraint fix (which would only help *new* installs and force a reinstall of existing ones) and over touching the core sink (whose socket already guarantees a walkable use tile). The `Drink AI Debug` line now also carries a `useTile=(x,y) wall=/passable=` geometry probe that made this diagnosable.

**"Nearest" is the game's first-match, not a shortest-walk.** Vanilla's ship-wide `GetCOs` search returns the first reachable/not-carried match in iteration order, not the closest by path length, so Nearest mode can send a thirsty crew member to a farther container past a nearer fountain. That is vanilla behaviour the mode deliberately restores; the config text and changelog now say "first-match" rather than implying true proximity.

**Versioning.** Feature release, minor bump 0.10.3 → 0.12.0 across all three handshake surfaces (`Plugin.PluginVersion`, `mod_info.json` `strModVersion`, and the `IsShipsWaterDataVersion` data cond). The `Drink AI Debug` option was added within the same unreleased 0.12.0 cycle.

## v0.10.3 — 2026-07-10 (tank gauges always visible + debug triggers that always land)

An empty tank now looks like an empty tank instead of a tank with no gauge. Prompted by a report that the fill/clear debug triggers "don't seem to work": the real culprit was invisible feedback — an empty waste tank showed no Waste Water row at all, so clearing it looked like nothing happened. The gauges are now permanent, and the debug triggers queue if ticked at the main menu instead of silently doing nothing.

```
[h1]v0.10.3 — tank gauges always visible + debug triggers that always land[/h1]
[list]
[*][b]Fixed: water gauges no longer vanish at empty.[/b] Water and Waste Water tank tooltips (and the toilet cistern and Water Filter life) now always show their litres row, including at 0.0 L. Previously the game dropped the row entirely at zero, so a fresh or drained tank looked like it had no gauge — and "Clear All Waste Tanks" looked like it did nothing (thanks Wulffhound for the report and screenshot).
[*][b]Improved: the Fill/Clear debug triggers now queue from the main menu.[/b] Ticked with no game loaded, they fire the moment you load in, instead of quietly no-oping. Their log lines now also report exactly how many litres were added or dumped.
[*][b]Improved: triggers can't load stuck-ON.[/b] A trigger left ON in the config file (for example by editing the file by hand — which never fires triggers; they only work as live ticks in the config manager) is reset to OFF at startup with a log line explaining why.
[/list]
```

### Design record — v0.10.3

**Why an empty tank had no gauge (game cond mechanics).** A stat condition only exists on an object while its count is positive: `ParseCondEquation` skips zero-amount starting conds (so the tanks' `StatLiqH2OWaste=1.0x0` was always a no-op), `AddCondAmount` early-returns on zero deltas, and `UpdateCondRecords` removes a cond from `mapConds` the moment its count reaches 0. The mega tooltip's `NumberModule` builds one row per *present* `nDisplayType=1` cond, so zero == absent == no row, by design. Consequence: a never-used waste tank showed no Waste Water row, and draining any tank to zero (including via the Clear All Waste Tanks trigger) *removed* the row rather than showing 0 — the "trigger does nothing" report was a feedback vacuum, not a broken trigger (the v0.10.2 pipeline audit verified the trigger path end-to-end).

**Fix: pin the gauge rows in the tooltip (`TooltipPatch.cs`, `Patch_NumberModule_SetData`).** A Harmony postfix on `NumberModule.SetData(CondOwner)` injects a 0.0 L row for the stat each of our water objects should always carry, keyed by identity cond: `IsVesselWater`→`StatLiqH2O`, `IsVesselWasteWater`→`StatLiqH2OWaste`, `IsToilet01`→`StatLiqH2O` (keyed on the toilet, not the shared `IsWaterFixture`, because the shower deliberately has no reservoir), `IsWaterFilterWater`→`StatWaterFilterLife` (a spent filter now reads 0.0 L instead of losing the row). The module's per-frame `OnUpdateUI` refresh reads `GetCondAmount` (0 for an absent cond), so a pinned row tracks the live value both up and back to zero. Private module fields are reached via `AccessTools.FieldRefAccess`; the postfix un-marks a zero-row module for destruction and mirrors the vanilla layout rebuilds; needed a new `UnityEngine.UI` reference (LayoutRebuilder). Data-side alternatives were rejected: `x0` starting conds are unparseable by design, and a tiny nonzero floor would leak phantom water into the draw/deposit economy.

**Debug-trigger hardening (`Plugin.cs`, `Plumbing.cs`).** Triggers only fire via `Config.SettingChanged`, which only a live config-manager toggle raises — hand-editing the `.cfg` does nothing, and a `true` saved into the file binds silently (checkbox renders ON, first click disarms it as a no-op). `DisarmStaleTrigger` now resets any armed trigger to OFF at bind time with a log line saying triggers are config-manager-only. Ticked at the main menu, fill/clear used to no-op with only a log line; they now set a pending flag that `Plumbing.Run` drains on the first tick of the next gameplay session. Fill/clear log lines report litres moved.

## v0.10.2 — 2026-07-10 (THE stuck-version fix: uploads were shipping an old plugin)

This one matters if your config manager has been stubbornly showing an old version (0.8.2) no matter how many times the mod updated: **that was my fault, not yours, and it is now actually fixed.** Every Workshop upload since v0.9.0 accidentally packaged the v0.8.2 plugin DLL alongside the current data files, so the mod half-updated on every machine that got it from the Workshop. This release publishes the matching plugin at last, and adds a guard so any future mismatch names itself in the log immediately.

```
[h1]v0.10.2 — the stuck-version fix[/h1]
[list]
[*][b]Fixed: Workshop updates now actually update the plugin.[/b] Since v0.9.0 the upload pipeline had been packaging an old (v0.8.2) plugin DLL with current data files — which is why the config manager kept showing 0.8.2, config changes seemed stuck, and deleting the config file did nothing, while the Workshop page and MODS screen looked correct. Deep apologies to everyone who spent time troubleshooting their own machines (special thanks to Wulffhound and HailePrime, whose reports and logs pinned this down): your installs were fine all along. After this update, the config manager should read v0.10.2. If it still shows something older, unsubscribe, delete BepInEx/config/com.ostranauts.shipswater.cfg, and resubscribe.
[*][b]New: the mod now checks itself for exactly this.[/b] On every load the plugin compares its own version against the data pack's; if they ever differ again, the BepInEx log carries a loud VERSION MISMATCH error naming both versions, instead of failing silently.
[*]Also includes everything from v0.10.1 (which never reached the Workshop intact): the config file now refreshes cleanly on update, a "Reset All Settings To Defaults" one-click trigger in the Debug section, and the DLL reports its real version in Windows file properties.
[/list]
```

### Design record — v0.10.2

**Root cause of the "stuck on 0.8.2" reports (publisher-side, four releases: 0.9.0 → 0.10.1).** The in-game Upload button publishes the staged folder at `Ostranauts_Data/Mods/ShipsWater` as-is. ModTools' plain `deploy.ps1` refreshed the staged `mod_info.json`/`data`/`images` on every run (so `strModVersion`, the Workshop page, the MODS screen, and the `Data Mod Ships_Water vX` log line always looked current) but refreshed the staged `BepInEx/plugins/ShipsWater/ShipsWater.dll` bundle **only under `-Workshop`** — last run 2026-07-08 during v0.8.2. Every upload after that shipped current data with the 0.8.2 DLL. Diagnosis was confirmed by scanning the staged DLL's bytes (embedded `[BepInPlugin]` string `0.8.2`, LastWrite 08/07 19:02) and by user logs showing `Data Mod Ships_Water v0.10.0` alongside `Loading [Ship's Water 0.8.2]` in the same session, plus the 0.8.2 code fingerprint (single kiosk pool, 6 items) in the mod's own log lines. Undetectable locally because a plain deploy places the fresh DLL straight into the live `BepInEx/plugins`, so the developer's game never loads the bundled copy.

**Fixes.**
- **ModTools (`deploy.ps1`):** a plain deploy now refreshes an existing staged plugin bundle unconditionally (step 9), and post-deploy verification hash-compares the staged bundle DLL against the build and warns `DO NOT upload` on mismatch (step 10). `-Status` already flagged this as `Stage: STALE`.
- **`VersionCheck.cs` (new) + data marker:** the data pack carries its version in a hidden `IsShipsWaterDataVersion` simple cond (version string in the friendly-name field of the 7-tuple; display 0/0 so it can never render; `ParseConditionsSimple` copies it into `DataHandler.dictConds[...].strNameFriendly`, which completes before `LoadComplete` fires). At `LoadComplete` the plugin compares it with `PluginVersion`: match logs one info line, mismatch (or missing marker, i.e. pre-0.10.2 data) logs a `VERSION MISMATCH` error naming both versions and the likely causes. Release checklist is now three version bumps: `PluginVersion`, `strModVersion`, and the marker tuple — forgetting the marker shows up as the mismatch error on the very next local test launch, so the guard polices its own bookkeeping.

## v0.10.1 — 2026-07-10 (config updates cleanly + reset button + DLL reports its version)

A housekeeping release aimed squarely at update and config confusion. The config file now refreshes cleanly when you update, there is a one-click reset to this version's defaults, and the plugin DLL finally reports its real version so a stale or duplicate install is easy to spot. No balance changes.

```
[h1]v0.10.1 — config updates cleanly + reset button[/h1]
[list]
[*][b]New: "Reset All Settings To Defaults" trigger.[/b] In the config manager's Debug section, tick it to restore every setting to this version's shipped default, then it flips itself back off. The one-click way to pull the new recommended values after an update, without hunting down and deleting the config file. It only overwrites your values when you tick it.
[*][b]Config now tracks the installed version.[/b] The config file refreshes itself on update, so new options appear and the version stamp at the top of the file matches the version you are actually running. Your own tuned values are kept.
[*][b]The plugin now reports its real version.[/b] The mod's DLL used to read 0.0.0.0 in Windows file properties, which made "which version is this?" impossible to check outside the game. It now carries its actual version, so a stuck or duplicate install is easy to diagnose.
[/list]
```

### Design record — v0.10.1

Prompted by Discord reports of an installed copy showing an old version in the BepInEx config manager and "stuck" config values that survived deleting the file. The root cause on the reporter's machine was an old DLL winning the load (a stale Workshop download, or a leftover manual/duplicate install), not a versioning fault in the mod: the config-manager version is read from the loaded assembly's `[BepInPlugin]`, so an old version there means an old DLL is loaded, and that old DLL simply regenerates its own old defaults into any freshly-deleted `.cfg`. Two mod-side weaknesses that made this far harder to diagnose (and to self-serve) are fixed here.

**DLL now self-reports its version (`src/AssemblyInfo.cs`, `ShipsWater.csproj`).** `GenerateAssemblyInfo` is off and the csproj `<Version>` had been frozen at `0.7.0` since that release, so every shipped DLL embedded `0.0.0.0` for Assembly/File/Product version — the only real version it carried was the `[BepInPlugin]` attribute string, invisible outside a running game. The version is now single-sourced from `Plugin.PluginVersion`: `AssemblyInfo.cs` derives `AssemblyVersion`/`AssemblyFileVersion`/`AssemblyInformationalVersion`/`AssemblyTitle`/`AssemblyProduct` from that one const (a compile-time constant, so it cannot drift), and the inert `<Version>`/`<Product>` were removed from the csproj so they stop looking authoritative. A user can now read the true version from the DLL's file properties, and the Workshop bridge's own copy manifest carries a real version too.

**Config self-heal (`Plugin.cs`).** BepInEx preserves existing config values across updates by design, and only re-saves the file when the bound key set changes, so a release that merely retuned defaults leaves both the values and the file's `## created by plugin vX` header stale. A hidden `Meta / Config Version` stamp (kept out of the tuning UI via a duck-typed `ConfigurationManagerAttributes` tag) now records the writing version; on a version change the file is force-saved so its header and key set always match the loaded DLL, while user values are preserved. A new self-resetting `Debug / Reset All Settings To Defaults` trigger (same pattern as the fill/clear-tank triggers) restores every tunable to the current defaults in one click — the file-preserving equivalent of deleting the `.cfg` — skipping the internal stamp and the other triggers, with an `_applyingReset` guard so the per-entry `SettingChanged` cascade re-applies the cost loots exactly once instead of once per entry.

## v0.10.0 — 2026-07-09 (water gear sold at every faction kiosk)

Water hardware is no longer an OKLG exclusive. Every tank, the shower, the recycler and its filters now stock at furnishing, supply and general-goods kiosks across all factions and the San Diego start station, so you can kit out your ship wherever you dock.

```
[h1]v0.10.0 — water gear at every faction kiosk[/h1]
[list]
[*][b]Water hardware sold across every faction now.[/b] The whole line — Small and Large Water Tanks, both Waste Water Tanks, the Shower, the Water Recycler and Water Filters — stocks at furnishing, supply and general-goods kiosks at every faction and station, plus the San Diego start-station traders, instead of only OKLG Sundries. It is deliberately kept out of the specialist vendors (weapons, medical, food, clothing, fusion, nav) where it would be out of place. On an existing save, restock a kiosk to see the new stock.
[/list]
```

### Design record — v0.10.0

**Kiosk stock (`KioskStock.cs`).** `KioskStock` previously appended the mod's wares to a single pool, `ItmOKLGFurnishingsKioskInv`. It now injects the same full line into a curated set of 11 loot pools spanning every faction and the San Diego start station:

- **Furnishings kiosks** (`ItmOKLGFurnishingsKioskInv`, `ItmFurnishingsKioskBCERInv`, `ItmFurnishingsKioskBCRSInv`) — the exact analog category; these already sell the vanilla sink, toilet and atmo scrubbers, so the tanks/shower/recycler sit naturally alongside.
- **Supply kiosks** (`ItmOKLGSupplyKioskInv`, `ItmSupplyKioskBCERInv`, `ItmSupplyKioskBCRSInv`, `ItmSupplyKioskInv`) — life-support consumables and hardware (they already stock CO2 filters and air pumps), a strong home for the Water Filter and a reasonable one for the rest.
- **San Diego start station** (`ItmTraderSanDiegoKangInv`, the environment-systems vendor stocking atmo scrubbers / vents / alarms; `ItmTraderSanDiegoTSDOInv`, the general store, mirrored at the BCER/BCRS stations as `ItmTraderBCERKioskTSDOInv` / `ItmTraderBCRSKioskTSDOInv`) — so the gear is stocked from the tutorial start.

Deliberately excluded: the specialist pools (Faction weapons/ammo, Med kiosks, food carts, clothing/shoe traders, Sulaiman fusion, Polaris nav, ship/resource brokers, cargo-pod and scrap kiosks) where water fixtures would read as out of place.

The injection mechanism is unchanged from the single-pool version and stays load-order-agnostic: on `DataHandler.LoadComplete`, each pool's `aLoots` is de-duplicated by item name (`ItemOf` strips the `=qty` suffix and any leading `-`), our missing entries are appended, and the array is re-assigned through the property setter so `ParseLootDef` re-parses it and any later `Trader.Restock` picks it up. Per-item loot defs still live in `data/loot/loot_shipswater.json`. The informational vanilla-gap check (`LogVanillaGap`) was refactored to read the core `data/loot` files **once** into a pool→entries map (`LoadVanillaPools`) instead of re-scanning every file per pool, and a per-pool line plus a running total are logged.

**Also in this release.** `strAuthor` corrected to `Valtorra`. The Workshop / in-game description is now authored solely in `WORKSHOP.bbcode` and synced into `mod_info.json` `strNotes` by the ModTools deploy (so the two can no longer drift); the notes were refreshed to reflect the wider availability, the crew auto-shower behaviour, the sink-drinking toggle and the debug triggers.

## v0.9.1 — 2026-07-09 (debug: fill/clear tanks)

Adds two config-manager triggers for testing: instantly fill every water tank or clear every waste tank on your ship.

```
[h1]v0.9.1 — debug tank triggers[/h1]
[list]
[*][b]New debug triggers.[/b] In the config manager's Debug section, tick "Fill All Water Tanks" to instantly top every installed potable tank on your ship to capacity, or "Clear All Waste Tanks" to instantly empty every installed waste tank. Each flips itself back off after firing - not persistent settings, just one-shot buttons. No effect outside an active game.
[/list]
```

### Design record — v0.9.1

A self-resetting `ConfigEntry<bool>` per action (`Debug` section), following the common BepInEx convention for a config-manager "button" without taking a dependency on `BepInEx.ConfigurationManager`: `Config.SettingChanged` fires the tank scan when the entry flips to `true`, then immediately sets it back to `false`. `Plumbing.DebugFillAllWaterTanks`/`DebugClearAllWasteTanks` reuse the exact `TIsWaterVesselInstalled`/`TIsWasteVesselInstalled` scan and `Balance.TankCapacity` sizing that `Plumbing.Run` already uses, scoped to the player's own ship only (no docked/station reach, same as the rest of Plumbing). A no-op (logged) when there is no active player ship.

## v0.9.0 — 2026-07-09 (Small Waste Water Tank + recycler fill fix + richer logging)

Adds a compact waste tank for tight ships, fixes a case where the recycler could sit idle while a tank had room, and makes the water system explain itself in the log so problems are quicker to pin down.

```
[h1]v0.9.0 — Small Waste Tank & recycler fix[/h1]
[list]
[*][b]New: Small Waste Water Tank.[/b] A compact 1×1 holding tank (200 L), the waste counterpart of the Small Water Tank, for ships without room for the 3×3. Buy it at the OKLG Sundries kiosk, build it, or salvage one from a derelict. Its capacity is a config slider like the other tanks.
[*][b]Fixed: the Water Recycler now refills any water tank.[/b] It used to return reclaimed water to Large tanks only, so a ship with just a Small tank (or a full Large tank while a Small one had room) would show the recycler powered, filtered and fed, yet never rising. It now fills any installed tank, Large or Small, bulk tanks first. It also measures tank room against your configured capacity, so lowering a tank's capacity in the config no longer makes reclaimed water quietly vanish.
[*][b]Clearer diagnostics.[/b] With Verbose Logging on, a running recycler now logs its progress (litres reclaimed, filter life, waste and tank room left), and the plumbing logs a one-line water-system summary (how many tanks, how full, how many recyclers and fixtures) whenever it changes. If a recycler ever idles, the log now names the exact reason and the tank counts behind it.
[/list]
```

### Design record — v0.9.0

Three linked pieces of work (feature, bug fix, diagnostics), all mirroring existing patterns in the mod.

**Small Waste Water Tank (new item).** A 1×1 / 200 L waste tank modelled on the Small potable tank's footprint and the Large waste tank's behaviour. It carries `IsVesselWasteWater` (so `Plumbing` waste capture and the `Recycler` waste draw pick it up automatically, via the existing `TIsWasteVesselInstalled` / `TIsWasteVesselAny` triggers) plus a new size cond `IsWaterTankWasteSmall`, and deliberately does **not** carry `IsWaterTankWaste` — that keeps its install action and its capacity config cleanly separate from the Large tank (otherwise `TIsWaterTankWasteUninstalled` would match it and the Large install action could target it). Files: `conditions_simple` (new descriptive cond), `condtrigs` (`TIsWaterTankWasteSmallInstalled/Uninstalled`), `condowners` (`ItmWaterTankWasteSmall` + `...Loose`, base 220, StatVolume 0.2, mass 12, install/uninstall 400, DamageMax 12), `items` (1×1 defs), `installables` (`WaterTankWasteSmallInstall/Uninstall`, APPS), `loot` (loose item loot). Kiosk: `KioskStock` appends `ItmWaterTankWasteSmallLoose=1.0x6`. Config: new `Small Waste Tank Capacity` (Tanks, default 200); `Balance.TankCapacity` checks `IsWaterTankWasteSmall` before `IsWaterTankWaste`. Salvage: `DerelictSpawn.TrySpawnWasteTank` now runs the same large-vs-small size sub-roll as the potable tank (reuses `DerelictLargeTankChance`, falls back to Small when no 3×3 space is free). Art: `tools/make_sprites.py` gains `make_tank_waste_small()` + loose — the 1×1 dome recoloured to the murky grey-green waste palette with dark mounting brackets and a sludge droplet, plus the standard Dmg/Loose/normal variants (6 PNGs).

**Recycler fill fix (`Recycler.cs`).** Two root causes behind "recycler powered, filtered, tank not full, but nothing happens":
1. It selected refill targets with `TIsWaterTankLargeInstalled` (`IsWaterTankLarge`) only, so any potable headroom in a Small tank was invisible and the unit idled reporting "no room in the Large Water Tanks." Now it selects `TIsWaterVesselInstalled` (any installed `IsVesselWater` tank) and fills bulk (Large) tanks first, Small tanks (the visible plumbing buffer) last.
2. It measured tank room as `StatVolume * 1000` (raw physical volume) while the plumbing tick clamps tanks to the *configured* `Balance.TankCapacity`. If a player lowered a tank's capacity, the recycler reclaimed into phantom room above the cap and the next plumbing tick clamped it away — waste drained and filter worn for water that silently vanished. `TotalRoom` and `FillPotableTanks` now both use `Balance.TankCapacity`, consistent with the clamp.

**Logging (`Recycler.cs` + `Plumbing.cs`, under the existing Verbose Logging, default on).**
- Recycler: a RUNNING unit emits a progress heartbeat at most once per 60 game-seconds (cumulative litres reclaimed this session, plus live filter life / waste / tank room and the waste+potable tank counts), so a working unit shows movement instead of falling silent after one line. An idle unit's status line now carries the potable/waste tank counts, so a "no room"/"no waste" stall against `potable=0` or `waste=0` is unambiguous.
- Plumbing: a `[Plumbing] water system:` census line logged only when it changes — potable tanks (count, total/capacity L), waste tanks (count, total/capacity L), recycler and fixture counts — the ground truth for what the recycler can actually see.

## v0.8.2 — 2026-07-08 (shower-preference robustness + opt-in Hygiene AI Debug)

No behaviour change to how the crew choose the shower (that logic is unchanged and, on a full decompile re-check of the game's AI, correct). This is a robustness fix plus a diagnostic to settle the recurring "crew still use wipes, not the shower" reports.

```
[h1]v0.8.2 stability update[/h1]
A small robustness pass on the crew shower behaviour from the last two updates, plus a new troubleshooting option. Your crew behave exactly as before by default.

[list]
[*][b]Hardened the crew's shower preference.[/b] The background job that keeps your crew choosing the shower over wipes used to share one error handler with the plumbing and recycler, so an unrelated hiccup in either could quietly stop it. Each part now runs on its own, so the shower preference can no longer be knocked out by something else going wrong.
[*][b]New Hygiene AI Debug option (off by default).[/b] If your crew still seem to favour wipes over the shower, switch this on in the config and the log will tell you why for each crew member. Usually it just means the shower was busy, the tanks were below one wash, or they were on their work shift (crew only wash off duty).
[/list]
```

### Design record — v0.8.2 (why crew still wipe, and how to see it)

Prompted by continued reports that NPC crew prefer hygiene wipes over the shower on the current (v0.8.1) build. A full re-decompile of the game's AI confirmed the v0.8.0 model is correct and the implementation is sound:

- Hygiene has **no pledge**; it is chosen only by `CondOwner.GetMove2`, the learned scorer. Verified `PledgeFactory` registers no wash/hygiene pledge.
- `GetMove2` builds `list3` from `mapIAHist["StatHygiene"]` in **dictionary order** (`CondHistory.mapInteractions` is a plain `Dictionary`, so Mono preserves our insertion order — it is **not** a sorted dictionary, which would have inverted `SeekHygiene` ahead of `SeekShower` alphabetically), keeps only `bOpener && !bHumanOnly && CTTestUs` entries in a non-increasing-by-average chain, then commits to the **first entry with a valid, non-busy, reachable target** (`num2 < 0` break). `GetCH` reads `mapIAHist` directly and `GetCOScore` is 0 for a seeded entry, so score == the seeded average. Our pin places `SeekShower` first, so it wins whenever it has a usable target; the wipe is the correct fallback otherwise.
- Core wipe `SeekHygiene` shares the **same** `CTTestUs = THasNotGoodHygiene` gate (fires at `StatHygiene >= 24`, i.e. no `DcHygiene01`), so there is no threshold that lets the wipe trigger "earlier" than the shower. The shower's cleanse (`TDnHygiene x120`) fully cleans (StatHygiene band 0–24 = `DcHygiene01`).

So on the current build the wipe wins **only** when the shower is not a usable target at decision time: none installed, no tank holds one wash (`IsShowerReady` clears), every shower `bBusy` (in use — one shower serves one crew member at a time), the target is unreachable (`CheckWalk` fails and benches it 60 game-seconds via `dictRecentlyTried`), or the crew member is on the **Work** shift (self-care runs only off-duty — a base-game shift gate, not a mod fault).

Changes:
- **Isolated the tick jobs.** `Plugin.Update` wrapped `Plumbing.Run` / `Recycler.Run` / `Hygiene.Run` in one try/catch, with the hygiene pin last — so any earlier throw skipped the pin, and an unpinned crew drifts back toward wiping. Each now has its own try/catch.
- **`Hygiene.Diagnose` (opt-in `Hygiene AI Debug`, default off).** For each dirty player-ship human it logs, on change, their hygiene level and shift, the ship's shower census (installed / water-ready / free), the read verdict (which of the causes above applies), and their actual learned `StatHygiene` order (first four entries) so an ordering fault would be obvious. Strictly read-only: `HasCond` / `bBusy` / `GetCondAmount` / a `logOutcome:false` condtrig test. It deliberately avoids `CheckWalk` and `Interaction.Triggered`, both of which mutate state (the former queues a Walk and moves the crew; the latter can reserve items) — so observing never changes behaviour. Reachability and the recently-tried bench are therefore the "ready + free but still wiped" residual, and are named as such in the verdict.

## v0.8.1 — 2026-07-07 (crew prefer the ship's taps over stored water)

Following on from v0.8.0. After all the work getting the crew to shower, they were still wandering off to drink from water bottles stored in cargo and on shelves, which defeats the point of the ship's water system. Now they prefer the ship's taps.

```
[list]
[*][b]Crew now prefer the ship's plumbed water.[/b] A thirsty crew member drinks from the Small Water Tank fountain (or the sink, if you enabled it) before touching water stored anywhere else. Stored bottles and pocket water are used only when no tap is available or reachable, so nobody goes thirsty. This stops them raiding your cargo for a drink.
[/list]
```

### Design record — v0.8.1 (prefer plumbed water over stored)

Discord follow-up: after the shower work, crew still autonomously drank `LiquidWater` out of cargo/shelf containers. Root cause (decompiled): `PledgeDrink.Do` → `BasePledgeFindItem.FindItem` is inventory-first then an **unordered** ship-wide search for any `TIsHydratorGood` item, descending into every container (`bSubObjects`) and returning the first reachable, not-carried match. No data lever reorders it.

Fix, two parts:
- `Plumbing.StockDispenser` tags the `LiquidWater` it dispenses into the sink/fountain with a new `IsShipsTapWater` cond (data: `conditions_simple` + a `TIsShipsTapWater` condtrig). A drained sink (drinking toggled off) holds none, so "tap water" is exactly whatever taps are actually serving.
- `plugin/src/DrinkPatch.cs` prefixes `BasePledgeFindItem.FindItem`, gated to `__instance is PledgeDrink` and the primary `TIsHydratorGood` search only. It asks `FindItem` for a reachable `IsShipsTapWater` item first (reusing `FindItem`, so reachability / not-carried / inventory-first stay the game's own logic; the recursive lookup carries a different condtrig name so the prefix passes it straight through — no loop). Tap water found → drink it; none reachable → defer to the vanilla search (pocket, then stored, then the `TIsHydrator` emergency tier) so no one dehydrates. Eat and every other `BasePledgeFindItem` pledge are untouched; wrapped in try/catch that defers to vanilla on any error.

Net priority for a thirsty crew member: **sink/fountain tap water → their own pocket water → stored bottles → emergency any-hydrator.** That funnels drinking through the plumbed system the mod exists to manage. Left `Do()`'s own flow (Finished/cooldown) completely intact by patching the search, not the pledge action.

## v0.8.0 — 2026-07-07 (crew AI: shower over wipes, on-demand taps)

A behaviour pass on how the crew AI actually uses the water fixtures, prompted by Discord feedback (thanks Wulffhound). The crew now genuinely prefer the Shower, the sink stops offering a wash it never used, and the drinking taps hold no reservoir. No new items; every other default is unchanged.

```
[list]
[*][b]Crew now choose the Shower to clean up.[/b] The game's crew AI only ever reached for hygiene wipes, and never learned the new Shower (or, in the base game, even the sink wash). The crew's learned-behaviour profile is now seeded with the Shower, so a dirty crew member heads for a water-supplied Shower on their own, and falls back to wipes only when there is no shower, no water in the tanks, or they cannot reach one. Applies to new crew and your current crew alike.
[*][b]The sink no longer offers "Freshen Up with Water".[/b] The crew never used it (the game never taught them how), so it was just menu clutter. Cleaning up is now the Shower or wipes, nothing else.
[*][b]Drinking comes from the Water Tank fountain now, not the sink.[/b] By default the crew drink from an installed Small Water Tank (it doubles as a fountain) or from pocket water rations. The sink is no longer a free drinking tap, so the tank is worth installing. Want any sink to work as a drinking tap like before? Turn on "Allow Drinking From Sink" in the config.
[*][b]Taps dispense on demand.[/b] The fountain (and the sink, if you enable it) no longer keeps a small stock of water bulbs. It holds a single serving drawn straight from your tanks when someone drinks, the same way the Shower works. Nothing is offered when the tanks run dry.
[*][b]Heads up on extreme thirst.[/b] If you push the Thirst multiplier well above 3x, the crew can drink so often that the small fullness bump from each drink keeps them from eating, so keep an eye on their nutrition on very high settings. At the default 1.25x there is nothing to worry about.
[/list]
```

### Design record — v0.8.0 (crew AI hygiene preference, on-demand taps)

Discord feedback ("crew never use the sink, only wipes; never drink from the sink") traced to two *different* root causes in the decompiled game, verified against `Assembly-CSharp.dll`.

- **Drinking from a tap is an inventory-first quirk, not a bug.** Autonomous drinking runs through `PledgeDrink.FindItem`, which checks the character's *own* inventory first and only searches the ship — correctly descending into the sink/fountain's contained `LiquidWater`, ignoring `IsHiddenInv` (only `IsLocked` blocks the traversal) — when they carry no water bulb. So crew drink pocket water first and fall back to a tap only when empty; the fountain/sink already worked as that fallback. The tap change below is economy/cosmetic, not a fix.
- **Washing is a learned-behaviour cold-start.** Hygiene has no pledge; it runs through `CondOwner.GetMove2`, a scorer that only ever picks interactions already present with a *negative average* in the character's `mapIAHist["StatHygiene"]`. The shipped human profile (`Abner`) carries the wipe (`SeekHygiene`) but never the sink-wash or a shower, and a zero-history interaction is structurally unselectable (the random-trainer/exploration block is dead code, `flag4 = false`). So a brand-new `SeekShower` could never be auto-chosen unseeded — the same reason vanilla crew never sink-wash. `Hygiene.cs` seeds it: every human clones `Abner` at `PersonSpec.MakeCondOwner`, so the profile is seeded once at `LoadComplete`, and a per-tick pass re-asserts the policy on every living crew member (covering loaded saves, and *pinning* it: the engine reinforces whatever the crew do, and a shower cleans far more than a wipe, so left alone the learned average would eventually push `SeekShower` below `SeekHygiene` and the non-increasing filter below would drop the wipe fallback — re-asserting holds the order and magnitudes).
- **Preference is set by candidate *order*, not magnitude.** `GetMove2` commits to the first candidate (in its non-increasing-by-average list, walked in dictionary order) that has a reachable target, then breaks on the first negative score. So `Hygiene.SeedHygiene` rebuilds the `StatHygiene` history with `SeekShower` inserted **first** (avg -10 → chosen whenever a `TIsShower01Ready` shower is reachable) and `SeekHygiene` **second** and more negative (-20 → survives into the candidate list as the fallback when no shower target qualifies: dry tanks / no shower / unreachable). `GetCOScore` contributes 0 for a seeded entry (empty `mapScores`), so the score is exactly the seeded average. Relies on Mono `Dictionary<>` iterating a freshly-built, append-only map in insertion order — re-verify after a game/Unity update.
- **`SeekShower` made autonomy-eligible.** `GetMove2`'s candidate filter requires `bOpener` (already true), `!bHumanOnly` (was true → now false), and a passing non-null `CTTestUs` (was null → now `THasNotGoodHygiene`, mirroring the wipe's opener). A `SeekShowerLowNeed` variant (human-only, `THasGoodHygiene`) preserves the manual "shower even when clean" option. Only humans accrue `StatHygiene`, so dropping `bHumanOnly` does not let anything odd auto-shower.
- **Sink water-wash removed.** `Hygiene.Run` strips `SeekHygieneWater` from player-ship sink instances each tick (idempotent `List.Remove`). This only removes the manual menu entry — the AI never selected it.
- **Taps are one-serving on-demand.** `Plumbing.StockDispenser` now holds a single `LiquidWater` serving (`DispenserServings = 1`) instead of 2–4, minted from the tanks when drunk. It cannot be zero: `PledgeDrink` needs a physical water item to target, so one serving is the reservoir-free floor.
- **Sink drinking is a config toggle (`Allow Drinking From Sink`, default off).** Because crew drink correctly from any stocked fixture (the inventory-first fallback), an always-stocked sink makes the Small Water Tank fountain redundant. So `Plumbing` only stocks player-ship sinks when the toggle is on; when off it *drains* them each tick (`DrainDispenser`, RemoveCO+Destroy) so they present no drink/dispense target. The fountain is always stocked, and docked station sinks are left alone (they keep station NPCs supplied). Read live, so it retunes without a reload.
- **Thirst↔hunger checked, left decoupled.** Drinking raises fullness (`StatSatiety +1`/drink) but never touches the separate long-term nutrition stat (`StatFood`, the one that actually starves). Auto-eating (`SeekFoodDirect`) fires only while `StatSatiety` is low (`TIsHungry`), so enough drinking *can* suppress meals — but only around ≥3x thirst (water gives +1/drink against a ~24/day satiety drain). Left as-is with a config-description warning rather than decoupling, since the default 1.25x is comfortably safe.

## v0.7.6 — 2026-07-07 (consolidated Workshop upload note — first upload since v0.5.0)

One consolidated, player-facing note for the upload that bundles everything from v0.6.0 through v0.7.6. Paste the block below into Steam's change-note box. The detailed per-version design records are kept underneath.

```
[h1]Ship's Water is now fully customisable[/h1]
Thank you so much to everyone testing this and sending feedback, with a special shout out to Raudskeggr and BlakeIrons on the discussions. You asked for control, so here it is. The whole water economy is now config sliders, and every default is unchanged so nothing shifts unless you want it to.

[b]Make it yours[/b] (in BepInEx/config/com.ostranauts.shipswater.cfg)
[list]
[*][b]Thirst[/b], a 0 to 10x multiplier (default 1.25x). Set it to 1.0 for vanilla thirst, 0 so the crew never get thirsty, or crank it up for a challenge.
[*][b]Shower[/b] and [b]toilet[/b] water per use (default 35 L and 6 L). Slide them down toward a frugal 2 L and 1 L, or the shower right up to a 150 L earth-style soak.
[*][b]Tank capacities[/b] for the small, large and waste tanks (default 200, 1000 and 1000 L).
[*]It all retunes live in a config manager, or on the next load.
[/list]

[b]Water recycling[/b]
[list]
[*]Shower and toilet water now drains into a [b]Waste Water Tank[/b], and a powered [b]Water Recycler[/b] reclaims about 60% of it back into your Large tanks. Stretch a long haul, though the loop never fully closes. The recycler, waste tank and filters sell at the OKLG kiosk, and derelicts sometimes carry them.
[/list]

[b]Fixes from your reports[/b]
[list]
[*]You can now [b]drink from an installed Small Water Tank[/b]. It was missing an access point, so crew could not reach it and you got a Can't get to Water message.
[*][b]Placement[/b], the [b]Shower[/b] now tucks flush against walls. Its clear approach tile sits at the doorway now, instead of behind its back wall.
[*]The loose [b]Small Water Tank[/b] no longer reads as a tiny 2 L container and no longer vanishes when you set it on a cart.
[*]The [b]Shower[/b] no longer keeps its own separate reservoir, it draws each wash straight from your tanks.
[*]The [b]Small Water Tank[/b] now works as a visible reservoir. It dips as it is used and tops back up from your Large tanks a moment later.
[*]Changing a tank's capacity in the config now resizes the tanks you already have, up or down, on the fly. Shrinking one spills only the water that no longer fits, and you never gain water from a settings change.
[*]Uninstalling a [b]Small Water Tank[/b] now keeps the fountain's water with the tank instead of dropping it on the floor.
[*]Tidied up a config option that was showing twice.
[/list]

Hope you enjoy the control, and keep the feedback coming.
```

### Design record — v0.7.5 (Small Water Tank reservoir buffer)

The Small Water Tank now behaves as a visible buffer instead of the draw invisibly hitting the big tank. `Plumbing.Run` partitions the installed water tanks into **small** (buffer) and **reserve** (Large + any other), tops the small tanks to capacity from the reserve at the **start** of each tick (`RefillBuffers`, a free tank-to-tank transfer, no waste), then orders the draw list **small-first** for the rest of the tick. So a drink/wash/flush dips a small tank immediately, and it refills from the reserve on the **next** tick (~one plumbing interval, 2–3 s) — the player watches it drop and top back up. Lone-small (no reserve to draw from) and lone-large (nothing to buffer) both degrade gracefully. The dip's size is naturally proportional to the draw: a shower (~35 L) is very visible, a sip (~0.25 L) less so — and a smaller configured small-tank capacity makes even sips show.

### Design record — v0.7.6 (config resize, keep-water-on-uninstall, testable plumbing)

Smoke-test polish, plus a refactor that makes the tank logic unit-testable.

- **Tank capacity resize (live).** Each tick now clamps every tank's stored water down to its configured capacity (`WaterMath.ClampToCapacity`), potable and waste alike. A lowered cap sheds the excess (water lost, never gained); a raised cap just frees headroom. This is why the small tank finally resizes exactly like the large — previously nothing clamped, so a lowered cap left the tank over-full while a raised cap "worked" only because there was nothing to clamp against.
- **Keep fountain water on uninstall.** A Harmony Prefix on `CondOwner.ModeSwitch` (gated to the Small Water Tank) folds the fountain container's `LiquidWater` back into the tank's `StatLiqH2O` and removes the units *before* the swap drops them — so the water rides over to the loose form on the existing bPersists transfer instead of littering the floor. No loss, no double-count. Verified against decompiled `ModeSwitch` (bPersists copy, then container extract + DropCO), `Destroy` (cascades to `aStack`), and `StackCount` (= `aStack.Count + 1`).
- **Shower cost cap lifted.** With no reservoir, the per-wash cost is no longer bound by the old 50 L reservoir size; the config now allows up to **150 L** (an earth-style soak). It is purely a per-wash cost drawn from the tanks — the wording was clarified to say so.
- **Testable plumbing.** The tank arithmetic (capacity clamp, small/reserve partition, buffer refill, priority draw, waste deposit) moved into a game-free `WaterMath` over an `IWaterTank` interface; `Plumbing` wraps each `CondOwner` in a `CoTank` adapter, behaviour unchanged. Covered by xUnit in `tests/ShipsWater.Tests.csproj` (13 tests, linking `WaterMath.cs` directly). The test project is kept in the repo but **never** built into the plugin DLL or uploaded (ModTools builds `plugin/*.csproj` only; its deploy now also prunes any stray non-runtime file from the staged Workshop folder).

## v0.7.4 — 2026-07-06 (pending upload)

Fixes drinking from the Small Water Tank fountain, removes the Shower's reservoir (it now draws straight from your tanks), and de-duplicates a config toggle.

```
[list]
[*]Fixed: you can now drink from an installed [b]Small Water Tank[/b]. It was missing a use point, so crew couldn't path to it ("Can't get to Water") and the dispensed water piled up unreachable nearby. It now works like the sink - stand alongside and drink.
[*]Changed: the [b]Shower[/b] no longer has its own 50 L reservoir. It draws each wash straight from your tanks (still captured as waste for recycling), so there's no separate pool to watch and it can only be fed by plumbing. Existing showers shed their old reservoir automatically.
[*]Fixed: the config's [b]Verbose Logging[/b] toggle showed up twice (under Salvage and Recycler). It's now a single toggle in a "Debug" section covering both.
[/list]
```

### Design record

**Drink placement.** `ItmWaterTankSmall` had no `mapPoints`, so the core `SeekDrink` interaction (`strTargetPoint: "use"`, `fTargetPointRange: 0`) had no reachable tile to target and failed with "Can't get to Water"; the fountain's stocked `LiquidWater` then read as unreachable clutter. Fixed by giving the tank `mapPoints: ["use,0,-16"]`, mirroring the core Sink — the crew stands on the tile below and drinks from the container.

**Shower reservoir removed.** Dropped `StatLiqH2O` from `ItmShower01`. `CTShowerConsumeWater` no longer drains a reservoir (`TDnLiqH2O`) — it now bumps a `StatShowerPending` pulse via a new `TUpShowerPending` condtrig. The plumbing tick's new `SettleShower` draws `Balance.ShowerLitres()` per pending wash straight from the tanks, banks the same volume as reclaimable waste, and gates `IsShowerReady` on total tank water ≥ one wash. Shower water is therefore plumbed-only (no hand-filling) and still fully config-driven (read live, no loot rewrite — `Balance.ApplyLoots` now only stamps thirst + toilet). Showers installed before this update drop their leftover `StatLiqH2O` on the first tick. The toilet keeps its tank-fed cistern.

**Config de-dup.** Merged `SalvageDebug` (Salvage) and `RecyclerDebug` (Recycler) — both named "Verbose Logging" — into one `VerboseLogging` under a "Debug" section, read by both `DerelictSpawn` and `Recycler`.

## v0.7.3 — 2026-07-06 (pending upload)

Makes the water balance configurable: thirst, shower and toilet costs, and the tank capacities.

```
[list]
[*]New config knobs (BepInEx/config/com.ostranauts.shipswater.cfg) - defaults keep the exact same feel as before, so nothing changes unless you touch them:
[*]"Balance" section: [b]Thirst Multiplier[/b] (default 1.25x, 0-10 - 1.0 is vanilla, 0 means they never get thirsty, 10 is for the masochists), [b]Shower Water Litres[/b] (default 35, 1-50) and [b]Toilet Flush Litres[/b] (default 6, 0.5-20). Slide the shower and toilet down toward ~2 L / ~1 L if you want frugal spacers, or leave them where they are.
[*]"Tanks" section: [b]Small Tank Litres[/b] (default 200), [b]Large Tank Litres[/b] (default 1000) and [b]Waste Tank Litres[/b] (default 1000) - set how much each tank holds.
[*]All of it retunes live if you drag it in a config manager; otherwise it applies on the next load.
[/list]
```

### What it does (design record)

Three water COSTS are each the magnitude of a loot the game applies: dehydration = the `Hydration`
ticker applying `CONDTickHydration` (`StatHydration += 1.0` vanilla, ×`StatHydrationRate` per crew);
a wash = `CTShowerConsumeWater` (`TDnLiqH2O` ×35); a flush = `CTToiletFlush` (`TDnLiqH2O` ×6). The plugin
(`Balance`, off `DataHandler.LoadComplete` + `ConfigFile.SettingChanged`) rewrites each merged loot's
`aCOs` magnitude **in place** from config — the same runtime-mutation trick `KioskStock` uses on the kiosk
pool. Verified against the decompiled `Loot`: assigning `Loot.aCOs` re-parses both the raw strings
`ApplyCondLoot` reads (the `strType:"condition"` thirst loot) **and** the `aCOLootUnits` that `GetCTLoot`
reads (the `strType:"trigger"` shower/toilet loots), so the next tick/wash/flush uses the new number.
Vanilla thirst magnitude is `1.0`, so its config value **is** the ×-vanilla rate; shower/toilet values are
raw litres. `loot_shipswater.json` still ships the defaults (1.25 / 35 / 6) as the no-BepInEx fallback.

Tank CAPACITIES are read live instead of rewritten: `Balance.TankCapacity` reports the configured litres
for a tank's size cond, and the kiosk fill ceiling (`KioskPatch`) and waste-deposit cap (`Plumbing`) call it
directly. It's **plugin-owned water capacity** — the tanks' physical `StatVolume`/mass are left untouched, so
the game's own volume/physics systems don't shift. The shower slider is capped at the shower's 50 L reservoir
and the toilet at its 20 L cistern, so the plumbing can always stage a full use (no stuck/hoarding fixture).
Every default reproduces the old behaviour byte-for-byte.

## v0.7.2 — 2026-07-06 (pending upload)

Fixes the loose (uninstalled) Small Water Tank, which behaved as a tiny 2 L container and vanished when placed on a cart.

```
[list]
[*]Fixed: a loose [b]Small Water Tank[/b] no longer reads as a 2 L container and no longer disappears when set on a dolly/cart. It's now a plain carriable item like the Large tank - carry it, drop it, install it, and it holds its full 200 L once installed and plumbed. Thanks to Raudskeggr for the report.
[/list]
```

### What was wrong (design record)

The **loose** Small Tank (`ItmWaterTankSmallLoose`) wrongly carried three conditions that belong only to the *installed* fountain form: `IsContainer`, a 2×2 `TIsFitContainerLiquid` grid, and `IsHiddenInv`.

- **"Only holds 2 L":** in Ostranauts a liquid container's capacity is set by its inventory grid, not by any stat. Each cell holds two stacked 0.25 L `LiquidWater` units (0.5 L/cell), so a 2×2 grid = exactly 2 L (cf. the core 4×2 Flask = 4 L, 4×4 Flask = 8 L, 4×3 Sink reservoir = 6 L). The tank's advertised 200 L is the abstract `StatLiqH2O` bulk stat, which only fills once installed and fed by the under-deck plumbing — nothing to do with the physical 2×2 grid.
- **Vanishes on a cart:** `IsHiddenInv` means "hidden from inventory" (core `conditions_simple` desc). Core only ever puts it on *installed* fixtures (sink, toilet, fridge, canister) and never on a loose form — the core loose sink `ItmSink01Loose` drops it. Dropping an `IsHiddenInv` object into a cart/dolly grid hides it, so it looks like it disappeared. Our Large and Waste loose tanks lacked `IsHiddenInv`, which is why only the Small tank was affected.

Fix: stripped `IsHiddenInv`, `IsContainer`, `strContainerCT` and `nContainerHeight/Width` from `ItmWaterTankSmallLoose`, so it now matches the working `ItmWaterTankLargeLoose`. The installed `ItmWaterTankSmall` keeps its fountain grid (crew drink real `LiquidWater` from it), and install/uninstall swaps to fresh templates, so nothing else changed. No balance changes in this release — shower (35 L) and toilet (6 L) costs are unchanged pending more feedback.

## v0.7.1 — 2026-07-05 (pending upload)

Fixes the Shower's placement clearance so it fits snug bathrooms.

```
[list]
[*]Fixed: the [b]Shower[/b] can now be tucked flush against walls. Its required clear tile now sits at the doorway (front) instead of behind its back wall, so it only needs its own 2x2 footprint plus one open tile at the entrance - rotate it so the door faces open floor. The footprint and appearance are unchanged.
[/list]
```

### What was wrong (design record)

The Shower's placement mask was cloned from the vanilla Toilet, but the two face opposite
ways: the Toilet's approach tile and its `use` point are both on the top side (self-consistent),
whereas the Shower sprite's doorway is on the **bottom** (`use,0,-16`). So the clone demanded a
clear tile behind the Shower's *walled back* — placing it the natural way (walls-to-walls, door
into the room) forced that tile onto a wall and failed. The Toilet "worked" only because it was
internally aligned. Verified against decompiled `Item.CheckFit`/`SetData` (game 0.15.x): the two
items had byte-identical footprints (2×2), floor requirements and sprites — the sole defect was
the entrance side. Fix: moved the `TILObstructionDismount` pair in `ItmShower01.aSocketForbids`
from the top ring row to the doorway row; nothing else changed.

## v0.7.0 — 2026-07-05 (pending upload)

Adds a full water-recycling loop: shower/toilet water is captured as waste, and a powered
Water Recycler reclaims a fraction of it back into your Large tanks.

```
[list]
[*]New water-recycling loop. Shower and toilet water now drains into a new [b]Waste Water Tank[/b], and a new [b]Water Recycler[/b] reclaims about 60% of it back into your [b]Large Water Tanks[/b] - enough to stretch a long haul well past a bare tank, never enough to close the loop.
[*]The [b]Water Recycler[/b] is a powered 2x2 machine: wire it to your power grid (it has an input node on every side, so a conduit reaching any edge powers it), load a [b]Water Filter[/b], and switch it On or Off from its control panel. While on, it reclaims water whenever there is waste to treat and Large-tank space to fill.
[*][b]Water Filters[/b] are a consumable rated for ~6,000 L of throughput; the recycler will not run without a live one. Recycler, Waste Water Tank and filters are all sold at the OKLG kiosk.
[*]Derelicts can now come with a Waste Water Tank and/or a Water Recycler (sometimes damaged and in need of repair, sometimes with a partly-spent filter loaded). All salvaged water gear now arrives visibly worn instead of pristine.
[*]Fixed: uninstalled (loose) water tanks, showers and recyclers can now be picked up and dragged around the map - they were missing their drag handle. Thanks to Fohcs for the report and the diagnosis.
[/list]
```

### The numbers (design record)

Per crew per in-game day the mod already models ~35 L shower + ~6 L toilet + ~1.5 L drink
≈ **42.5 L used**. The recycler captures the shower + toilet water (**~41 L**, 100% of it;
drinking is deliberately not captured) into the Waste Water Tank, and reclaims **60%** of
what it processes:

- Reclaimed ≈ **24.6 L/crew/day** → net consumption ≈ **18 L/crew/day** — a ~58% cut, but
  the tanks still bleed down, so water remains a resource that runs out.
- One recycler processes **120 L of waste per in-game day** (config `Recycler > Throughput
  Litres Per Day`), i.e. it keeps pace with **~3 crew**; a big crew wants two. Recovery is
  `Recycler > Recovery Fraction` (0.60).
- **Waste Water Tank**: 1,000 L, 3×3. When full it stops accepting and the overflow is lost —
  that loss is the pressure to size storage + treatment to your crew.
- **Water Filter**: 6,000 L of throughput, **hard-mandatory** (no live filter → the recycler
  won't run at all). At ~9,400 cr it reclaims ~3,600 L (~30,000 cr of kiosk water) over its
  life — the filter clearly pays for itself. With the ~22,000 cr machine + waste tank on top,
  the whole rig repays in **~2 in-game months** of steady use and then keeps saving on water.
  It still loses 40% + the filter tax and can't close the loop — and for a short near-station
  run a spare Large Tank still wins — so it stays an **autonomy / self-sufficiency** play that
  happens to pay off over a long campaign. Cassette-futurism dystopia — the house still takes
  its cut; you just come out ahead if you commit.

### How it's built (internals)

- **Waste capture** needs no interaction edits: the plumbing tick already refills the
  shower/toilet reservoirs from the tanks by exactly what was used, so that same volume is
  deposited into the waste tank (`Plumbing.DepositWaste`). Station (mains-fed) fixtures never
  generate waste. The toilet cistern now starts full (20 L) so its one-time initial fill isn't
  miscounted as waste.
- **The recycler is a real wired appliance** — `powerinfos` entry `WaterRecycler01`
  (`fAmount 0.0016`, ≈1.5× a heater), `jsonPI` + `Power` ticker + four input nodes
  `PowerA`–`PowerD`, one tile outside each edge of the 2×2 body, so a conduit reaching any side
  connects (map-points inside a multi-tile body are unreachable). The plugin reads `IsPowered`
  to know the grid is feeding it before it processes.
- **The power-latch root cause (found by decompiling the game's `Powered`/`Electrical`
  components):** a save-loaded item takes its tickers from the *save*, not the mod template — so
  a recycler installed before `aTickers:["Power"]` existed in the data never regained the `Power`
  ticker, was never granted `IsReadyUsePower`, and could never power on regardless of wiring, with
  no error logged. The plugin now self-heals it (`Recycler.EnsurePowerTicker`: detect the missing
  ticker via reflection on `CondOwner.aTickers`, re-attach a fresh `DataHandler.GetTicker("Power")`
  clone), so existing units latch without a reinstall. The powerinfo's `strIntPowerOn/Off` are set
  (required non-null for the latch); `strShutDownCT` is a dead field the engine never reads (kept
  only for parity with core devices). A `[Recycler]` diagnostic line in `BepInEx/LogOutput.log`
  now prints every power gate (`ready`/`ovrOff`/`sigOff`, the breaker state, and per-node
  `conduit`/`sources`/`power`) so any future no-power case names its own cause.
- **On/Off** is the game's own 2-state override panel — a `GUIOnOff` `guipropmaps` entry
  (`WaterRecyclerUI`) opened by a `GUIWaterRecycler` interaction (`strRaiseUI: "Panel A"`). A
  true 3-state ON/OFF/AUTO panel isn't data-authorable in Ostranauts (`GUIOnOff` is hardwired
  2-state, `GUIToggle4x` is a signal patch panel, even the thermostat is 2-state + a sensor), so
  ON simply auto-runs whenever there's waste + a live filter + Large-tank room, and OFF sets
  `IsOverrideOff` which cuts power. (No more plugin-side mode flags or `IsSignalOff` idling.)
- **The filter** copies the CO₂-scrubber cartridge pattern: a 1×1 `strContainerCT` slot,
  swapped through the recycler's `Inventory`. Life (`StatWaterFilterLife`) is worn down by
  litres processed in the plugin; at zero the `IsWaterFilterReady` flag clears and the unit
  stops until swapped.
- **Throughput is game-time-scaled** via `StarSystem.fEpoch` (respects pause and time-warp),
  not real seconds.
- **Derelict salvage** (`DerelictSpawn`): independent rolls off salted reg-ID hashes — waste
  tank ~15%, recycler ~10% (~30% of those broken → repairable `Dmg` variant, ~33% of working
  ones carrying a 150–750 L filter). Everything salvaged (including the existing water tanks)
  gets a random `StatDamage` 0–80% of max — worn, never destroyed. Placement now handles the
  recycler's even 2×2 footprint.
- **Loose-item drag fix** (reported by Fohcs) — every cumbersome loose form (both water tanks,
  the shower, the new waste tank and recycler) was missing `mapSlotEffects: ["drag", "Blank"]`,
  so an uninstalled item couldn't be grabbed or dragged on the map. Core cumbersome looses
  (`ItmCanisterLH02Loose`, `ItmAICargo01Loose`, …) all carry it; added to all five. The
  pocketable Water Filter is unaffected (it goes to hand/inventory, not dragged). A pre-existing
  bug on the shipped tanks/shower, fixed here alongside the new items.

## v0.6.0 — 2026-07-04 (pending upload)

```
[list]
[*]Shop compatibility rework: Ship's Water no longer ships a merged kiosk pool - the plugin now adds its tanks and shower to the OKLG furnishings kiosk at runtime, after every mod has loaded. Load order no longer matters for shop stock, and this mod can no longer drop (or be dropped by) another shop mod's wares.
[*]Stations: fixed a bug where docking at a station silently drained your water tanks into the station's toilets (up to a few hundred litres at the big station complexes). Station facilities are now on their own municipal mains - held full for free while you're docked - and your tanks are never touched.
[*]For anyone worried about station NPCs: they were never at risk. Station sinks restock themselves in the base game (they're built on the game's trader system, which this mod doesn't touch), and toilets have no water requirement to use - a dry cistern just means the flush is cosmetic.
[/list]
```

- Deleted `data/loot/loot.json` (the vanilla ∪ Sundries ∪ SW union pool);
  `loot_shipswater.json` (per-item loot defs) remains — mod items still need those to
  resolve out of `dictLoot`. New `plugin/src/KioskStock.cs` appends the three entries
  (small tank ×6, large tank ×3, shower ×6 — unchanged) to `ItmOKLGFurnishingsKioskInv`
  on `DataHandler.LoadComplete`, the engine's once-per-launch "all mod data merged" event.
- If the winning pool lacks vanilla entries (e.g. a shop mod's pool predates a game
  update), the plugin logs the gap as INFO rather than re-adding them — the winning
  mod's pool is respected as-is.
- Existing saves see the change at the kiosk's next natural restock (or `ForceRestock`).
- **Plumbing is now scoped to the player's ship** (`bAllowDocked: false` on every scan).
  Docking is mutual and `GetAllDockedShips` recurses through the whole station complex,
  and the global `ItmToilet01` override gives every toilet a 20 L cistern — so each
  docked plumbing tick was filling every station toilet from player tanks (~25 toilets
  at K-Leg ≈ 500 L, silently, since v0.4.0). Accepted regression: a second ship docked
  to the flagship no longer shares the flagship's plumbing network.
- **New mains pass:** docked ships passing the game's own station test
  (`IsStation() || IsSubStation()`) get `IsWaterFixture` reservoirs topped to capacity
  and plain non-Trader sinks stocked with `LiquidWater`, free (covers the two
  landing-zone stations shipping plain sinks, JATL LZ and JPTN). Station Trader sinks
  (`ItmSink01Station`) were already excluded — `TIsSink01Installed` forbids
  `IsTraderNPC`. Foreign tanks/fountains are never filled (that would be free tank
  water for the player).
- Verified in the decompile: `DefecationFinish` has no water gate (`CTTestThem: null`);
  `Condition.AddAmount` clamps stats at 0 (no negative cisterns); station sinks re-roll
  3–7 `LiquidWater` every 24 in-game hours via the `RestockSupplyKiosk` ticker
  (`bTickWhileAway: true`), so station drinking water is infinite in vanilla with or
  without this mod.

## v0.5.0 — 2026-07-04 (Workshop update ~12:13pm)

```
[list]
[*]The Small Water Tank now doubles as a drinking fountain: crew drink straight from an installed tank, and you can fill bottles and containers from it too.
[*]Water tanks no longer show a bogus "Temperature (Gas): -273.15C" row on their tooltip - tanks already placed in your save clean themselves up automatically.
[*]Tank water levels now display to one decimal (79.4 L, not 79.372 L).
[/list]
```

- Small tank is a sink-style liquid container (`SeekDrink`/`ACTDispenseLiquid`), kept
  stocked with 2–4 `LiquidWater` servings from the ship's water pool by the plumbing tick.
- Tanks no longer carry `IsAirtight` (it enrolled them in the gas sim); the plugin strips
  it, `StatGasTemp`, and the `GasContainer` component from pre-0.5.0 tanks in saves.
- Harmony prefix on `NumbElement.SetData` renders `StatLiqH2O` at 1 decimal.
- Confirmed and documented: tank contents persist across install/uninstall (engine
  `ModeSwitch` transfers `bPersists` conditions) — the old known-limit was wrong.

## v0.4.1 — 2026-07-04 (Workshop update ~10:41am)

```
[list]
[*]The shower now requires water: crew won't use (or queue for) a shower that can't supply a full 35 L wash, and fall back to washing at the sink.
[*]Potable water is now priced off the game's own internal water valuation: 1.5x GasPrices H2O = ~8.4 cr/kg by default - above nitrogen/RCS, below oxygen. Configurable via the new "Water Price Multiplier" (replaces the old flat "Water Price" setting).
[/list]
```

- Plumbing tick maintains `IsShowerReady` on the shower (reservoir ≥ 35 L);
  `SeekShower`'s target test switched to the new `TIsShower01Ready`.
- Kiosk price = `GasPrices["H2O"]` (5.6 vanilla, the devs' own unused value) ×
  `Water Price Multiplier` config (default 1.5), tracking any future core rebalance.

## v0.4.0 — 2026-07-04 (initial Workshop release)

First public release: water tanks (Small/Large), shower with hygiene buffs, sink/toilet
plumbing, refuel-kiosk Potable Water, derelict tank salvage, +25% thirst. Core-styled
sprites, deterministic derelict spawning, Workshop packaging.
