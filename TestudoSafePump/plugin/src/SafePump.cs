using System;
using System.Collections.Generic;
using System.Reflection;

namespace TestudoSafePump
{
    // The safe-fill tick. Each pass finds every installed Testudo Safe Pump on the player ship and,
    // for each that is powered and switched on (AUTO or ON -> IsPowered latched), draws oxygen from
    // the external O2 Canister into each stored O2 Bottle up to a safe fraction of the bottle's max
    // pressure, then stops. Because the fill target is computed exactly and the transfer is capped,
    // a bottle can never reach the burst threshold - unlike the vanilla GasPump, which force-feeds
    // gas with no cutoff.
    //
    // Two sources, mirroring the EVA Locker XL's external-supply pattern:
    //   - Bottles (the targets) sit INSIDE the cabinet's 1x3 container (GetCOsSafe).
    //   - The Canister (the source) is a standard O2 Canister the player INSTALLS onto the cabinet's
    //     carved front-right socket tile, read back via ship.GetCOsAtWorldCoords1 at the "O2Supply"
    //     map point (an installed RTA O2, TIsRTAO2Installed). It is a real bolted-in fixture, so it
    //     stays put and renders its own sprite in the sprite's cutout corner.
    //
    // Oxygen is moved with GasContainer.AddGasMols, the same primitive the game's own gas systems
    // use: it queues the mole delta and recomputes the vessel's pressure and partial pressures
    // consistently, so the bottles and canister read correctly everywhere (tooltips, the panel
    // gauges, the overpressure check).
    internal static class SafePump
    {
        private const double R = 0.008314000442624092; // gas constant used throughout the game's gas math
        private const double DefaultTemp = 293.0;

        private const string CabinetCT = "TIsSafePumpTestudoInstalled";
        private const string CanInstalledCT = "TIsRTAO2Installed"; // vanilla: an installed RTA O2 canister
        private const string SupplyPoint = "O2Supply";      // map point over the carved socket tile
        private const string PoweredCond = "IsPowered";     // latched by the sim while wired + not OFF
        private const string FillingCond = "IsSafePumpTestudoFilling";
        private const string VesselO2 = "IsVesselO2";
        private const string RtaCond = "IsRTA";             // marks the big O2 Canister (the source)
        private const string HandheldCond = "IsHandheld";   // marks the small O2 Bottle (the target)
        private const string DamagedCond = "IsDamaged";

        private const string MolO2 = "StatGasMolO2";
        private const string PressureMax = "StatGasPressureMax";
        private const string Pressure = "StatGasPressure";      // total, every gas in the vessel
        private const string Volume = "StatVolume";
        private const string Temp = "StatGasTemp";

        private const double Epsilon = 1e-4;
        private const float MaxCatchupSeconds = 86400f; // clamp one tick to <= 1 game-day (save-load jumps)
        private const float CanFloorMols = 0.01f;       // never draw a canister below this (avoids empty-edge)

        private static double _fLast = -1.0;
        // Both of these are keyed by strID, not by CondOwner. Installing, uninstalling or repairing
        // the cabinet makes the game build a *new* CondOwner and copy strID onto it (ModeSwitch), so
        // instance keys would re-fire for the same cabinet and leak the dead objects for the session.
        private static readonly Dictionary<string, string> _lastStatus = new Dictionary<string, string>();
        private static readonly List<CondOwner> _supplyBuf = new List<CondOwner>(); // reused per supply-tile query

        // CondOwner.aTickers is private; read it to detect a unit missing its Power ticker.
        private static readonly FieldInfo TickersField =
            typeof(CondOwner).GetField("aTickers", BindingFlags.NonPublic | BindingFlags.Instance);

