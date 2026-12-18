using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using HarmonyLib;
using Ostranauts.Pledges;

namespace ShipsWater
{
    // Where a thirsty crew member looks for a drink first. Chosen live via the "Drink Water Priority"
    // config entry. In every mode the game's own reachability / not-carried logic still applies; these
    // only reorder which reachable source wins.
    public enum DrinkPriority
    {
        // The ship's plumbed water (the Small Water Tank fountain, and the sink when Plumb Sink To
        // Tanks is on) beats pocket rations and stored ship bottles. The default - stops crew wandering to
        // a random locker for a bottle when a fountain is aboard.
        FountainFirst,

        // Water carried in the crew member's own pockets (a flask/ration you keep on them) is drunk
        // before they walk to the fountain; the fountain is the next tier, stored ship containers last.
        // Best when salvaging or mining far from the fountain.
        InventoryFirst,

        // Vanilla drinking - no tap preference at all. They drink whatever reachable water is nearest,
        // including bottles in cargo or lockers (this is the behaviour the fountain preference was built
        // to avoid, offered for players who want it).
        Nearest,
    }

    // Make crew prefer the ship's plumbed water (the sink + the Small Water Tank fountain) over water
    // stored anywhere else - cargo/shelf containers or their own pockets.
    //
    // Autonomous drinking is PledgeDrink.Do -> BasePledgeFindItem.FindItem: inventory-first, then an
    // UNORDERED ship-wide search for any TIsHydratorGood item, descending into every container
    // (bSubObjects), first reachable/not-carried match wins. So a thirsty crew member grabs whatever
    // LiquidWater it reaches first - including bottles in cargo - which defeats the water system. The
    // order is not expressible in data.
    //
    // The plumbing tags the LiquidWater it dispenses into the sink/fountain with IsShipsTapWater
    // (Plumbing.StockDispenser). A prefix on FindItem intercepts ONLY the drink pledge's primary
    // good-hydrator search and applies the player's chosen DrinkPriority (Plugin.DrinkWaterPriority):
    //   - Nearest       -> defer to vanilla entirely (inventory-first, then nearest reachable water).
    //   - InventoryFirst -> if the crew member carries good-hydrator water, defer to vanilla (which
    //                       returns that pocket item first); otherwise fall through to the tap preference.
    //   - FountainFirst -> always try the tap preference first.
    // Scoped to characters aboard the PLAYER's ship: that is the only place tagged water is stocked as
    // a preference, and the tap search is not free (see Applies).
    //
    // The tap preference asks FindItem for a reachable IsShipsTapWater item held by an installed
    // dispenser; if one exists it returns that (crew drink the tap), otherwise it defers to the vanilla
    // search so no one dehydrates when the taps are dry or unreachable. Reusing FindItem keeps the game's
    // exact reachability / not-carried / inventory-first logic; the recursive lookup carries a different
    // condtrig name, so the same prefix passes it straight through (no loop). Every other
    // BasePledgeFindItem pledge (eat, ...) is untouched. Any failure falls through to vanilla drinking.
    // FountainFirst: tap > pocket > stored bottles. InventoryFirst: pocket > tap > stored.
    //
    // Separately, and in every mode, the drink pledge's emergency search (TIsHydrator) is skipped aboard
    // the player's ships, because all it can find is liquor the crew then fail to drink (SkipsEmergency).
    //
    // Two game builds, two shapes of FindItem, so the patch is applied by Install rather than by a
    // [HarmonyPatch] attribute:
    //   - up to 1.0.1.5: CondOwner FindItem(CondOwner, CondTrigger), synchronous -> DrinkPatchLegacy.
    //   - from 1.0.1.6:  IEnumerator FindItem(CondOwner, CondTrigger, IteratorResult<CondOwner>), a
    //                    time-sliced coroutine over async pathfinding (Pledge2) -> DrinkPatchCoroutine.
    // An attribute naming one signature fails PatchAll outright on the other build (1.0.1.6 did exactly
    // that to v0.16.2). The decision itself, the stale-tag check and the debug log are shared below.
    internal static class DrinkPatch
    {
        internal const string GoodHydrator = "TIsHydratorGood"; // PledgeDrink's primary "Drinks" search
        internal const string EmergencyHydrator = "TIsHydrator"; // PledgeDrink's fallback "DrinksEmerg" search
        internal const string TapWater = "TIsShipsTapWater";
        internal const string TapWaterCond = "IsShipsTapWater"; // the cond the plumbing tags dispensed water with

