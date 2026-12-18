using System;
using System.Collections.Generic;
using System.Linq;

namespace TestudoSafePump
{
    // Stocks the game's furnishing/supply/environment kiosks with the loose Testudo Safe Pump at
    // runtime, so it can be bought rather than only built.
    //
    // Shop pools are single loot objects that the loader replaces whole (last-mod-wins), so two mods
    // stocking the same kiosk via JSON can only fight over the pool. Instead we append our entry to
    // whichever pool actually won each merge, mirroring ShipsWater's KioskStock:
    //   - DataHandler.LoadComplete fires once per launch, after every mod has loaded.
    //   - Assigning Loot.aLoots re-parses the pool, and Trader.Restock re-fetches it via
    //     DataHandler.GetLoot on every restock, so the in-memory append is all any restock needs.
    // The per-item loot def our entry resolves through lives in data/loot/loot_testudo.json (mod
    // items never get an auto-generated dictLoot entry).
    internal static class KioskStock
    {
        // The Safe Pump is life-support / environment hardware, closest to where air pumps and atmo
        // scrubbers sell. Target the furnishings kiosks (fixtures and fittings), the supply kiosks
        // (life-support hardware and consumables), and the San Diego start-station environment/general
        // traders - the same pools ShipsWater's Water Recycler uses. Deliberately NOT the specialist
        // pools (weapons, medical, food, clothing, fusion, nav, brokers) where it would read as
        // out of place.
        private static readonly string[] PoolNames =
        {
            "ItmOKLGFurnishingsKioskInv",
            "ItmFurnishingsKioskBCERInv",
            "ItmFurnishingsKioskBCRSInv",
            "ItmOKLGSupplyKioskInv",
            "ItmSupplyKioskBCERInv",
            "ItmSupplyKioskBCRSInv",
            "ItmSupplyKioskInv",
            "ItmTraderSanDiegoKangInv",
            "ItmTraderSanDiegoTSDOInv",
            "ItmTraderBCERKioskTSDOInv",
            "ItmTraderBCRSKioskTSDOInv",
        };

        private static readonly string[] OurEntries =
        {
            "ItmSafePumpTestudoLoose=1.0x2",
        };

        internal static void Install()
        {
            DataHandler.LoadComplete = (Action)Delegate.Combine(DataHandler.LoadComplete, new Action(Inject));
            if (DataHandler.bLoaded)
            {
                Inject(); // data already loaded (tolerated; the append is idempotent)
            }
        }

        private static void Inject()
        {
            if (!ModData.Loaded)
            {
                return;
            }
            try
            {
                if (DataHandler.dictLoot == null)
                {
                    Plugin.Log.LogWarning("Kiosk stock: loot table missing after data load; the Safe Pump will not be sold.");
                    return;
                }

                int poolsStocked = 0;
                int totalAdded = 0;
                foreach (string poolName in PoolNames)
                {
                    Loot pool;
                    if (!DataHandler.dictLoot.TryGetValue(poolName, out pool) || pool == null)
                    {
                        Plugin.Log.LogWarning($"Kiosk stock: loot pool '{poolName}' missing after data load; skipping it.");
                        continue;
                    }

                    string[] existing = pool.aLoots ?? new string[0];
                    HashSet<string> have = new HashSet<string>(existing.Select(ItemOf));
                    string[] toAdd = OurEntries.Where(e => !have.Contains(ItemOf(e))).ToArray();
                    if (toAdd.Length > 0)
                    {
                        pool.aLoots = existing.Concat(toAdd).ToArray(); // setter re-parses the pool
                        totalAdded += toAdd.Length;
                    }
                    poolsStocked++;
                    if (Plugin.VerboseLogging.Value)
                    {
                        Plugin.Log.LogInfo($"Kiosk stock: {poolName} +{toAdd.Length}/{OurEntries.Length} (pool now {pool.aLoots.Length}).");
                    }
                }

                Plugin.Log.LogInfo($"Kiosk stock: stocked {poolsStocked}/{PoolNames.Length} pool(s), {totalAdded} entrie(s) added.");
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Kiosk stock injection failed: " + e);
            }
        }

        // "ItmSafePumpTestudoLoose=1.0x2" -> "ItmSafePumpTestudoLoose", so quantity changes by other
        // mods never read as a missing/duplicate item.
        private static string ItemOf(string entry)
        {
            if (string.IsNullOrEmpty(entry))
            {
                return entry;
            }
            int eq = entry.IndexOf('=');
            string name = (eq >= 0) ? entry.Substring(0, eq) : entry;
            return name.TrimStart('-');
        }
    }
}