        // DataHandler.GetTicker took (string) up to 1.0.1.5 and takes (string, CondOwner) from 1.0.1.6,
        // stamping the clone's fEpochStart from that CondOwner's clock. A direct call binds to one
        // signature and throws MissingMethodException on the other build, so resolve whichever exists.
        private static readonly MethodInfo GetTickerForOwner = typeof(DataHandler).GetMethod("GetTicker",
            BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string), typeof(CondOwner) }, null);
        private static readonly MethodInfo GetTickerLegacy = typeof(DataHandler).GetMethod("GetTicker",
            BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string) }, null);
        private static readonly HashSet<string> _healed = new HashSet<string>();

        public static void Run()
        {
            Ship ship = CrewSim.coPlayer?.ship;
            if (ship == null)
            {
                _fLast = -1.0; // re-baseline the game clock when we leave gameplay (menu / loading)
                _lastStatus.Clear();
                _healed.Clear();
                return;
            }

            CondTrigger cabinetCT = ModData.Trigger(CabinetCT);
            if (cabinetCT == null)
            {
                return;
            }
            // bSubObjects:false - installed fixtures are top-level ship objects; do not recurse into
            // every container's contents (that deep walk is expensive).
            List<CondOwner> cabinets = ship.GetICOs1(cabinetCT, false, false, true);
            if (cabinets == null || cabinets.Count == 0)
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

            foreach (CondOwner cabinet in cabinets)
            {
                try
                {
                    SelfHeal(cabinet);
                    ProcessOne(cabinet, dtGame);
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError("Safe pump tick failed on " + cabinet?.strID + ": " + e);
                }
            }
        }

        // One-time-per-session power repairs for cabinets from a save. CondOwner.SetData takes tickers
        // from the save when one exists (jCOSIn.aTickers) and drops the ones the item def supplied, so
        // a unit that ever lacked the Power ticker can never get it back from data alone - this is the
        // only route. Without that ticker CONDTickPower never grants IsReadyUsePower, so Powered.Run
        // skips UsePower entirely: the cabinet never draws power, and (because aStartingConds sets
        // IsPowered) nothing ever calls ShutDown either, so it reads as permanently powered and fills
        // for free. Attaching the ticker is what makes it behave like a real appliance again.
        // Separately, a stale IsSignalOff keeps an unwired unit shut down forever. Both mirror
        // ShipsWater's Recycler self-heal. (No-ops for freshly built/salvaged units, which already
        // carry the ticker from the template.)
        private static void SelfHeal(CondOwner cabinet)
        {
            if (string.IsNullOrEmpty(cabinet.strID) || !_healed.Add(cabinet.strID))
            {
                return;
            }
            EnsurePowerTicker(cabinet);
            ClearStuckSignalOff(cabinet);
        }

        private static void EnsurePowerTicker(CondOwner cabinet)
        {
            List<JsonTicker> tickers = TickersField?.GetValue(cabinet) as List<JsonTicker>;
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
            JsonTicker fresh = GetPowerTicker(cabinet); // returns a clone, fEpochStart = now
            if (fresh != null)
            {
                cabinet.AddTicker(fresh);
                // Info, not Warning: nothing is broken, and a Warning here gets flagged as a mod
                // error by log triage tools. Note the side effect - until the ticker existed the sim
                // never evaluated this cabinet's power at all, so it read as permanently powered.
                // With it attached the cabinet needs a real conduit like any other appliance.
                Plugin.Log.LogInfo("[SafePump] " + cabinet.strID + " was missing its 'Power' ticker; "
                    + "attached one so the sim can evaluate its power. If it now reads as unpowered, "
                    + "run a conduit to any tile touching the cabinet.");
            }
        }

        private static JsonTicker GetPowerTicker(CondOwner cabinet)
        {
            if (GetTickerForOwner != null)
            {
                return GetTickerForOwner.Invoke(null, new object[] { "Power", cabinet }) as JsonTicker;
            }
            if (GetTickerLegacy != null)
            {
                return GetTickerLegacy.Invoke(null, new object[] { "Power" }) as JsonTicker;
            }
            Plugin.Log.LogWarning("[SafePump] DataHandler.GetTicker not found; cannot re-attach the Power ticker");
            return null;
        }

        // A stuck IsSignalOff (leftover from an older control scheme or a persisted breaker state)
        // keeps Powered.Run in the ShutDown branch every tick. Clear it - but only on a unit with no
        // signal wiring, so a genuinely wired-off unit keeps its state.
        private static void ClearStuckSignalOff(CondOwner cabinet)
        {
            if (!cabinet.HasCond("IsSignalOff"))
            {
                return;
            }
            Dictionary<string, string> gpm = null;
            cabinet.mapGUIPropMaps?.TryGetValue("Electrical", out gpm);
            string wired = null;
            gpm?.TryGetValue("inputConnections", out wired);
            if (string.IsNullOrEmpty(wired))
            {
                cabinet.ZeroCondAmount("IsSignalOff");
                Plugin.Log.LogInfo("[SafePump] cleared a stuck IsSignalOff on "
                    + cabinet.strID + " (no signal wiring).");
            }
        }

        private static void ProcessOne(CondOwner cabinet, float dtGame)
        {
            bool powered = cabinet.GetCondAmount(PoweredCond) > 0.0;

            // Targets: O2 Bottles loaded INSIDE the cabinet's 1x3 container. Damaged bottles leak, so
            // we skip them (they stay stored, just never filled).
            List<CondOwner> contents = cabinet.GetCOsSafe(false);
            List<CondOwner> bottles = new List<CondOwner>();
            if (contents != null)
            {
                foreach (CondOwner co in contents)
                {
                    if (co == null || !co.HasCond(VesselO2) || co.HasCond(RtaCond))
                    {
                        continue; // not an O2 vessel, or (defensively) an RTA that got into the grid
                    }
                    if (co.HasCond(HandheldCond) && !co.HasCond(DamagedCond))
                    {
                        bottles.Add(co);
                    }
                }
            }

            // Source: a standard O2 Canister the player installed onto the external socket tile.
            CondOwner can = FindSupplyCan(cabinet);
            double canAvail = can != null ? Math.Max(0.0, can.GetCondAmount(MolO2) - CanFloorMols) : 0.0;

            double fraction = Math.Max(0.0, Math.Min(0.999, Plugin.FillTargetPercent.Value / 100.0));
            double filledThisTick = 0.0;
            int filledBottles = 0;

            if (powered && can != null && bottles.Count > 0 && canAvail > Epsilon)
            {
                foreach (CondOwner bottle in bottles)
                {
                    if (canAvail <= Epsilon)
                    {
                        break;
                    }

                    double v = bottle.GetCondAmount(Volume);
                    double t = bottle.GetCondAmount(Temp);
                    if (t <= 0.0) t = DefaultTemp;
                    double pMax = bottle.GetCondAmount(PressureMax);
                    if (v <= 0.0 || pMax <= 0.0)
                    {
                        continue; // not a well-formed gas vessel
                    }

                    double maxMols = pMax * v / (R * t);       // moles at 100% pressure
                    double targetMols = fraction * maxMols;    // our safe ceiling (e.g. 99%)
                    // The bottle bursts on total pressure, so count every gas already in it, not just
                    // the oxygen: air left by a part-fill on a vanilla pump would otherwise sit on top
                    // of a "99%" fill. GasContainer derives StatGasPressure as total mol * R * T / V,
                    // so this inverts it with the same R. Only oxygen is ever added.
                    double have = Math.Max(bottle.GetCondAmount(MolO2),
                        Math.Max(0.0, bottle.GetCondAmount(Pressure)) * v / (R * t));
                    double deficit = targetMols - have;
                    if (deficit <= Epsilon)
                    {
                        continue; // already at/above target - leave it alone
                    }

                    // Rate cap: fill an empty bottle over SecondsToFillBottle of game-time, so the
                    // gauge visibly rises and stops, instead of snapping full in one tick.
                    double ratePerSec = maxMols / Math.Max(1.0, Plugin.SecondsToFillBottle.Value);
                    double cap = ratePerSec * dtGame;
                    double draw = Math.Min(Math.Min(deficit, cap), canAvail);
                    if (draw <= Epsilon)
                    {
                        continue;
                    }

                    // Move the oxygen: out of the canister, into the bottle. AddGasMols queues the
                    // delta and recomputes pressure/partials on both vessels.
                    can.GasContainer?.AddGasMols("O2", -draw, true);
                    bottle.GasContainer?.AddGasMols("O2", draw, true);

                    canAvail -= draw;
                    filledThisTick += draw;
                    filledBottles++;
                }
            }

            bool filling = filledThisTick > Epsilon;
            if (filling)
            {
                if (!cabinet.HasCond(FillingCond)) cabinet.AddCondAmount(FillingCond, 1.0);
            }
            else
            {
                if (cabinet.HasCond(FillingCond)) cabinet.ZeroCondAmount(FillingCond);
            }

            if (Plugin.VerboseLogging.Value)
            {
                LogStatus(cabinet, powered, can != null ? 1 : 0, bottles.Count, canAvail, filling, filledBottles, filledThisTick);
            }
        }

        // Find the O2 Canister the player installed onto the cabinet's external socket tile. We read
        // it back at the "O2Supply" map point (which sits over the carved front-right tile) with the
        // vanilla TIsRTAO2Installed test - so any standard installed O2 Canister works, and the pump
        // never has to own a bespoke canister item. Mirrors EVA Locker XL's external-supply feed.
        private static CondOwner FindSupplyCan(CondOwner cabinet)
        {
            Ship ship = cabinet.ship;
            if (ship == null)
            {
                return null;
            }
            CondTrigger ct = ModData.Trigger(CanInstalledCT);
            if (ct == null)
            {
                return null;
            }
            _supplyBuf.Clear();
            ship.GetCOsAtWorldCoords1(cabinet.GetPos(SupplyPoint), ct, true, false, _supplyBuf);
            foreach (CondOwner co in _supplyBuf)
            {
                if (co != null && !co.bDestroyed && co.GasContainer != null
                    && Math.Max(0.0, co.GetCondAmount(MolO2)) > CanFloorMols)
                {
                    return co;
                }
            }
            return null;
        }

        private static void LogStatus(CondOwner cabinet, bool powered, int canCount, int bottleCount,
            double canAvail, bool filling, int filledBottles, double filledThisTick)
        {
            string reason;
            if (filling)
            {
                reason = $"FILLING {filledBottles} bottle(s) (+{filledThisTick:0.###} mol O2/tick)";
            }
            else if (!powered)
            {
                reason = "IDLE: no power / switched OFF (wire it to power and set the panel to AUTO or ON)";
            }
            else if (bottleCount == 0)
            {
                reason = "IDLE: no O2 Bottles loaded (drop empty O2 Bottles into the cabinet)";
            }
            else if (canCount == 0 || canAvail <= Epsilon)
            {
                reason = "IDLE: no oxygen source (install a standard O2 Canister onto the socket tile, or swap the empty one)";
            }
            else
            {
                reason = "IDLE: all loaded bottles are already at target";
            }

            string key = reason + $"|p={powered} cans={canCount} bottles={bottleCount}";
            if (!_lastStatus.TryGetValue(cabinet.strID, out string prev) || prev != key)
            {
                _lastStatus[cabinet.strID] = key;
                Plugin.Log.LogInfo($"[SafePump {cabinet.strID}] {reason} | canO2avail={canAvail:0.#} mol");
            }
        }
    }
}
