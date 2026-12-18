using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace ShipsWater
{
    // Stocks the game's furnishing/supply/general kiosks with this mod's wares at runtime.
    //
    // Shop pools are single data objects (loot/Itm...KioskInv) that the loader replaces
    // whole, last-mod-wins, so two mods stocking the same kiosk via JSON can only fight
    // over the pool. Instead of shipping merged copies (the retired loot.json union
    // convention), we append our entries to whichever pool actually won each merge:
    //   - DataHandler.LoadComplete fires once per launch, on the main thread, after every
    //     mod in loading_order.json has loaded. Data is never re-read mid-session
    //     (DataHandler.Init early-returns once bInitialised), so once is enough.
    //   - Assigning Loot.aLoots re-parses the pool (the property setter runs ParseLootDef),
    //     and Trader.Restock re-fetches the pool via DataHandler.GetLoot on every restock,
    //     so the in-memory append is all any future restock needs.
    // The per-item loot defs these entries resolve through stay in
    // data/loot/loot_shipswater.json - mod items never get an auto-generated dictLoot
    // entry, and an aLoots reference without one rolls the "Blank" loot instead.
    internal static class KioskStock
    {
        // Which pools to stock is MATCHED, not listed. Game 1.0 added roughly a dozen stations,
        // each with its own furnishings/supply/general-store pool, and a hardcoded list (the 11
        // names this used to carry) silently stopped covering most of the map the day 1.0
        // landed: the wares were still sold, just nowhere the player had newly arrived. Matching
        // DataHandler.dictLoot against the game's own pool-naming convention keeps every future
        // station covered on the day it ships, with no release needed.
        //
        // Water hardware is furniture-class (tanks, shower, recycler, waste tanks) plus a
        // consumable filter, so the pattern targets exactly three vendor families:
        //   - Itm<...>FurnishingsKiosk<...>Inv - fixtures and fittings, the exact analog
        //     (they already sell sinks, toilets and atmo scrubbers).
        //   - Itm<...>SupplyKiosk<...>Inv - tools, parts, life-support consumables.
        //   - ItmTrader<...>TSDOInv - the TSDO general store, at every station that has one.
        // Deliberately NOT matched, and this is what the anchors and the family names buy us:
        // the specialist pools (Faction/weapons, Med, FoodCart, Clothes, Shoes, Scrap, Cargo,
        // fusion, nav, ship and resource brokers) where water fixtures would read as out of
        // place. Anything genuinely unwanted that a future patch names into the pattern can be
        // vetoed in PoolDenyList without touching the expression.
        private static readonly Regex PoolPattern = new Regex(
            @"^Itm\w*(?:FurnishingsKiosk|SupplyKiosk)\w*Inv$|^ItmTrader\w*TSDOInv$",
            RegexOptions.CultureInvariant);

        // Vendors worth stocking that the pattern cannot describe, because their pool is named
        // after the storefront rather than its family. Kang, on the San Diego start station,
        // sells environment systems.
        private static readonly string[] PoolExtras =
        {
            "ItmTraderSanDiegoKangInv",
        };

        // Escape hatch: pool names the pattern matches but we never want stocked. Empty today;
        // it exists so a future content patch that names, say, a weapons pool into the
        // furnishings family is a one-line data change rather than a regex rewrite.
        private static readonly HashSet<string> PoolDenyList = new HashSet<string>();

        // Shelf quantities, mostly carried over from the retired union pool. Each entry names a per-item
        // loot def in loot_shipswater.json, "=chance x count": in the pool's aLoots each entry is its
        // own roll group, so chance 1.0 always stocks it and the count is how many copies it adds
        // (Loot.GetCOLoot). Trader.Restock clears the shelf and re-rolls the whole pool, so the count is
        // what a kiosk holds just after each restock, not a running total. Filters were 10 until the
        // filter pass made them a two-weekly consumable; 20 lets a player buy a stack of about 10 and
        // leave some for the next. A kiosk with no shelf or inventory room left destroys any extra copy
        // at restock (Trader.AddNewItems), so a crowded kiosk may show fewer.
        private static readonly string[] OurEntries =
        {
            "ItmWaterTankSmallLoose=1.0x6",
            "ItmWaterTankMediumLoose=1.0x4",
            "ItmWaterTankLargeLoose=1.0x3",
            "ItmShower01Loose=1.0x6",
            "ItmWaterTankWasteLoose=1.0x3",
            "ItmWaterTankWasteMediumLoose=1.0x4",
            "ItmWaterTankWasteSmallLoose=1.0x6",
            "ItmWaterRecyclerLoose=1.0x2",
            "ItmWaterFilterWater=1.0x20",
        };

        internal static void Install()
        {
            DataHandler.LoadComplete = (Action)Delegate.Combine(DataHandler.LoadComplete, new Action(Inject));
            if (DataHandler.bLoaded)
            {
                // Data load finished before we subscribed - impossible for a chainloader
                // plugin today, but tolerating it costs one idempotent call.
                Inject();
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
                    Plugin.Log.LogWarning("Kiosk stock: loot table missing after data load; water items will not be sold.");
                    return;
                }

                List<string> poolNames = ResolvePools();
                if (poolNames.Count == 0)
                {
                    Plugin.Log.LogWarning("Kiosk stock: no furnishings, supply or general-store loot pool matched after data "
                        + "load; water items will not be sold at any kiosk. This means the game renamed its shop pools.");
                    return;
                }

                // Read the core (vanilla) pools once, shared across every pool's gap check.
                Dictionary<string, string[]> vanilla = LoadVanillaPools(poolNames);

                bool verbose = Plugin.VerboseLogging != null && Plugin.VerboseLogging.Value;
                int poolsStocked = 0;
                int totalAdded = 0;
                foreach (string poolName in poolNames)
                {
                    Loot pool = DataHandler.dictLoot[poolName];

                    string[] existing = pool.aLoots ?? new string[0];
                    HashSet<string> have = new HashSet<string>(existing.Select(ItemOf));
                    string[] toAdd = OurEntries.Where(e => !have.Contains(ItemOf(e))).ToArray();
                    if (toAdd.Length > 0)
                    {
                        // Assign through the property so the setter re-parses the pool.
                        pool.aLoots = existing.Concat(toAdd).ToArray();
                        totalAdded += toAdd.Length;
                    }
                    poolsStocked++;
                    if (verbose)
                    {
                        // Per-pool detail is behind Verbose Logging now that the sweep resolves
                        // dozens of pools rather than eleven; the summary below is always logged.
                        Plugin.Log.LogInfo($"Kiosk stock: {poolName} +{toAdd.Length}/{OurEntries.Length} item(s) (pool now {pool.aLoots.Length} entries).");
                    }

                    LogVanillaGap(poolName, pool, vanilla);
                }

                Plugin.Log.LogInfo($"Kiosk stock: stocked {poolsStocked} pool(s), {totalAdded} entrie(s) added in total.");
                if (!verbose)
                {
                    Plugin.Log.LogInfo("Kiosk stock: pools matched: " + string.Join(", ", poolNames.ToArray()));
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Kiosk stock injection failed: " + e);
            }
        }

        // Every loaded pool the sweep will stock: the pattern matches, plus the named extras,
        // minus the deny list. Sorted so the log reads the same way twice and a coverage change
        // between two launches is a visible diff rather than a reshuffle. Runs against the merged
        // dictLoot, so a pool another mod introduced is stocked on exactly the same terms as a
        // core one.
        private static List<string> ResolvePools()
        {
            List<string> found = new List<string>();
            foreach (KeyValuePair<string, Loot> kv in DataHandler.dictLoot)
            {
                if (kv.Value != null && !PoolDenyList.Contains(kv.Key) && PoolPattern.IsMatch(kv.Key))
                {
                    found.Add(kv.Key);
                }
            }
            foreach (string extra in PoolExtras)
            {
                if (PoolDenyList.Contains(extra) || found.Contains(extra))
                {
                    continue;
                }
                Loot pool;
                if (DataHandler.dictLoot.TryGetValue(extra, out pool) && pool != null)
                {
                    found.Add(extra);
                }
                else
                {
                    // Named rather than matched, so its absence is a real change worth reporting;
                    // an unmatched pattern family is reported by the empty-result warning instead.
                    Plugin.Log.LogWarning($"Kiosk stock: loot pool '{extra}' missing after data load; skipping it.");
                }
            }
            found.Sort(StringComparer.Ordinal);
            return found;
        }

        // Load the core (unmodded) copy of each pool we stock, once. Same parse the game's own
        // loader uses for these files (JsonToData<Loot>); last definition wins, mirroring load
        // semantics within core. Used only by LogVanillaGap below.
        private static Dictionary<string, string[]> LoadVanillaPools(List<string> poolNames)
        {
            Dictionary<string, string[]> map = new Dictionary<string, string[]>();
            try
            {
                string coreLootDir = DataHandler.strAssetPath + "data/loot/";
                if (!Directory.Exists(coreLootDir))
                {
                    return map;
                }
                HashSet<string> want = new HashSet<string>(poolNames);
                foreach (string file in Directory.GetFiles(coreLootDir, "*.json", SearchOption.AllDirectories))
                {
                    Loot[] loots;
                    try
                    {
                        loots = LitJson.JsonMapper.ToObject<Loot[]>(File.ReadAllText(file, Encoding.UTF8));
                    }
                    catch
                    {
                        continue; // a malformed core file must not abort the whole scan
                    }
                    if (loots == null)
                    {
                        continue;
                    }
                    foreach (Loot loot in loots)
                    {
                        if (loot != null && loot.aLoots != null && want.Contains(loot.strName))
                        {
                            map[loot.strName] = loot.aLoots; // last definition wins
                        }
                    }
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogDebug("Kiosk stock: vanilla pool scan skipped: " + e.Message);
            }
            return map;
        }

        // Purely informational: report vanilla wares absent from the pool that won the merge
        // (e.g. a shop mod built its pool against an older game version). Re-adding them would
        // undo another mod's possibly deliberate removals, so we only log.
        private static void LogVanillaGap(string poolName, Loot pool, Dictionary<string, string[]> vanilla)
        {
            string[] baseLoots;
            if (vanilla == null || !vanilla.TryGetValue(poolName, out baseLoots) || baseLoots == null)
            {
                return;
            }
            HashSet<string> have = new HashSet<string>((pool.aLoots ?? new string[0]).Select(ItemOf));
            string[] dropped = baseLoots.Select(ItemOf).Where(n => !have.Contains(n)).ToArray();
            if (dropped.Length == 0)
            {
                return;
            }
            Plugin.Log.LogInfo(
                $"Kiosk stock: the loaded {poolName} pool is missing {dropped.Length} vanilla entries "
                + "(another mod's pool won the merge; leaving it as-is): " + string.Join(", ", dropped));
        }

        // "ItmWaterTankSmallLoose=1.0x6" -> "ItmWaterTankSmallLoose", so quantity changes
        // by other mods never read as a missing/duplicate item.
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