        // Per-crew last-logged decision signature, so Drink AI Debug logs only when a crew member's drink
        // decision actually changes - not on every throttled re-evaluation of the pledge.
        private static readonly Dictionary<string, string> _lastDrink = new Dictionary<string, string>();

        // Pick the patch for whichever FindItem this game build has. Nothing matching leaves vanilla
        // drinking in place and says so, instead of failing the whole plugin.
        internal static void Install(Harmony harmony)
        {
            foreach (MethodInfo m in typeof(BasePledgeFindItem).GetMethods(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (m.Name != "FindItem")
                {
                    continue;
                }
                ParameterInfo[] p = m.GetParameters();
                if (p.Length < 2 || p[0].ParameterType != typeof(CondOwner) || p[1].ParameterType != typeof(CondTrigger))
                {
                    continue;
                }
                if (p.Length == 2 && m.ReturnType == typeof(CondOwner))
                {
                    DrinkPatchLegacy.Apply(harmony, m);
                    Plugin.Log.LogInfo("Drink priority: patched the synchronous FindItem (game 1.0.1.5 and earlier).");
                    return;
                }
                // Matched by name so this method never references IteratorResult<> itself: on a build
                // without that type, JIT-compiling Install would otherwise throw before the legacy branch.
                if (p.Length == 3 && p[2].ParameterType.IsGenericType
                    && p[2].ParameterType.GetGenericTypeDefinition().Name == "IteratorResult`1")
                {
                    InstallCoroutine(harmony, m);
                    Plugin.Log.LogInfo("Drink priority: patched the coroutine FindItem (game 1.0.1.6 and later).");
                    return;
                }
            }
            Plugin.Log.LogWarning("Drink priority: BasePledgeFindItem.FindItem has a signature this version does not "
                + "recognise. Crew drink the vanilla way (nearest water) until the mod is updated.");
        }

        // Separate, non-inlined method so DrinkPatchCoroutine (and the 1.0.1.6-only types it uses) is
        // only loaded on a build that has them.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void InstallCoroutine(Harmony harmony, MethodInfo findItem)
        {
            DrinkPatchCoroutine.Apply(harmony, findItem);
        }

        // Only the drink pledge's PRIMARY good-hydrator search, and only for crew aboard the player's
        // ship. The emergency search (TIsHydrator, see SkipsEmergency), the recursive tap lookup, and
        // every non-drink pledge all carry a different type/condtrig and fall straight through.
        //
        // Player ship only: PledgeDrink runs for every character in the simulation, and the tap
        // preference costs a second FindItem - a bSubObjects:true walk of every container plus a
        // pathfinding check per candidate. Only the player's ship is ever stocked with tagged water
        // (Plumbing stocks station modules for free but that is mains service, not a preference anyone
        // needs), so for every station NPC that second search can only ever come back empty, after paying
        // for the whole station's containers. This mod already has history here: v0.12.1 removed ~298ms/
        // tick of exactly this bSubObjects:true walking. Crew on shore leave inside a station therefore
        // drink whatever is nearest, which is the behaviour you want off-ship anyway.
        internal static bool Applies(BasePledgeFindItem pledge, CondOwner coUs, CondTrigger ctItemType)
        {
            if (!ModData.Loaded || coUs == null || ctItemType == null || !(pledge is PledgeDrink) || ctItemType.strName != GoodHydrator)
            {
                return false;
            }
            return OnPlayerShip(coUs);
        }

        // Should the drink pledge's emergency search be skipped (FindItem returns no item)?
        //
        // When the TIsHydratorGood search finds nothing, PledgeDrink.Do searches again with TIsHydrator
        // and queues SeekDrink on whatever that finds. The second search covers the same ships with the
        // same reachability test, and TIsHydrator only drops TIsHydratorGood's IsLiquor/IsBlood forbids,
        // so all it can add is liquor (vanilla Rice Wine and Vodka carry IsHydrator). SeekDrink cannot
        // drink it: QueueInteraction runs no trigger test, so the crew member walks to the bottle, and
        // Interact() then picks SeekDrink's reply, where only SeekDrinkAllowWater (TIsWater) and
        // SeekDrinkAllowCoffee (TIsCaffeine) accept, so liquor gets SeekDrinkDeny. The bottle stays,
        // thirst is unchanged, and IsSeekDrinkCooldown (0.017 h) repeats the walk about once a game
        // minute. With a helmet on, SeekDrinkAirtight replies first and its list includes
        // SeekDrinkAllowLiquor, so the drink goes through for 0.07 hydration (water gives 5) plus
        // StatDrunk and alcohol poisoning. Same logic on 1.0.1.5, 1.0.1.6 and 1.0.1.7 (decompiled).
        //
        // Vanilla crew rarely get here because bottled water is usually aboard. With this mod a dry
        // fountain is a normal state and the "bar" sinks on pleasure yachts come full of wine and vodka, so it
        // became a common sight. Returning no item leaves the crew member thirsty and idle, so the
        // player sees thirst rising instead of crew pacing to a locker.
        //
        // Every drink priority mode, aboard any of the player's ships (PlayerShips: the loaded ships
        // the player owns), wherever the captain is. Ownership rather than Applies' "the ship the
        // captain is standing on": crew left aboard while the captain is at a station still need it,
        // and station NPCs keep vanilla drinking as the Workshop page says.
        internal static bool SkipsEmergency(BasePledgeFindItem pledge, CondOwner coUs, CondTrigger ctItemType)
        {
            if (!ModData.Loaded || coUs == null || ctItemType == null || !(pledge is PledgeDrink) || ctItemType.strName != EmergencyHydrator)
            {
                return false;
            }
            return PlayerShips.Contains(coUs.ship);
        }

        private static bool OnPlayerShip(CondOwner coUs)
        {
            Ship playerShip = CrewSim.coPlayer != null ? CrewSim.coPlayer.ship : null;
            return playerShip != null && coUs.ship == playerShip;
        }

        // One drink decision in progress. Begin decides, before any search, whether the tap is worth
        // probing; ResolveTap records what the probe found.
        internal sealed class Decision
        {
            public DrinkPriority Mode;
            public bool Debug;
            public List<CondOwner> Pocket;
            public bool CarriesPocket;
            public bool ProbeTap;
            public bool PreferTap;
            public CondOwner TapWater;
            public string Reason;
        }

        internal static Decision Begin(CondOwner coUs, CondTrigger ctItemType)
        {
            Decision d = new Decision
            {
                Mode = Plugin.DrinkWaterPriority != null ? Plugin.DrinkWaterPriority.Value : DrinkPriority.FountainFirst,
                Debug = Plugin.DrinkDebug != null && Plugin.DrinkDebug.Value,
            };

            // Pocket water = the crew member's own carried drinkable water, exactly vanilla's
            // inventory-first tier (coUs.GetCOs on the same condtrig). Needed by InventoryFirst to
            // decide, and by the debug log to report; only computed when one of those wants it.
            d.Pocket = (d.Mode == DrinkPriority.InventoryFirst || d.Debug) ? coUs.GetCOs(false, ctItemType) : null;
            d.CarriesPocket = d.Pocket != null && d.Pocket.Count > 0;

            if (d.Mode == DrinkPriority.Nearest)
            {
                // Vanilla drinking: no tap preference, first reachable match wins (inventory first).
                d.Reason = "Nearest: no tap preference, vanilla first-reachable-match";
            }
            else if (d.Mode == DrinkPriority.InventoryFirst && d.CarriesPocket)
            {
                // Let vanilla pick the carried water: its inventory tier returns that pocket item
                // before any ship-wide search, so a flask/ration on the crew member wins.
                d.Reason = "InventoryFirst: crew carries drinkable water, vanilla drinks the pocket item";
            }
            else
            {
                d.ProbeTap = true;
            }
            return d;
        }

        // tapFound is FindItem's answer for the tap condtrig (null when tapTrigMissing).
        internal static void ResolveTap(Decision d, bool tapTrigMissing, CondOwner tapFound)
        {
            if (tapTrigMissing)
            {
                d.Reason = "tap condtrig " + TapWater + " missing; vanilla search";
                return;
            }
            // Tagged, but no longer in a dispenser - see IsHeldByInstalledTap. Not a tap.
            d.TapWater = tapFound != null && IsHeldByInstalledTap(tapFound) ? tapFound : null;
            if (d.TapWater != null)
            {
                d.PreferTap = true;
                d.Reason = d.Mode == DrinkPriority.InventoryFirst
                    ? "InventoryFirst: no pocket water, reachable ship tap used"
                    : "FountainFirst: reachable ship tap used";
            }
            else
            {
                d.Reason = "no reachable ship tap water in a dispenser (no fountain, empty, or unreachable); vanilla search";
            }
        }

        // Is this tagged water still sitting in a dispenser, i.e. actually a tap right now?
        //
        // IsShipsTapWater is applied once, when Plumbing.StockDispenser mints a serving, and nothing
        // ever removes it. The tag therefore travels with the water: ACTDispenseLiquid MOVES the
        // existing CondOwner (its loot CTACTDispenseLiquidUs only applies mood conds, so the transfer
        // is engine-side), and the cond is written to the save regardless of bPersists (the save writer
        // serialises every entry of mapConds; bPersists only gates ModeSwitch transfer and zero
        // tracking). So a player who fills a flask at the fountain and stows it in a locker has created
        // a permanent ship-wide "tap" that FountainFirst would then send crew across the ship to reach -
        // exactly the wandering-off-to-a-locker behaviour the preference exists to prevent.
        //
        // Rather than chase every path water can leave a dispenser by, treat the tag as advisory and
        // confirm the holder at decision time. A serving in the crew member's own pockets fails this
        // and defers to vanilla, whose inventory-first tier returns that same item anyway, so nothing
        // regresses. Conds match what Plumbing actually stocks: the Small/Medium tank fountains
        // (TIsWaterTankSmall/MediumInstalled) and the sink (TIsSink01Installed = IsSink + IsInstalled).
        internal static bool IsHeldByInstalledTap(CondOwner water)
        {
            CondOwner holder = Parent(water);
            if (holder == null || !holder.HasCond("IsInstalled"))
            {
                return false;
            }
            return holder.HasCond("IsWaterTankSmall")
                || holder.HasCond("IsWaterTankMedium")
                || holder.HasCond("IsSink");
        }

        // Explain one drink decision. Only called when Drink AI Debug is on. chosen is the item the crew
        // member actually ends up drinking (null = falls through to the emergency hydrator); census is
        // the tap census when the decision consulted the tap. De-duped per crew member so a steady state
        // logs once and each genuinely changed decision logs again.
        internal static void LogDecision(Decision d, CondOwner coUs, CondOwner chosen, string census)
        {
            try
            {
                int pocketCount = d.Pocket != null ? d.Pocket.Count : 0;
                // We only probe the tap when the decision path needs it; in the Nearest and
                // InventoryFirst-with-pocket short-circuits it was never looked at, so say so rather than
                // report a misleading "none".
                string tapState = !d.ProbeTap ? "not-checked" : (d.TapWater != null ? "reachable" : "none");

                string source = Source(coUs, chosen, d.Pocket);
                string id = !string.IsNullOrEmpty(coUs.strID) ? coUs.strID : Name(coUs);
                string sig = d.Mode + "|" + d.Reason + "|" + source + "|pocket=" + pocketCount + "|tap=" + tapState + "|" + census;
                if (_lastDrink.TryGetValue(id, out string prev) && prev == sig)
                {
                    return; // decision unchanged since last evaluation; don't spam the log
                }
                _lastDrink[id] = sig;

                Plugin.Log.LogInfo("Drink[" + Name(coUs) + "]: mode=" + d.Mode
                    + " | pocket=" + pocketCount + " tap=" + tapState
                    + (census != null ? " (" + census + ")" : "")
                    + " | " + (d.PreferTap ? "CHOSE ship tap" : "DEFER to vanilla")
                    + " -> drinks " + source
                    + " | " + d.Reason);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Drink AI Debug logging failed: " + e);
            }
        }

        // The ship's tap water for the debug census, gathered the way FindItem scans (GetCOs descending
        // into containers, not docked, not locked). Returns null with a one-word census in 'early' when
        // there is nothing to look at.
        internal static List<CondOwner> CensusItems(CondOwner coUs, out string early)
        {
            early = null;
            if (coUs.ship == null)
            {
                early = "no-ship";
                return null;
            }
            CondTrigger tap = ModData.Trigger(TapWater);
            if (tap == null)
            {
                early = "no-tap-condtrig";
                return null;
            }
            List<CondOwner> items = coUs.ship.GetCOs(tap, true, false, false);
            if (items == null || items.Count == 0)
            {
                early = "shipTapped=0";
                return null;
            }
            return items;
        }

        // Census line for the debug log: how many IsShipsTapWater items exist, how many pass the
        // build's not-carried filter, how many are reachable by this crew member (the same private
        // IsReachable FindItem applies; computed by the caller since it is synchronous on 1.0.1.5 and a
        // coroutine on 1.0.1.6), plus where the first few live. 'shipTapped=0' means no fountain/sink is
        // stocking tagged water at all (a plumbing/tag fault), while shipTapped>0 with reachable=0 means
        // the water exists but no one can path to it (a reachability/use-point fault).
        internal static string FormatCensus(CondOwner coUs, List<CondOwner> items, bool[] notCarried, bool[] reachable)
        {
            int nc = 0, reach = 0, inTap = 0, shown = 0;
            StringBuilder where = new StringBuilder();
            for (int i = 0; i < items.Count; i++)
            {
                CondOwner it = items[i];
                bool isTap = IsHeldByInstalledTap(it);
                if (notCarried[i]) nc++;
                if (reachable[i]) reach++;
                if (isTap) inTap++;
                if (shown < 3)
                {
                    if (shown > 0) where.Append(", ");
                    CondOwner holder = Parent(it);
                    where.Append(holder != null ? Name(holder) : "ground")
                         .Append(notCarried[i] ? "" : ":carried")
                         .Append(reachable[i] ? ":reach" : ":noReach")
                         .Append(isTap ? "" : ":stale");
                    shown++;
                }
            }
            // inDispenser separates "the fountain is dry/unreachable" from "the only tagged water
            // left the fountain long ago and is now a stale tag on a bottle somewhere".
            return "shipTapped=" + items.Count + " inDispenser=" + inTap + " notCarried=" + nc + " reachable=" + reach
                + " [" + where + "] " + UsePointGeometry(coUs, items[0]);
        }

        // Geometry probe for one tap item: where its 'use' point (the tile the range-0 SeekDrink must
        // stand on) resolves, and whether that tile is a wall / impassable / off-grid. A contained item
        // delegates GetPos('use') to its holder (the fountain/sink), so this reports the holder's use
        // tile. wall=1 or passable=0 explains a fountain that is manually visible yet unreachable: its
        // single use tile is not standable.
        private static string UsePointGeometry(CondOwner coUs, CondOwner item)
        {
            try
            {
                if (item == null || coUs.ship == null)
                {
                    return "geo=n/a";
                }
                UnityEngine.Vector2 usePos = item.GetPos("use");
                Tile ut = coUs.ship.GetTileAtWorldCoords1(usePos.x, usePos.y, true);
                string geo = "useTile=(" + usePos.x.ToString("0.0") + "," + usePos.y.ToString("0.0") + ")";
                geo += ut == null
                    ? " offgrid"
                    : " wall=" + (ut.IsWall ? 1 : 0) + " passable=" + (ut.bPassable ? 1 : 0);
                CondOwner holder = Parent(item);
                if (holder != null)
                {
                    UnityEngine.Vector2 hp = holder.GetPos();
                    geo += " holder=(" + hp.x.ToString("0.0") + "," + hp.y.ToString("0.0") + ")";
                }
                return geo;
            }
            catch (Exception e)
            {
                return "geo-error:" + e.Message;
            }
        }

        // Classify the item a crew member will drink from, for the debug log: the ship's tap/fountain, a
        // ration in their own pockets, a stored ship container (named), the bare floor, or nothing (the
        // emergency search that would follow is skipped, see SkipsEmergency, so the crew member stays
        // thirsty).
        private static string Source(CondOwner coUs, CondOwner item, List<CondOwner> pocket)
        {
            if (item == null)
            {
                return "nothing (no reachable drinkable water; " + EmergencyHydrator + " search skipped)";
            }
            string what = Name(item);
            // Held-by-dispenser, not merely tagged: a stashed serving keeps IsShipsTapWater for life
            // (see IsHeldByInstalledTap), and labelling that "TAP" would send a future debugging
            // session looking for a fountain fault that isn't there.
            if (item.HasCond(TapWaterCond) && IsHeldByInstalledTap(item))
            {
                return "TAP:" + what;
            }
            CondOwner holder = Parent(item);
            if ((pocket != null && pocket.Contains(item)) || holder == coUs)
            {
                return "POCKET:" + what;
            }
            if (holder != null)
            {
                return "STORED:" + what + " in " + Name(holder);
            }
            return "GROUND:" + what;
        }

        private static string Name(CondOwner co)
        {
            if (co == null)
            {
                return "?";
            }
            return !string.IsNullOrEmpty(co.strNameFriendly) ? co.strNameFriendly : co.strName;
        }

        // CondOwner.objCOParent is a public field on 1.0.1.5 and 1.0.1.6, and a property over a private
        // _objCOParent on 1.0.1.10. Naming it in source compiles to whichever shape the build machine has
        // (ldfld for the field, a call to get_objCOParent for the property), and on the other shape the
        // calling method throws MissingFieldException or MissingMethodException when it is JIT-compiled.
        // FallbackToVanilla and the legacy prefix catch it, so crew still drink, but the tap preference
        // fails and logs a stack trace on every drink search. Every read here goes through a delegate
        // resolved once against the running game instead. Plain reflection rather than AccessTools for
        // the lookup, because AccessTools logs a warning for the shape that is absent.
        private static readonly Func<CondOwner, CondOwner> _parent = ResolveParent();

        private static Func<CondOwner, CondOwner> ResolveParent()
        {
            const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            try
            {
                MethodInfo getter = typeof(CondOwner).GetProperty("objCOParent", Flags)?.GetGetMethod(true);
                if (getter != null)
                {
                    return (Func<CondOwner, CondOwner>)Delegate.CreateDelegate(typeof(Func<CondOwner, CondOwner>), getter);
                }
                FieldInfo field = typeof(CondOwner).GetField("objCOParent", Flags);
                if (field != null)
                {
                    AccessTools.FieldRef<CondOwner, CondOwner> read = AccessTools.FieldRefAccess<CondOwner, CondOwner>(field);
                    return co => read(co);
                }
                Plugin.Log.LogError("Drink priority: CondOwner.objCOParent was not found as a field or a property, so "
                    + "fountain and sink water can't be told from stored bottles. Crew drink the vanilla way.");
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Drink priority: could not read CondOwner.objCOParent, so crew drink the vanilla way: " + e);
            }
            return null;
        }

        // The CondOwner holding co (container, dispenser, or the crew member carrying it), or null.
        internal static CondOwner Parent(CondOwner co)
        {
            return co != null && _parent != null ? _parent(co) : null;
        }
    }
}
