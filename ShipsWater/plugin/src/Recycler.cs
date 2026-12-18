using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace ShipsWater
{
    // The Water Recycler: reclaims potable water from the ship's waste (grey/black) tanks back
    // into its potable water tanks (any installed Water Tank, Large or Small; bulk tanks fill
    // first). Plugin-driven because it's cross-object, ship-wide logic the
    // JSON layer can't express - the data mod supplies the recycler item, its 1x1 filter slot +
    // cartridge, the wired power draw (jsonPI WaterRecycler01), and a native ON/OFF control panel
    // (GUIOnOff); this ticks the actual reclamation.
    //
    // Power + on/off is the game's own now: the panel's OFF sets IsOverrideOff, which makes the
    // Powered component shut the unit down (IsPowered -> 0). So we simply check IsPowered - while
    // the unit is wired, switched on, and holding a live filter, it converts up to
    // (throughput * game-seconds elapsed) litres of waste at the recovery fraction into the potable
    // tanks, wearing the filter down by litres processed (WaterMath.Recycle). No power / no filter /
    // no waste / no tank room -> it idles (and waste backs up in the tank, overflowing if you don't
    // keep pace). The filter's StatWaterFilterLife stays on the data's 6,000 scale and is read and
    // worn in litres at the configured Filter Life (Balance.FilterLitres/FilterStat).
    internal static class Recycler
    {
        private const string LiqStat = "StatLiqH2O";
        private const string WasteStat = "StatLiqH2OWaste";
        private const string FilterLifeStat = "StatWaterFilterLife";
        private const string FilterReady = "IsWaterFilterReady";
        private const string RecyclerCT = "TIsWaterRecyclerInstalled";
        private const string WasteCT = "TIsWasteVesselInstalled";
        private const string PotableTankCT = "TIsWaterVesselInstalled"; // any installed potable tank (small + large)
        private const string FilterCT = "TIsWaterFilterWater";
        private const string PoweredCond = "IsPowered";        // set by the sim while the grid feeds it
        private const string RunningCond = "IsWaterRecyclerRunning";
        private const float Epsilon = 0.01f;
        private const float MaxCatchupSeconds = 86400f; // clamp one tick to <= 1 game-day (save-load jumps)
        private const float HeartbeatSeconds = 60f;     // game-seconds between RUNNING progress log lines

        private static double _fLast = -1.0;
        private static readonly Dictionary<CondOwner, string> _lastStatus = new Dictionary<CondOwner, string>();
        private static readonly Dictionary<CondOwner, double> _lastHeartbeat = new Dictionary<CondOwner, double>();
        private static readonly Dictionary<CondOwner, float> _sessionProcessed = new Dictionary<CondOwner, float>();

        // CondOwner.aTickers is private; read it to detect a unit missing its Power ticker.
        private static readonly FieldInfo TickersField =
            typeof(CondOwner).GetField("aTickers", BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly HashSet<CondOwner> _tickerChecked = new HashSet<CondOwner>();

        // DataHandler.GetTicker took (string) up to 1.0.1.5 and takes (string, CondOwner) from 1.0.1.6,
        // stamping the clone's fEpochStart from that CondOwner's clock. A direct call binds to one
        // signature and throws MissingMethodException on the other build, so resolve whichever exists.
        private static readonly MethodInfo GetTickerForOwner = typeof(DataHandler).GetMethod("GetTicker",
            BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string), typeof(CondOwner) }, null);
        private static readonly MethodInfo GetTickerLegacy = typeof(DataHandler).GetMethod("GetTicker",
            BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string) }, null);

        // Every loaded ship the player owns (PlayerShips), each reclaiming into its own tanks. One game
        // clock covers them all, since they share the same elapsed time.
        public static void Run()
        {
            List<Ship> ships = PlayerShips.Loaded();
            if (ships.Count == 0)
            {
                _fLast = -1.0; // re-baseline the game clock when we leave gameplay (menu / loading)
                _lastStatus.Clear();
                _lastHeartbeat.Clear();
                _sessionProcessed.Clear();
                _tickerChecked.Clear();
                return;
            }

            CondTrigger recyclerCT = ModData.Trigger(RecyclerCT);
            if (recyclerCT == null)
            {
                return;
            }
            // bSubObjects:false - installed fixtures are top-level ship objects, so we must NOT recurse
            // into every container's contents (that deep walk is what made this tick cost ~hundreds of ms).
            List<CondOwner> allRecyclers = new List<CondOwner>();
            List<KeyValuePair<Ship, List<CondOwner>>> byShip = new List<KeyValuePair<Ship, List<CondOwner>>>();
            foreach (Ship ship in ships)
            {
                List<CondOwner> found = ship.GetICOs1(recyclerCT, false, false, true);
                if (found != null && found.Count > 0)
                {
                    byShip.Add(new KeyValuePair<Ship, List<CondOwner>>(ship, found));
                    allRecyclers.AddRange(found);
                }
            }
            // Before the no-recyclers early-out, so uninstalling your only unit still releases it.
            PruneCaches(allRecyclers);
            if (allRecyclers.Count == 0)
            {
                _fLast = StarSystem.fEpoch;
                return;
            }

            double now = StarSystem.fEpoch; // game-seconds; already respects pause + time-warp
            if (_fLast < 0.0)
            {
                _fLast = now;
                return;
            }
            float dtGame = (float)(now - _fLast);
            _fLast = now;
            if (dtGame <= 0f)
            {
                return;
            }
            if (dtGame > MaxCatchupSeconds)
            {
                dtGame = MaxCatchupSeconds;
            }

            CondTrigger wasteCT = ModData.Trigger(WasteCT);
            CondTrigger potableCT = ModData.Trigger(PotableTankCT);
            CondTrigger filterCT = ModData.Trigger(FilterCT);
            float ratePerSec = Plugin.RecyclerThroughputPerDay.Value / 86400f;
            float recovery = Plugin.RecyclerRecovery.Value;

            foreach (KeyValuePair<Ship, List<CondOwner>> entry in byShip)
            {
                try
                {
                    RunShip(entry.Key, entry.Value, now, dtGame, ratePerSec, recovery, wasteCT, potableCT, filterCT);
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError("Recycler tick failed on " + entry.Key.strRegID + ": " + e);
                }
            }
        }

        // One ship's recyclers, reclaiming into that ship's own tanks.
        private static void RunShip(Ship ship, List<CondOwner> recyclers, double now, float dtGame, float ratePerSec,
            float recovery, CondTrigger wasteCT, CondTrigger potableCT, CondTrigger filterCT)
        {
            List<CondOwner> wasteTanks = wasteCT != null ? (ship.GetICOs1(wasteCT, false, false, true) ?? new List<CondOwner>()) : new List<CondOwner>();
            // Reclaim into ANY installed potable vessel, not just the Large tanks: a ship whose only
            // potable storage is a Small tank (or whose Large tank is full while a Small one has room)
            // must still be able to recycle. Bulk tanks fill first, largest down; the Small tanks - the
            // visible plumbing buffer, topped from the reserve each tick - fill last.
            List<CondOwner> potableTanks = potableCT != null ? (ship.GetICOs1(potableCT, false, false, true) ?? new List<CondOwner>()) : new List<CondOwner>();
            potableTanks.Sort((a, b) => BulkRank(b) - BulkRank(a));
            // One adapter set per ship, shared by its recyclers: Water reads and writes the live stat, so
            // each recycler sees what the one before it drew and filled.
            List<IWaterTank> waste = Wrap(wasteTanks, WasteStat);
            List<IWaterTank> potable = Wrap(potableTanks, LiqStat);

            foreach (CondOwner recycler in recyclers)
            {
                try
                {
                    SelfHeal(recycler);
                    ProcessOne(recycler, now, dtGame, ratePerSec, recovery, waste, potable, filterCT);
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError("Recycler tick failed: " + e);
                }
            }
        }

        // Drop per-unit bookkeeping for recyclers that are no longer installed here - uninstalled,
        // dismantled, destroyed, or on a ship that is no longer one of the player's loaded ships.
        // These four caches are keyed by CondOwner, so a stale entry pins a dead Unity object for the
        // rest of the session; they used to be cleared only on the way back to the main menu.
        //
        // Called every tick, but a player has a handful of recyclers at most, so the live list is
        // scanned with List.Contains rather than building a HashSet per tick, and the dead list is
        // only allocated when there is actually something to remove (i.e. never, in the steady state).
        private static void PruneCaches(List<CondOwner> live)
        {
            Prune(_lastStatus, live);
            Prune(_lastHeartbeat, live);
            Prune(_sessionProcessed, live);
            if (_tickerChecked.Count > 0)
            {
                _tickerChecked.RemoveWhere(co => co == null || live == null || !live.Contains(co));
            }
        }

        private static void Prune<T>(Dictionary<CondOwner, T> map, List<CondOwner> live)
        {
            if (map.Count == 0)
            {
                return;
            }
            List<CondOwner> dead = null;
            foreach (CondOwner co in map.Keys)
            {
                if (co == null || live == null || !live.Contains(co))
                {
                    if (dead == null)
                    {
                        dead = new List<CondOwner>();
                    }
                    dead.Add(co);
                }
            }
            if (dead != null)
            {
                foreach (CondOwner co in dead)
                {
                    map.Remove(co);
                }
            }
        }

        // Fill order for reclaimed water: Large, then Medium, then anything else (the Small buffer and
        // any third-party IsVesselWater tank) last.
        private static int BulkRank(CondOwner tank)
        {
            if (tank.HasCond("IsWaterTankLarge"))
            {
                return 2;
            }
            return tank.HasCond("IsWaterTankMedium") ? 1 : 0;
        }

        // One-time-per-session repairs for recyclers installed by older mod versions. Saved COs
        // keep their conds and tickers FROM THE SAVE, so data-side fixes never reach them.
        private static void SelfHeal(CondOwner recycler)
        {
            if (!_tickerChecked.Add(recycler))
            {
                return;
            }
            EnsurePowerTicker(recycler);
            ClearStuckSignalOff(recycler);
        }

        // A save-loaded item gets its tickers FROM THE SAVE; the template's aTickers are ignored
        // (CondOwner init prefers jCOSIn.aTickers and removes anything else). So a recycler
        // installed by an older mod version - before aTickers:["Power"] existed in the JSON -
        // never regains the Power ticker, CONDTickPower never grants IsReadyUsePower, and
        // Powered.UsePower() never runs: IsPowered can NEVER latch, regardless of wiring.
        // Re-attach the missing ticker so old units behave like freshly installed ones.
        private static void EnsurePowerTicker(CondOwner recycler)
        {
            List<JsonTicker> tickers = TickersField?.GetValue(recycler) as List<JsonTicker>;
            if (tickers != null)
            {
                foreach (JsonTicker t in tickers)
                {
                    if (t != null && t.strName == "Power")
                    {
                        return;
                    }
                }
            }
            JsonTicker fresh = GetPowerTicker(recycler); // returns a clone, fEpochStart = now
            if (fresh != null)
            {
                recycler.AddTicker(fresh);
                Plugin.Log.LogWarning("[Recycler] self-heal: re-attached the missing 'Power' ticker on "
                    + recycler.strID + " (unit was installed by an older mod version; power can now latch)");
            }
        }

        private static JsonTicker GetPowerTicker(CondOwner recycler)
        {
            if (GetTickerForOwner != null)
            {
                return GetTickerForOwner.Invoke(null, new object[] { "Power", recycler }) as JsonTicker;
            }
            if (GetTickerLegacy != null)
            {
                return GetTickerLegacy.Invoke(null, new object[] { "Power" }) as JsonTicker;
            }
            Plugin.Log.LogWarning("[Recycler] DataHandler.GetTicker not found; cannot re-attach the Power ticker");
            return null;
        }

        // The retired 3-flag control scheme set IsSignalOff on the recycler; it persists in the
        // save and nothing clears it (the Electrical component only flips it on real signal-wire
        // changes, and an unwired unit never gets one). While present, Powered.Run() takes the
        // ShutDown branch every tick, so the unit can never power on. Clear it - but only when
        // the unit has no signal wiring (a genuinely wired-off unit keeps its state).
        private static void ClearStuckSignalOff(CondOwner recycler)
        {
            if (!recycler.HasCond("IsSignalOff"))
            {
                return;
            }
            Dictionary<string, string> gpm = null;
            recycler.mapGUIPropMaps?.TryGetValue("Electrical", out gpm);
            string wired = null;
            gpm?.TryGetValue("inputConnections", out wired);
            if (string.IsNullOrEmpty(wired))
            {
                recycler.ZeroCondAmount("IsSignalOff");
                Plugin.Log.LogWarning("[Recycler] self-heal: cleared a stuck IsSignalOff on "
                    + recycler.strID + " (leftover from an older mod version; unit has no signal wiring)");
            }
        }

        // The arithmetic (throughput, waste, filter and room caps, recovery, filter wear) is
        // WaterMath.Recycle, unit-tested; this decides whether the unit may run (power, a live filter)
        // and writes the filter's wear back on the stat's own scale.
        private static void ProcessOne(CondOwner recycler, double now, float dtGame, float ratePerSec, float recovery,
            List<IWaterTank> wasteTanks, List<IWaterTank> potableTanks, CondTrigger filterCT)
        {
            bool powered = recycler.GetCondAmount(PoweredCond) > 0.0;

            CondOwner filter = GetFilter(recycler, filterCT);
            float filterStat = filter != null ? (float)filter.GetCondAmount(FilterLifeStat) : 0f;
            float filterLife = Balance.FilterLitres(filterStat); // litres left at the configured Filter Life
            bool filterLive = filter != null && filterStat > 0f && filter.HasCond(FilterReady);

            float wasteAvail = WaterMath.Total(wasteTanks);
            float potableRoom = WaterMath.Room(potableTanks);

            float cleaned = 0f;
            bool running = false;
            if (powered && filterLive)
            {
                // Throughput ceiling this tick. Tiny by design (60 L/day is about 0.002 L per 3 s tick
                // at 1x speed), and Recycle processes any positive amount so it accrues across ticks.
                float cap = ratePerSec * dtGame;
                float lifeLeft = filterLife;
                float processed = WaterMath.Recycle(wasteTanks, potableTanks, cap, recovery, ref lifeLeft, out cleaned);
                if (processed > 0f)
                {
                    if (lifeLeft <= 0f)
                    {
                        filter.ZeroCondAmount(FilterLifeStat);
                        filter.ZeroCondAmount(FilterReady); // spent - hard stop until the player swaps it
                    }
                    else
                    {
                        filter.AddCondAmount(FilterLifeStat, Balance.FilterStat(lifeLeft) - filterStat);
                    }
                    running = true;
                }
            }

            if (running)
            {
                if (!recycler.HasCond(RunningCond)) recycler.AddCondAmount(RunningCond, 1.0);
            }
            else
            {
                if (recycler.HasCond(RunningCond)) recycler.ZeroCondAmount(RunningCond);
            }

            if (Plugin.VerboseLogging.Value)
            {
                LogStatus(recycler, now, powered, filter, filterLife, filterLive, wasteAvail, potableRoom,
                    wasteTanks.Count, potableTanks.Count, running, cleaned);
            }
        }

        // Explain what a recycler is doing in the log. A RUNNING unit emits a progress heartbeat at
        // most once per HeartbeatSeconds of game time (cumulative reclaimed litres this session, plus
        // the live filter/waste/room numbers and tank counts) so a working unit shows movement instead
        // of going silent. An IDLE unit names its exact blocking reason, re-logged whenever the reason
        // or any power gate changes, and now reports the potable/waste tank counts so a "no room" or
        // "no waste" stall is unambiguous (e.g. potable=0 = the recycler sees no potable tank at all).
        private static void LogStatus(CondOwner recycler, double now, bool powered, CondOwner filter, float filterLife,
            bool filterLive, float wasteAvail, float potableRoom, int wasteCount, int potableCount, bool running, float cleanedThisTick)
        {
            if (running)
            {
                float total = (_sessionProcessed.TryGetValue(recycler, out float t) ? t : 0f) + cleanedThisTick;
                _sessionProcessed[recycler] = total;
                _lastStatus[recycler] = "RUNNING"; // so the next idle re-logs its reason

                if (!_lastHeartbeat.TryGetValue(recycler, out double last) || (now - last) >= HeartbeatSeconds)
                {
                    _lastHeartbeat[recycler] = now;
                    Plugin.Log.LogInfo($"[Recycler] RUNNING | reclaimed {total:0.#}L this session (+{cleanedThisTick:0.###}/tick) | filterLife={filterLife:0}L waste={wasteAvail:0}L potableRoom={potableRoom:0}L | tanks: waste={wasteCount} potable={potableCount}");
                }
                return;
            }

            _lastHeartbeat.Remove(recycler); // restart the heartbeat clock next time it runs

            string reason;
            if (!powered) reason = "IDLE: no power (run a conduit to a Power node tile beside the unit)";
            else if (filter == null) reason = "IDLE: no filter loaded (insert a Water Filter via the recycler's inventory)";
            else if (!filterLive) reason = "IDLE: filter spent (swap in a fresh Water Filter)";
            else if (wasteAvail <= Epsilon) reason = "IDLE: no waste water (shower/toilet use with a Waste Water Tank installed feeds it)";
            else if (potableRoom <= Epsilon) reason = "IDLE: no room in the potable water tanks (install a Water Tank with free space)";
            else reason = "IDLE: no game-time elapsed this tick (paused?)";

            string diag = PowerDiag(recycler);
            string key = reason + " ~ " + diag; // re-log when any power gate flips, not just the headline reason
            if (!_lastStatus.TryGetValue(recycler, out string prev) || prev != key)
            {
                _lastStatus[recycler] = key;
                Plugin.Log.LogInfo($"[Recycler] {reason} | powered={powered} filterLife={filterLife:0}L waste={wasteAvail:0}L potableRoom={potableRoom:0}L | tanks: waste={wasteCount} potable={potableCount} | {diag}");
            }
        }

        // Every gate Powered.UsePower needs before it will set IsPowered=1, in test order:
        //   ready   - IsReadyUsePower, granted ~once per game-second by the Power ticker's
        //             CONDTickPower loot; 0 forever = the ticker is missing (see EnsurePowerTicker).
        //   ovrOff  - IsOverrideOff: the panel knob's OFF state / a breaker override. Forbidden by
        //             TIsReadyUsePower AND force-shuts the unit down every tick while present.
        //   sigOff  - IsSignalOff: a wired signal (or persisted gpm status=false) holding it off.
        //   gpm     - the persisted Electrical breaker state; status/override "false" here re-adds
        //             the conds above on every save load.
        //   node    - each power-input node: the tile under it must itself be a conduit tile
        //             (IsPowerPath) reached by the flood fill from a live generator/battery
        //             PowerOutput. conduit=0 -> node/conduit misaligned; sources=0 -> conduit dead
        //             (not chained to a generator, or the generator's breaker is off);
        //             power=0 -> chained sources have no stored power.
        private static string PowerDiag(CondOwner recycler)
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.Append("ready=").Append(recycler.HasCond("IsReadyUsePower") ? 1 : 0);
                sb.Append(" ovrOff=").Append(recycler.HasCond("IsOverrideOff") ? 1 : 0);
                sb.Append(" sigOff=").Append(recycler.HasCond("IsSignalOff") ? 1 : 0);
                string v;
                if (recycler.mapGUIPropMaps != null
                    && recycler.mapGUIPropMaps.TryGetValue("Electrical", out Dictionary<string, string> gpm)
                    && gpm != null)
                {
                    sb.Append(" gpm[status=").Append(gpm.TryGetValue("status", out v) ? v : "?");
                    sb.Append(" override=").Append(gpm.TryGetValue("override", out v) ? v : "?").Append(']');
                }
                else
                {
                    sb.Append(" gpm=pending"); // Electrical recovers it a second or so after load
                }
                JsonPowerInfo pi = DataHandler.GetPowerInfo("WaterRecycler01");
                if (pi?.aInputPts != null && recycler.ship != null)
                {
                    foreach (string pt in pi.aInputPts)
                    {
                        sb.Append(' ').Append(pt);
                        if (recycler.mapPoints == null || !recycler.mapPoints.ContainsKey(pt))
                        {
                            sb.Append("=no-map-point");
                            continue;
                        }
                        Vector2 pos = recycler.GetPos(pt);
                        Tile tile = recycler.ship.GetTileAtWorldCoords1(pos.x, pos.y, true);
                        if (tile == null)
                        {
                            sb.Append("=no-tile");
                            continue;
                        }
                        bool conduit = tile.coProps != null && tile.coProps.HasCond("IsPowerPath");
                        int nSources = tile.aConnectedPowerCOs != null ? tile.aConnectedPowerCOs.Count : 0;
                        double stored = 0.0;
                        if (tile.aConnectedPowerCOs != null)
                        {
                            foreach (Powered p in tile.aConnectedPowerCOs)
                            {
                                if (p != null && p.CO != null)
                                {
                                    stored += p.CO.GetCondAmount("StatPower");
                                }
                            }
                        }
                        sb.Append("[conduit=").Append(conduit ? 1 : 0)
                          .Append(" sources=").Append(nSources)
                          .Append(" power=").Append(stored > 1e-9 ? 1 : 0).Append(']');
                    }
                }
                return sb.ToString();
            }
            catch (Exception e)
            {
                return "diag-error: " + e.Message;
            }
        }

        // No filter trigger means no filter: a null trigger would accept any item in the slot.
        private static CondOwner GetFilter(CondOwner recycler, CondTrigger filterCT)
        {
            if (filterCT == null)
            {
                return null;
            }
            List<CondOwner> contents = recycler.GetCOsSafe(false, filterCT);
            return (contents != null && contents.Count > 0) ? contents[0] : null;
        }

        // Room is measured against the CONFIGURED capacity (Balance.TankCapacity, which the CoTank
        // adapter snapshots), the same soft cap every other fill path honours. A tank over a lowered
        // cap counts as no room (WaterMath.Room), so the recycler never pushes it further over; it still
        // draws from an over-full waste tank as usual.
        private static List<IWaterTank> Wrap(List<CondOwner> tanks, string stat)
        {
            List<IWaterTank> wrapped = new List<IWaterTank>(tanks.Count);
            foreach (CondOwner t in tanks)
            {
                wrapped.Add(new Plumbing.CoTank(t, stat));
            }
            return wrapped;
        }
    }
}
