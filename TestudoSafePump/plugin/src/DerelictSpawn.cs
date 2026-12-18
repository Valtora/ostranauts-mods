using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace TestudoSafePump
{
    // Salvage: some generated derelicts arrive with a Testudo Safe Pump already installed, so players
    // can scavenge one instead of only buying or building it. Mirrors ShipsWater's DerelictSpawn (which
    // in turn follows the Auto Airlock approach): a postfix on Ship.InitShip that installs the item via
    // DataHandler.GetCondOwner + Ship.AddCO - the same engine calls the base game uses; there is no
    // data-only way to place installed items on procedural wrecks.
    //
    // InitShip is a load-state transition, not a one-shot: it re-runs on every save load and shallow->
    // full load, and a Harmony postfix fires even when the original early-returns. So the salvage roll
    // is tied to the ship's own first-load flag, Ship.bPrefill. The game sets it when it mints a ship
    // from a template, saves it, and clears it in the InitShip call that runs the derelict's one-time
    // BreakIn damage on its first Edit/Full load. Spawning only in the call that clears it gives one
    // roll per ship, ever.
    //
    // Up to 0.3.5 the only guard was "does the ship still have a cabinet". A player defeats that by
    // taking the cabinet home: the next visit re-rolled the same seed and rebuilt it, wear and canister
    // included, on every return trip.
    //
    // The outcome is still seeded from the registration ID, so reloading a save from before the first
    // visit resolves the wreck the same way rather than offering a re-roll.
    [HarmonyPatch(typeof(Ship), "InitShip")]
    internal static class Patch_Ship_InitShip
    {
        private const float MaxWearFraction = 0.8f; // worn up to 80% toward StatDamageMax, still functional

        private static readonly HashSet<string> _logged = new HashSet<string>();

        // Ship.bPrefill is private. It is read through a reflected accessor rather than Harmony's
        // ___bPrefill injection because injection is resolved when the patch is applied: a game update
        // that renamed the field would fail the plugin's patching outright. This way a rename switches
        // salvage off with an error in the log, and never falls back to the old guard.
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
                if (__instance == null || __instance.aRooms == null || __instance.aRooms.Count == 0)
                {
                    return; // rooms only exist once fully loaded; nowhere to place anything yet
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
                TrySpawnSafePump(__instance, regID);
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogError("Derelict Safe Pump spawn failed: " + e);
            }
        }

        private static void TrySpawnSafePump(Ship ship, string regID)
        {
            uint hash = Fnv1a(regID + "|safepump");
            double roll = hash / (double)uint.MaxValue;
            if (roll >= Plugin.DerelictSpawnChance.Value)
            {
                Verbose(regID + "|safepump", $"Salvage check: {regID} rolled {roll:F3} vs chance {Plugin.DerelictSpawnChance.Value:F2} - no Safe Pump.");
                return;
            }
            // The roll now runs once per ship, so this only catches a template that already carries one.
            if (ShipHasCond(ship, "IsSafePumpTestudo"))
            {
                Verbose(regID + "|safepump", $"Salvage check: {regID} already has a Safe Pump.");
                return;
            }

            var rng = new System.Random(unchecked((int)hash));
            Tile spot = FindSpot(ship, rng, 2);
            if (spot == null || spot.tf == null)
            {
                Verbose(regID + "|safepump", $"Salvage check: {regID} won the Safe Pump roll but has no free 2x2 floor.");
                return;
            }

            bool broken = rng.NextDouble() < Plugin.DerelictBrokenChance.Value;
            string itemName = broken ? "ItmSafePumpTestudoDmg" : "ItmSafePumpTestudo";
            CondOwner cabinet = Spawn(ship, itemName, spot, 2, rng);
            if (cabinet == null)
            {
                return;
            }

            // A working salvaged unit may come with a part-full O2 Canister already bolted into its
            // external socket - a leg-up, never a full free one. We spawn the installed RTA O2 form
            // (ItmRTAO2) directly onto the cabinet's O2Supply tile, so the plugin reads it exactly as
            // it would a player-installed one.
            if (!broken && rng.NextDouble() < Plugin.DerelictCanisterChance.Value)
            {
                CondOwner can = DataHandler.GetCondOwner("ItmRTAO2", null, null, false, null, null, null, null);
                if (can != null)
                {
                    double full = can.GetCondAmount("StatGasMolO2");
                    double keep = full * (0.2 + rng.NextDouble() * 0.4); // 20-60% full
                    can.GasContainer?.AddGasMols("O2", keep - full, true);
                    if (can.tf != null)
                    {
                        Vector2 sp = cabinet.GetPos("O2Supply");
                        can.tf.position = new Vector3(sp.x, sp.y, can.tf.position.z);
                    }
                    ship.AddCO(can, true); // installed fixture on the socket tile
                }
            }
            Plugin.Log.LogInfo($"Salvage: installed {itemName} on derelict {regID}{(broken ? " (damaged)" : "")}.");
        }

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
                float off = (lo + hi) / 2f; // 0 for odd footprints, -0.5 for a 2x2
                co.tf.position = new Vector3(anchor.tf.position.x + off, anchor.tf.position.y + off, co.tf.position.z);
            }
            ship.AddCO(co, true);
            ApplyWear(co, rng);
            return co;
        }

        // Salvage isn't pristine: wear it a random 0-80% of the way to destruction (tints it and lowers
        // salvage value, never enough to trip the Destructable ACT).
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

        // Never call Ship.IsPlayerShip() here: it dereferences CrewSim.GetSelectedCrew() with no null
        // guard, which is null until a player crew exists, so on early InitShip passes it throws an NRE
        // that aborts the salvage attempt. Mirror the game's null-safe idiom instead.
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

        // Pick where the item goes: rooms in seeded-random order, and within a room prefer a spot clear
        // of doorways. size is the square footprint edge; the returned tile is the anchor, which Spawn
        // offsets to the true centre.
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
                List<Tile> fallback = new List<Tile>();  // free, clear of doorways
                List<Tile> lastResort = new List<Tile>(); // free at all
                foreach (Tile tile in room.aTiles)
                {
                    if (!FootprintFits(ship, room, tile, size))
                    {
                        continue;
                    }
                    lastResort.Add(tile);
                    if (!NearPortal(ship, tile, size))
                    {
                        fallback.Add(tile);
                    }
                }
                List<Tile> pick = fallback.Count > 0 ? fallback : lastResort;
                if (pick.Count > 0)
                {
                    return pick[rng.Next(pick.Count)];
                }
            }
            return null;
        }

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

        private static bool NearPortal(Ship ship, Tile tile, int size)
        {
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
