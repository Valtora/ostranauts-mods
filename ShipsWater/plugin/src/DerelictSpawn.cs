using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ShipsWater
{
    // Salvage: some generated derelicts arrive with water gear already installed, so players can
    // scavenge instead of only buying. This emulates the Auto Airlock mod's approach - a postfix
    // on Ship.InitShip that installs items via DataHandler.GetCondOwner + Ship.AddCO (the same
    // engine calls the base game uses; there is no data-only way to place installed items on
    // procedural wrecks).
    //
    // InitShip runs on every load-state change: every save load and every shallow->full load, and a
    // Harmony postfix fires even when the original early-returns. So the salvage rolls are tied to the
    // ship's own first-load flag, Ship.bPrefill. The game sets it when it mints a ship from a template,
    // saves it with the ship, and clears it in the InitShip call that runs the derelict's one-time
    // BreakIn damage on its first Edit/Full load. That same call builds the rooms (CreateRooms runs for
    // any load above Shallow), so spawning only in the call that clears the flag gives each ship one
    // roll per item, ever.
    //
    // Up to v0.16.9 the only guard was "does the ship still have one". A player defeats that by taking
    // the item home: the next full load re-rolled the same seed and rebuilt it in the same spot, with
    // the same wear and fill, on every return trip.
    //
    // Each outcome (spawn or not, size, fill, condition, placement) is still derived from the ship's
    // registration ID, so reloading a save from before the first visit resolves the wreck the same way
    // rather than offering a re-roll.
    //
    // Four independent rolls, each off a differently-salted hash of the reg ID:
    //   - a Water Tank (Small/Medium/Large, part-filled)  ~30% (existing behaviour, unsalted)
    //   - a Waste Water Tank (Small/Medium/Large, empty)  ~15%
    //   - a Water Recycler (sometimes broken, usually with a used filter loaded)  ~10%
    //   - 1 to 3 spare Water Filters lying loose  ~35%
    // Everything salvaged except the filter loaded in a recycler is also worn (a random StatDamage
    // short of destruction) so nothing spawns in pristine condition.
    [HarmonyPatch(typeof(Ship), "InitShip")]
    internal static class Patch_Ship_InitShip
    {
        private const string LiqStat = "StatLiqH2O";
        private const string FilterLifeStat = "StatWaterFilterLife";
        private const float MaxFillFraction = 0.5f; // water-tank salvage fill: 0-50% of capacity
        private const float MaxWearFraction = 0.8f; // worn up to 80% toward StatDamageMax, still functional

        // Verbose-log dedup. The first-load gate already limits each ship to one evaluation, so this is
        // a backstop that keeps LogOutput readable if that ever changes.
        private static readonly HashSet<string> _logged = new HashSet<string>();

        // Ship.bPrefill is private, and is read through a reflected accessor rather than Harmony's
        // ___bPrefill injection. Injection is resolved when the patch is applied, so a game update that
        // renamed the field would fail this patch class (Plugin.ApplyPatches applies each class on its
        // own, so the rest of the mod would still load). The accessor reaches the same outcome, salvage
        // off, with a log line that names the cause, and never falls back to the old "does it still
        // have one" guard.
        private static readonly AccessTools.FieldRef<Ship, bool> _prefill = ResolvePrefill();

        private static AccessTools.FieldRef<Ship, bool> ResolvePrefill()
        {
            try
            {
                return AccessTools.FieldRefAccess<Ship, bool>("bPrefill");
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogError("Derelict salvage is off: Ship.bPrefill was not found, so a derelict's "
                    + "first visit cannot be told apart from a return visit. " + e.Message);
                return null;
            }
        }

        // An exception here would escape into the game's InitShip, so this cannot be allowed to throw.
        private static void Prefix(Ship __instance, out bool __state)
        {
            try
            {
                __state = _prefill != null && __instance != null && _prefill(__instance);
            }
            catch
            {
                __state = false;
            }
        }

        private static void Postfix(Ship __instance, bool __state)
        {
            // Only the call that consumed the first-load flag may spawn: set going in, cleared coming out.
            // A revisit has it clear going in; a shallow load or an early return leaves it set.
            if (!__state || _prefill(__instance))
            {
                return;
            }
            if (!ModData.Loaded)
            {
                return;
            }
            try
            {
                // CreateRooms runs in the same call that clears bPrefill, so a ship with no rooms here
                // has no floor to place anything on, and it never rolls again.
                if (__instance == null || __instance.aRooms == null || __instance.aRooms.Count == 0)
                {
                    return;
                }
                if (!__instance.IsDerelict() || IsPlayerShipSafe(__instance))
                {
                    return;
                }
                string regID = __instance.strRegID;
                if (string.IsNullOrEmpty(regID))
                {
                    return;
                }

                TrySpawnWaterTank(__instance, regID);
                TrySpawnWasteTank(__instance, regID);
                TrySpawnRecycler(__instance, regID);
                TrySpawnSpareFilters(__instance, regID);
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogError("Derelict salvage spawn failed: " + e);
            }
        }

        // A part-filled potable-water tank (Small, sometimes a bulk Medium or Large). Unsalted hash
        // keeps the spawn/no-spawn roll identical to the pre-recycler behaviour.
        private static void TrySpawnWaterTank(Ship ship, string regID)
        {
            float chance = Plugin.DerelictTankChance.Value;
            uint hash = Fnv1a(regID);
            double roll = hash / (double)uint.MaxValue;
            if (roll >= chance)
            {
                Verbose(regID, $"Salvage check: {regID} rolled {roll:F3} vs chance {chance:F2} - no water tank.");
                return;
            }
            // The rolls run once per ship, so these presence checks only catch a template that already
            // carries the item.
            if (ShipHasCond(ship, "IsVesselWater"))
            {
                Verbose(regID, $"Salvage check: {regID} already has a water tank.");
                return;
            }

            var rng = new System.Random(unchecked((int)hash));
            bool wantBulk = rng.NextDouble() < Plugin.DerelictLargeTankChance.Value;

            int size;
            Tile spot = FindBulkSpot(ship, rng, wantBulk, out size);
            if (spot == null || spot.tf == null)
            {
                Verbose(regID, $"Salvage check: {regID} won the water-tank roll but has no free floor tile.");
                return;
            }
            string itemName = size == 3 ? "ItmWaterTankLarge"
                : (size == 2 ? "ItmWaterTankMedium" : "ItmWaterTankSmall");

            CondOwner tank = Spawn(ship, itemName, spot, size, rng);
            if (tank == null)
            {
                return;
            }
            // Fill against the CONFIGURED capacity, the soft cap every fill path honours. The raw
            // StatVolume*1000 this used to read happens to equal the pre-v0.16.0 defaults for all three
            // sizes (0.2/0.6/1.0 -> 200/600/1000), but it diverges the moment a player retunes. New
            // tanks carry no starting water since the balance pass, so this roll is all a salvaged tank
            // holds.
            float capacity = Balance.TankCapacity(tank);
            double targetLitres = System.Math.Round(rng.NextDouble() * MaxFillFraction * capacity);
            tank.AddCondAmount(LiqStat, targetLitres - tank.GetCondAmount(LiqStat));
            Plugin.Log.LogInfo($"Salvage: installed {itemName} on derelict {regID} with {targetLitres:F0} L.");
        }

        // An empty Waste Water Tank (Small 1x1, sometimes a bulk 2x2 or 3x3). Independent of the
        // potable-tank roll. Mirrors TrySpawnWaterTank's size sub-roll (reuses DerelictLargeTankChance).
        private static void TrySpawnWasteTank(Ship ship, string regID)
        {
            uint hash = Fnv1a(regID + "|waste");
            double roll = hash / (double)uint.MaxValue;
            if (roll >= Plugin.DerelictWasteTankChance.Value)
            {
                Verbose(regID + "|waste", $"Salvage check: {regID} rolled {roll:F3} - no waste tank.");
                return;
            }
            if (ShipHasCond(ship, "IsVesselWasteWater"))
            {
                return;
            }
            var rng = new System.Random(unchecked((int)hash));
            bool wantBulk = rng.NextDouble() < Plugin.DerelictLargeTankChance.Value;

            int size;
            Tile spot = FindBulkSpot(ship, rng, wantBulk, out size);
            if (spot == null || spot.tf == null)
            {
                return;
            }
            string itemName = size == 3 ? "ItmWaterTankWaste"
                : (size == 2 ? "ItmWaterTankWasteMedium" : "ItmWaterTankWasteSmall");
            CondOwner tank = Spawn(ship, itemName, spot, size, rng);
            if (tank != null)
            {
                string label = size == 3 ? "Waste Water Tank"
                    : (size == 2 ? "Medium Waste Water Tank" : "Small Waste Water Tank");
                Plugin.Log.LogInfo($"Salvage: installed {label} on derelict {regID}.");
            }
        }

        // Where a salvaged tank goes, and therefore which size it is. A wreck that wins the bulk-size
        // sub-roll takes the 3x3 where a 3x3 bay is free, the 2x2 where only a 2x2 is, and drops to the
        // 1x1 otherwise - so "wanted bulk, no room" degrades one step at a time instead of straight to
        // the smallest. A wreck that loses the sub-roll gets the 1x1 as before.
        private static Tile FindBulkSpot(Ship ship, System.Random rng, bool wantBulk, out int size)
        {
            if (wantBulk)
            {
                foreach (int edge in new[] { 3, 2 })
                {
                    Tile bulk = FindSpot(ship, rng, edge);
                    if (bulk != null)
                    {
                        size = edge;
                        return bulk;
                    }
                }
            }
            size = 1;
            return FindSpot(ship, rng, 1);
        }

        // A Water Recycler (2x2). May spawn damaged (repair before use), and a working one may come
        // with a partly-spent filter already loaded - a leg-up, never a full free filter.
        private static void TrySpawnRecycler(Ship ship, string regID)
        {
            uint hash = Fnv1a(regID + "|recycler");
            double roll = hash / (double)uint.MaxValue;
            if (roll >= Plugin.DerelictRecyclerChance.Value)
            {
                Verbose(regID + "|recycler", $"Salvage check: {regID} rolled {roll:F3} - no recycler.");
                return;
            }
            if (ShipHasCond(ship, "IsWaterRecycler"))
            {
                return;
            }
            var rng = new System.Random(unchecked((int)hash));
            Tile spot = FindSpot(ship, rng, 2);
            if (spot == null || spot.tf == null)
            {
                return;
            }

            bool broken = rng.NextDouble() < Plugin.DerelictRecyclerBrokenChance.Value;
            string itemName = broken ? "ItmWaterRecyclerDmg" : "ItmWaterRecycler";
            CondOwner recycler = Spawn(ship, itemName, spot, 2, rng);
            if (recycler == null)
            {
                return;
            }

            if (!broken && rng.NextDouble() < Plugin.DerelictRecyclerFilterChance.Value)
            {
                CondOwner filter = DataHandler.GetCondOwner("ItmWaterFilterWater", null, null, false, null, null, null, null);
                if (filter != null)
                {
                    // 25% to 100% of a new filter's life (WaterMath.RecyclerFilterShare), on the stat's
                    // own scale, so it never holds more than a new filter whatever Filter Life is set to.
                    // One NextDouble, as before, so the rolls after it are unchanged.
                    float life = Balance.FilterStatAtFullLife * WaterMath.RecyclerFilterShare(rng.NextDouble());
                    filter.AddCondAmount(FilterLifeStat, life - (float)filter.GetCondAmount(FilterLifeStat));
                    recycler.AddCO(filter, false, true, true); // into the recycler's 1x1 filter slot
                }
            }
            Plugin.Log.LogInfo($"Salvage: installed {itemName} on derelict {regID}{(broken ? " (damaged)" : "")}.");
        }

        // 1 to 3 spare Water Filters lying loose aboard, each with 40% to 100% of a new filter's life
        // (WaterMath.SpareFilterCount, SpareFilterShare), so a crew can keep a recycler going on
        // salvage alone. Its own salted hash, so adding it changed no other roll on any wreck, and it
        // sits behind the same first-visit gate, so each derelict rolls once.
        //
        // Each filter goes on its own free, sealed floor tile in a non-void room, found by the same
        // FindSpot as the tanks (a 1x1 prefers a wall and avoids doorways), and is placed the way the
        // game places loose loot (Ship.SpawnRandom, TileUtils.DropCOsNearby): moved onto the tile, then
        // Ship.AddCO with tiles, which marks the tile IsItemTile (TILItemAdds) so the next filter
        // takes another one.
        // The tile is found before the filter is created, so a wreck with no free floor creates
        // nothing; a filter that was created but could not be placed is destroyed, never left
        // registered in mapCOs with no home. A container was the other option, but a derelict's
        // lockers, fridges and toilets each accept different things, and the floor needs no such test.
        private static void TrySpawnSpareFilters(Ship ship, string regID)
        {
            uint hash = Fnv1a(regID + "|filters");
            double roll = hash / (double)uint.MaxValue;
            float chance = Plugin.DerelictSpareFilterChance.Value;
            if (roll >= chance)
            {
                Verbose(regID + "|filters", $"Salvage check: {regID} rolled {roll:F3} vs chance {chance:F2} - no spare filters.");
                return;
            }
            var rng = new System.Random(unchecked((int)hash));
            int wanted = WaterMath.SpareFilterCount(rng.NextDouble());
            int placed = 0;
            for (int i = 0; i < wanted; i++)
            {
                float share = WaterMath.SpareFilterShare(rng.NextDouble());
                if (PlaceSpareFilter(ship, regID, rng, share))
                {
                    placed++;
                }
            }
            if (placed > 0)
            {
                Plugin.Log.LogInfo($"Salvage: left {placed} spare Water Filter(s) on derelict {regID}.");
            }
            if (placed < wanted)
            {
                Verbose(regID + "|filters-short", $"Salvage check: {regID} won {wanted} spare filter(s) but placed {placed}; "
                    + "the rest found no free floor tile and were not created.");
            }
        }

        private static bool PlaceSpareFilter(Ship ship, string regID, System.Random rng, float share)
        {
            Tile spot = FindSpot(ship, rng, 1);
            if (spot == null || spot.tf == null)
            {
                return false;
            }
            CondOwner filter = DataHandler.GetCondOwner("ItmWaterFilterWater", null, null, false, null, null, null, null);
            if (filter == null)
            {
                Plugin.Log.LogError("Salvage: could not create ItmWaterFilterWater.");
                return false;
            }
            try
            {
                float life = Balance.FilterStatAtFullLife * share;
                filter.AddCondAmount(FilterLifeStat, life - (float)filter.GetCondAmount(FilterLifeStat));
                // The drop idiom TileUtils.DropCOsNearby uses for a loose item: reset its transform at
                // the tile (which also sets the item's own z), add it with tiles, reset again.
                float x = spot.tf.position.x;
                float y = spot.tf.position.y;
                Item item = filter.Item;
                if (item != null)
                {
                    item.ResetTransforms(x, y);
                }
                else if (filter.tf != null)
                {
                    filter.tf.position = new Vector3(x, y, filter.tf.position.z);
                }
                ship.AddCO(filter, true);
                if (item != null)
                {
                    item.ResetTransforms(x, y);
                }
            }
            catch (System.Exception e)
            {
                // Not on the ship, so nothing else will ever clean it up.
                filter.Destroy();
                Verbose(regID + "|filters-fault", $"Salvage check: {regID} could not place a spare filter, dropped it: {e.Message}");
                return false;
            }
            // No ApplyWear: a filter's condition is its remaining life (set above), and physical damage
            // could stop it fitting the recycler's filter slot, which would defeat a scavenged spare.
            return true;
        }

        // Create an item, anchor it at the footprint centre, add it to the ship, and wear it in.
        private static CondOwner Spawn(Ship ship, string itemName, Tile anchor, int size, System.Random rng)
        {
            CondOwner co = DataHandler.GetCondOwner(itemName, null, null, false, null, null, null, null);
            if (co == null)
            {
                Plugin.Log.LogError($"Salvage: could not create {itemName}.");
                return null;
            }
            if (co.tf != null && anchor != null && anchor.tf != null)
            {
                FootprintBounds(size, out int lo, out int hi);
                float off = (lo + hi) / 2f; // 0 for odd footprints, -0.5 for the recycler's 2x2
                co.tf.position = new Vector3(anchor.tf.position.x + off, anchor.tf.position.y + off, co.tf.position.z);
            }
            ship.AddCO(co, true);
            ApplyWear(co, rng);
            return co;
        }

        // Salvage isn't pristine: wear it a random 0-80% of the way to destruction. That only tints
        // it (strDmgColor) and lowers salvage value - never enough to trip the Destructable ACT.
        private static void ApplyWear(CondOwner co, System.Random rng)
        {
            if (co == null)
            {
                return;
            }
            float max = (float)co.GetCondAmount("StatDamageMax");
            if (max <= 0f)
            {
                return;
            }
            float dmg = (float)(rng.NextDouble() * MaxWearFraction * max);
            if (dmg > 0f)
            {
                co.AddCondAmount("StatDamage", dmg);
            }
        }

        // Log each evaluation once per game session (see _logged).
        private static void Verbose(string key, string message)
        {
            if (Plugin.VerboseLogging.Value && _logged.Add(key))
            {
                Plugin.Log.LogInfo(message);
            }
        }

        private static uint Fnv1a(string s)
        {
            uint h = 2166136261u;
            for (int i = 0; i < s.Length; i++)
            {
                h ^= s[i];
                h *= 16777619u;
            }
            return h;
        }

        // Never call Ship.IsPlayerShip() from here. It is "this == CrewSim.GetSelectedCrew().ship"
        // with no null guard, and GetSelectedCrew() returns null until a player crew exists - so on
        // the early InitShip passes (world-gen, save load) it throws an NRE that aborts the whole
        // salvage attempt for that pass. Mirror the game's own null-safe idiom (CrewSim
        // .shipCurrentLoaded): no selected crew yet simply means this wreck is not the player's ship.
        private static bool IsPlayerShipSafe(Ship ship)
        {
            CondOwner selected = CrewSim.GetSelectedCrew();
            return selected != null && selected.ship == ship;
        }

        private static bool ShipHasCond(Ship ship, string cond)
        {
            foreach (Room room in ship.aRooms)
            {
                if (room == null || room.aCos == null)
                {
                    continue;
                }
                foreach (CondOwner co in room.aCos)
                {
                    if (co != null && co.HasCond(cond))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        // Pick where the item goes: rooms in seeded-random order, and within a room prefer a spot
        // against a wall that doesn't crowd a doorway, so the placement reads as intentional. size
        // is the square footprint edge (1, 2 or 3); the returned tile is the footprint anchor (its
        // max corner for even sizes), which Spawn offsets to the true centre.
        private static Tile FindSpot(Ship ship, System.Random rng, int size)
        {
            List<Room> rooms = new List<Room>();
            foreach (Room room in ship.aRooms)
            {
                if (room != null && !room.Void && room.aTiles != null && room.aTiles.Count > 0)
                {
                    rooms.Add(room);
                }
            }
            Shuffle(rooms, rng);

            foreach (Room room in rooms)
            {
                List<Tile> preferred = new List<Tile>(); // wall-adjacent, clear of doorways
                List<Tile> fallback = new List<Tile>();  // free, clear of doorways
                List<Tile> lastResort = new List<Tile>(); // free at all
                foreach (Tile tile in room.aTiles)
                {
                    if (!FootprintFits(ship, room, tile, size))
                    {
                        continue;
                    }
                    lastResort.Add(tile);
                    if (NearPortal(ship, tile, size))
                    {
                        continue;
                    }
                    fallback.Add(tile);
                    if (size == 1 && NearWall(ship, tile))
                    {
                        preferred.Add(tile);
                    }
                }
                List<Tile> pick = preferred.Count > 0 ? preferred : (fallback.Count > 0 ? fallback : lastResort);
                if (pick.Count > 0)
                {
                    return pick[rng.Next(pick.Count)];
                }
            }
            return null;
        }

        // Tile offsets of a size x size footprint relative to its anchor tile. Odd sizes are centred
        // on the anchor; even sizes take the anchor as the max (bottom-right) corner.
        private static void FootprintBounds(int size, out int lo, out int hi)
        {
            if (size % 2 == 1)
            {
                lo = -(size / 2);
                hi = size / 2;
            }
            else
            {
                lo = -(size / 2);
                hi = size / 2 - 1;
            }
        }

        // Every tile of the footprint must be sealed floor in the same room, free of walls,
        // doorways and anything already standing there (mirrors the item's TILFloor socket reqs
        // and TILObstruction forbids).
        private static bool FootprintFits(Ship ship, Room room, Tile tile, int size)
        {
            if (tile == null || tile.tf == null)
            {
                return false;
            }
            FootprintBounds(size, out int lo, out int hi);
            for (int dx = lo; dx <= hi; dx++)
            {
                for (int dy = lo; dy <= hi; dy++)
                {
                    Tile t = (dx == 0 && dy == 0)
                        ? tile
                        : ship.GetTileAtWorldCoords1(tile.tf.position.x + dx, tile.tf.position.y + dy, false);
                    if (t == null || t.room != room || !IsFreeFloor(t))
                    {
                        return false;
                    }
                }
            }
            return true;
        }

        private static bool IsFreeFloor(Tile tile)
        {
            if (tile == null || tile.tf == null || tile.coProps == null || tile.IsWall || tile.IsPortal)
            {
                return false;
            }
            CondOwner props = tile.coProps;
            return props.HasCond("IsFloor") && props.HasCond("IsFloorSealed")
                && !props.HasCond("IsObstruction") && !props.HasCond("IsFixture") && !props.HasCond("IsItemTile");
        }

        private static bool NearWall(Ship ship, Tile tile)
        {
            foreach (Tile t in OrthoNeighbors(ship, tile, 1))
            {
                if (t != null && t.IsWall && !t.IsPortal)
                {
                    return true;
                }
            }
            return false;
        }

        private static bool NearPortal(Ship ship, Tile tile, int size)
        {
            // For larger footprints the "neighbors" ring sits one tile beyond the footprint edge.
            int reach = size / 2 + 1;
            foreach (Tile t in OrthoNeighbors(ship, tile, reach))
            {
                if (t != null && t.IsPortal)
                {
                    return true;
                }
            }
            return false;
        }

        private static IEnumerable<Tile> OrthoNeighbors(Ship ship, Tile tile, int reach)
        {
            float x = tile.tf.position.x;
            float y = tile.tf.position.y;
            yield return ship.GetTileAtWorldCoords1(x + reach, y, false);
            yield return ship.GetTileAtWorldCoords1(x - reach, y, false);
            yield return ship.GetTileAtWorldCoords1(x, y + reach, false);
            yield return ship.GetTileAtWorldCoords1(x, y - reach, false);
        }

        private static void Shuffle<T>(List<T> list, System.Random rng)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                T tmp = list[i];
                list[i] = list[j];
                list[j] = tmp;
            }
        }
    }
}
