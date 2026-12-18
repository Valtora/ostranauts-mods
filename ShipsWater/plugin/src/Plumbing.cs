using System.Collections.Generic;

namespace ShipsWater
{
    // "Handwaved plumbing that sits under the deck." Every tick, water fixtures on each of the
    // player's ships (PlayerShips: every loaded ship the player owns, wherever the captain is) are
    // kept supplied from that ship's bulk water tanks (any IsVesselWater tank). Water is an
    // abstract StatLiqH2O quantity in litres (1 L = 1 kg), pulled tank -> fixture. Each ship's
    // network is that ship ONLY: every scan passes
    // bAllowDocked: false, because the docked-ship walk crosses into the entire station
    // complex (docking is mutual and GetAllDockedShips recurses), and our global toilet
    // override gives every ItmToilet01 in the game a cistern - with the docked walk on,
    // one tick at a large station quietly drained hundreds of litres of player water
    // into station toilets (v0.4.0-v0.5.0 bug).
    //
    // Fixture/vessel kinds:
    //   - The shower: no reservoir - each wash draws straight from the tanks (settled from a
    //     StatShowerPending pulse), banking the same volume as reclaimable waste.
    //   - The toilet: a small tank-fed cistern (its own StatLiqH2O, topped to capacity).
    //   - The tank fountains (the Small 1x1 and Medium 2x2, always) and the sink (only while Plumb Sink
    //     To Tanks is on, the default; off leaves the sink vanilla): dispense real LiquidWater items, kept
    //     stocked by minting from the tanks (vanilla dispense/drink then sees real water).
    //
    // The tank arithmetic (soft capacity cap, small-buffer/reserve split, buffer refill, priority
    // draw, waste deposit) lives in the game-free WaterMath so it can be unit-tested; here we only
    // wrap each CondOwner in a CoTank adapter and call it.
    //
    // Stations are on municipal mains instead: their fixtures are topped up for FREE (no
    // tank draw) while the player is docked. Vanilla already gives stations infinite
    // drinking water (station sinks are self-restocking Traders, which our sink condtrig
    // skips via its IsTraderNPC forbid), so the mains pass only keeps the toilet cisterns
    // we added from reading as dry, and stocks the two landing-zone stations that ship
    // plain non-Trader sinks. Foreign tanks and fountains are deliberately never filled -
    // that would be free tank water for the player.
    internal static class Plumbing
    {
        private const string LiqStat = "StatLiqH2O";
        private const string TankCT = "TIsWaterVesselInstalled";
        private const string WasteStat = "StatLiqH2OWaste";
        private const string WasteVesselCT = "TIsWasteVesselInstalled"; // installed waste-water tanks
        private const string FixtureCT = "TIsWaterFixtureInstalled"; // shower + toilet
        private const string SinkCT = "TIsSink01Installed";          // sink (real LiquidWater items); forbids IsTraderNPC
        // The Small (1x1) and Medium (2x2) tanks both double as drinking fountains. Two condtrigs
        // rather than one shared IsWaterFountain cond on both tanks: aStartingConds only apply to
        // NEWLY spawned instances, so a shared cond would never reach a Small tank already sitting
        // in someone's save and every existing fountain would stop dispensing on update.
        private static readonly string[] FountainCTs =
        {
            "TIsWaterTankSmallInstalled",
            "TIsWaterTankMediumInstalled",
        };
        private const string AnyTankCT = "TIsVesselWaterAny";        // installed or loose, for migration
        private const string WaterItemCT = "TIsWater";
        private const string TapWaterCT = "TIsShipsTapWater";        // only OUR auto-stocked servings (IsShipsTapWater)
        private const string ShowerReadyCond = "IsShowerReady";      // gates SeekShower via TIsShower01Ready
        private const string ShowerPendingCond = "StatShowerPending"; // wash-taken pulse, settled against tanks
        private const string ShowerInstalledCT = "TIsShower01Installed"; // installed shower, intact or damaged
        private const string HiddenInvCond = "IsHiddenInv";          // keeps an installed item off the inventory ground grid
        private const string ToiletInstalledCT = "TIsToilet01Installed"; // vanilla: IsToilet01 + IsInstalled
        private const string NotValidDropCond = "IsNotValidDrop";    // keeps drops and loot out of a container
        private const string SinkPlumbedCond = "IsSinkPlumbed";      // "Plumbed" tag on a tank-fed ship sink
        private const float DENSITY_H2O = 1000f;
        private const float Epsilon = WaterMath.Epsilon;
        // Stamped on each serving minted from the tanks with the litres it cost, so the drink return
        // (DrinkReturn) gives back a share of what was actually charged. Servings from the free station
        // mains, and any minted before the stamp existed, carry none and return a share of their mass.
        internal const string ChargedLitresCond = "StatShipsTapLitres";
        // One just-in-time serving. The drink AI (PledgeDrink.FindItem) needs at least one physical
        // LiquidWater target to walk to, so a dispenser can't sit truly empty - but it carries no
        // reservoir either: the single serving is minted from the tanks the moment the last one is
        // drunk, charged per unit, mirroring the shower's no-stockpile per-use draw. Bump only if
        // simultaneous empty-pocket crew are ever seen queueing on one dispenser.
        private const int DispenserServings = 1;
        private const string RecyclerCT = "TIsWaterRecyclerInstalled";

        // Last logged water-system census per ship (by registration), so LogCensus only emits on change.
        private static readonly Dictionary<string, string> _lastCensus = new Dictionary<string, string>();

        // Debug triggers ticked at the main menu (no player ship yet) queue here instead of
        // no-opping, and Run drains them on the first tick of the next gameplay session - so a
        // trigger always eventually acts, whenever the player happens to tick it.
        private static bool _pendingFill;
        private static bool _pendingClear;

        // The pre-v0.5.0 gas-sim strip (see the migration note in RunShip) only needs to run once per ship
        // per session, not every tick. It is the one scan that must descend into containers (a loose tank
        // can sit in cargo), so doing it every tick was a full deep-walk of the ship's inventory each
        // interval. Holds the registrations already migrated this session.
        private static readonly HashSet<string> _gasMigrationDone = new HashSet<string>();

        // Adapts a game CondOwner to the pure-math IWaterTank view. Capacity/IsSmall are snapshotted
        // once (config doesn't change mid-tick); Water reads/writes the live StatLiqH2O/StatLiqH2OWaste.
        // Shared with the Recycler, which runs the same WaterMath over the same tanks.
        internal sealed class CoTank : IWaterTank
        {
            private readonly CondOwner _co;
            private readonly string _stat;
            private readonly float _capacity;
            private readonly bool _isSmall;

            internal CoTank(CondOwner co, string stat)
            {
                _co = co;
                _stat = stat;
                _capacity = Balance.TankCapacity(co);
                _isSmall = co.HasCond("IsWaterTankSmall");
            }

            public float Water
            {
                get { return (float)_co.GetCondAmount(_stat); }
                set { _co.AddCondAmount(_stat, value - (float)_co.GetCondAmount(_stat)); }
            }

            public float Capacity { get { return _capacity; } }
            public bool IsSmall { get { return _isSmall; } }
        }

        // Every loaded ship the player owns gets its own pass on its own tanks (PlayerShips), wherever
        // the captain happens to be standing, then the stations docked to any of them, and the station
        // the captain is in, get mains. Each ship and the mains pass fail separately, so one ship that
        // throws (a claimed derelict with odd contents) cannot stall the others.
        public static void Run()
        {
            List<Ship> ships = PlayerShips.Loaded();
            Ship here = CrewSim.coPlayer != null ? CrewSim.coPlayer.ship : null;
            if (ships.Count == 0 && !IsMainsStation(here))
            {
                _lastCensus.Clear(); // re-log the census once on the next gameplay session
                _gasMigrationDone.Clear(); // re-run the one-time migration next session
                return;
            }

            // Deliver any debug trigger that was ticked before a player ship was loaded.
            if (ships.Count > 0 && _pendingFill)
            {
                _pendingFill = false;
                DebugFillAllWaterTanks();
            }
            if (ships.Count > 0 && _pendingClear)
            {
                _pendingClear = false;
                DebugClearAllWasteTanks();
            }

            CondTrigger tankCT = ModData.Trigger(TankCT);
            if (tankCT == null)
            {
                return;
            }
            foreach (Ship ship in ships)
            {
                try
                {
                    RunShip(ship, tankCT);
                }
                catch (System.Exception e)
                {
                    Plugin.Log.LogError("Plumbing tick failed on " + ship.strRegID + ": " + e);
                }
            }
            try
            {
                RunMains(ships, here);
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogError("Plumbing mains tick failed: " + e);
            }
        }

        // The game's own IsDockedWithAStation test, which decides what gets free mains water.
        private static bool IsMainsStation(Ship ship)
        {
            return ship != null && (ship.IsStation() || ship.IsSubStation());
        }

        // One player ship: its tanks feed its own fixtures and dispensers.
        private static void RunShip(Ship ship, CondTrigger tankCT)
        {
            // No tanks is NOT an early-out: the shower-ready flag below must still clear after the
            // last tank is removed, or a stale flag would keep offering showers the ship can't supply.
            // bSubObjects:false throughout - installed tanks/fixtures are top-level ship objects, so these
            // scans must not recurse into every container's contents (the deep walk that cost ~hundreds of
            // ms/tick, worst at stations where the docked loop repeated it across the whole complex).
            List<CondOwner> tankCOs = ship.GetICOs1(tankCT, false, false, true) ?? new List<CondOwner>();

            // Waste-water tanks (grey/black holding) on the player ship. Shower/toilet use drains into
            // these for later reclamation by a Water Recycler; empty list = no capture (used water is
            // simply lost, as it was before this system existed).
            CondTrigger wasteCT = ModData.Trigger(WasteVesselCT);
            List<CondOwner> wasteCOs = wasteCT != null
                ? (ship.GetICOs1(wasteCT, false, false, true) ?? new List<CondOwner>())
                : new List<CondOwner>();

            // Diagnostic census (Verbose Logging): a one-line summary of what the water system can
            // actually see - potable tanks and their fill/capacity, waste tanks and their fill, plus
            // recycler and fixture counts. Logged only when it changes, so installing/removing a tank
            // or a level crossing a rounded litre shows up, but a steady ship stays quiet. This is the
            // fastest way to spot a recycler with "no room"/"no waste" against a ship that has 0
            // potable tanks or 0 waste tanks visible to it.
            LogCensus(ship, tankCOs, wasteCOs);

            // 0) Migration: tanks from before v0.5.0 carried IsAirtight (copied from the canister
            //    template), which enrols them in the gas simulation and puts a bogus 0 K
            //    "Temperature (Gas)" row on their tooltip. Strip it once per tank, installed or loose.
            //    Once per session only (see _gasMigrationDone): this is the single scan that legitimately
            //    descends into containers (a loose tank can be in cargo), so running it every tick meant a
            //    full deep inventory walk each interval.
            CondTrigger anyTankCT = ModData.Trigger(AnyTankCT);
            if (anyTankCT != null && _gasMigrationDone.Add(ship.strRegID ?? ""))
            {
                List<CondOwner> allTanks = ship.GetICOs1(anyTankCT, true, false, true);
                if (allTanks != null)
                {
                    foreach (CondOwner tank in allTanks)
                    {
                        StripGasSim(tank);
                    }
                }
            }

            // 0') Migration: installed showers from before v0.16.5 lack IsHiddenInv, so the inventory
            //     window's ground grid (GUIInventoryWindow.FillGroundInventory) lists them and the player
            //     can drag an installed shower into a backpack. The data now ships the flag, but
            //     aStartingConds only reach newly spawned instances, so stamp it on any installed shower
            //     still missing it. Every tick rather than once per session: it only walks installed
            //     top-level items, and it catches a second owned ship the player boards mid-session.
            CondTrigger showerCT = ModData.Trigger(ShowerInstalledCT);
            if (showerCT != null)
            {
                List<CondOwner> showers = ship.GetICOs1(showerCT, false, false, true);
                if (showers != null)
                {
                    foreach (CondOwner shower in showers)
                    {
                        if (!shower.HasCond(HiddenInvCond))
                        {
                            shower.SetCondAmount(HiddenInvCond, 1.0);
                        }
                    }
                }
            }

            // 0'') Migration: Ostranauts 1.0.1.7 gave the toilet IsNotValidDrop, so dropped items and
            //      spawned loot stop landing in a container nobody can open. This mod's ItmToilet01
            //      override lacked it until v0.16.11, so a toilet spawned or installed from the override
            //      on 1.0.1.7 or later is missing it, and the game's own save patch only reaches saves
            //      older than 1.0.1.7. Stamped here for the same reason as the shower flag above.
            CondTrigger toiletCT = ModData.Trigger(ToiletInstalledCT);
            if (toiletCT != null)
            {
                List<CondOwner> toilets = ship.GetICOs1(toiletCT, false, false, true);
                if (toilets != null)
                {
                    foreach (CondOwner toilet in toilets)
                    {
                        if (!toilet.HasCond(NotValidDropCond))
                        {
                            toilet.SetCondAmount(NotValidDropCond, 1.0);
                        }
                    }
                }
            }

            // Wrap the tanks so the pure WaterMath algorithms can operate on them.
            List<IWaterTank> waterTanks = new List<IWaterTank>(tankCOs.Count);
            foreach (CondOwner co in tankCOs)
            {
                waterTanks.Add(new CoTank(co, LiqStat));
            }
            List<IWaterTank> wasteTanks = new List<IWaterTank>(wasteCOs.Count);
            foreach (CondOwner co in wasteCOs)
            {
                wasteTanks.Add(new CoTank(co, WasteStat));
            }

            // 0a) No resize step. Capacity is a soft cap (see WaterMath): a tank left holding more than
            //     a lowered capacity keeps its water, is drawn from as usual, and takes in nothing more
            //     until use brings it under the cap. Until the balance pass this clamped every tank down
            //     to its capacity each tick, so a slider dragged down, or Reset, destroyed the excess.

            // 0b) Small tank = a visible "reservoir" buffer; the Large (and any other) tanks are the
            //     bulk reserve. Top the small tanks up from the reserve at the START of the tick, then
            //     draw small-first for the rest of the tick. So a wash/flush/drink dips a small tank
            //     right away and it refills from the reserve on the NEXT tick (~one plumbing interval,
            //     2-3 s, later) - the player watches the reservoir drop and top back up, instead of the
            //     draw invisibly hitting the big tank. Lone-small / lone-large both degrade gracefully.
            List<IWaterTank> smallTanks = new List<IWaterTank>();
            List<IWaterTank> reserveTanks = new List<IWaterTank>();
            WaterMath.Partition(waterTanks, smallTanks, reserveTanks);
            WaterMath.RefillBuffers(smallTanks, reserveTanks);
            List<IWaterTank> tanks = new List<IWaterTank>(waterTanks.Count);
            tanks.AddRange(smallTanks);
            tanks.AddRange(reserveTanks);

            CondTrigger fixCT = ModData.Trigger(FixtureCT);
            CondTrigger sinkCT = ModData.Trigger(SinkCT);
            CondTrigger waterCT = ModData.Trigger(WaterItemCT);
            CondTrigger tapWaterCT = ModData.Trigger(TapWaterCT);

            // 1) Water fixtures: the shower settles per-wash straight from the tanks (no reservoir),
            //    the toilet keeps a tank-fed cistern.
            if (fixCT != null)
            {
                List<CondOwner> fixtures = ship.GetICOs1(fixCT, false, false, true);
                if (fixtures != null)
                {
                    foreach (CondOwner fix in fixtures)
                    {
                        if (fix.HasCond("IsShower01"))
                        {
                            SettleShower(fix, tanks, wasteTanks);
                        }
                        else
                        {
                            TopUpFixture(fix, tanks, wasteTanks);
                        }
                    }
                }
            }

            // 2) Dispensers. The tank fountains always dispense; the sink only while Plumb Sink To
            //    Tanks is on (the default). Each holds a single ready LiquidWater serving minted from
            //    the tanks on demand, so vanilla drinking/dispensing just works. When the sink is off we
            //    clear only OUR own tagged serving (tapWaterCT), so we stop auto-stocking it without
            //    touching water the player poured in by hand, the sink's own vanilla reservoir, or any
            //    other liquid it holds.
            if (sinkCT != null)
            {
                List<CondOwner> sinks = ship.GetICOs1(sinkCT, false, false, true);
                if (sinks != null)
                {
                    bool allowSink = Plugin.AllowSinkDrinking.Value;
                    foreach (CondOwner sink in sinks)
                    {
                        MarkSinkPlumbed(sink, allowSink);
                        if (allowSink)
                        {
                            StockDispenser(sink, waterCT, tanks);
                        }
                        else
                        {
                            DrainDispenser(sink, tapWaterCT);
                        }
                    }
                }
            }
            foreach (string ctName in FountainCTs)
            {
                CondTrigger fountainCT = ModData.Trigger(ctName);
                if (fountainCT == null)
                {
                    continue;
                }
                List<CondOwner> fountains = ship.GetICOs1(fountainCT, false, false, true);
                if (fountains == null)
                {
                    continue;
                }
                foreach (CondOwner fountain in fountains)
                {
                    EnsureFountainUsePoint(fountain, CrewSim.coPlayer);
                    StockDispenser(fountain, waterCT, tanks);
                }
            }
        }

        // 3) Municipal mains: while docked at a station, every station module in the complex
        //    (IsStation/IsSubStation - the game's own IsDockedWithAStation test) gets its water
        //    fixtures held at capacity and its plain sinks stocked, for free. NPC ships docked at
        //    the same station are NOT stations and stay untouched, exactly like vanilla. Once per tick
        //    across every player ship's docked complex, plus the complex the captain is standing in,
        //    module included (GetAllDockedShips leaves out the ship it is called on), which covers a
        //    transit trip that left the player's ship unloaded. Two owned ships at one station stock it
        //    once, and a player ship never gets the free pass.
        private static void RunMains(List<Ship> playerShips, Ship here)
        {
            HashSet<Ship> stations = new HashSet<Ship>();
            foreach (Ship ship in playerShips)
            {
                AddMainsStations(ship.GetAllDockedShips(), stations);
            }
            if (IsMainsStation(here))
            {
                stations.Add(here);
                AddMainsStations(here.GetAllDockedShips(), stations);
            }
            stations.ExceptWith(playerShips);
            if (stations.Count == 0)
            {
                return;
            }

            CondTrigger fixCT = ModData.Trigger(FixtureCT);
            CondTrigger sinkCT = ModData.Trigger(SinkCT);
            CondTrigger waterCT = ModData.Trigger(WaterItemCT);
            foreach (Ship other in stations)
            {
                if (fixCT != null)
                {
                    List<CondOwner> fixtures = other.GetICOs1(fixCT, false, false, true);
                    if (fixtures != null)
                    {
                        foreach (CondOwner fix in fixtures)
                        {
                            TopUpFixture(fix, null, null); // null tanks = mains-fed, free; no waste capture
                        }
                    }
                }
                if (sinkCT != null)
                {
                    List<CondOwner> sinks = other.GetICOs1(sinkCT, false, false, true);
                    if (sinks != null)
                    {
                        foreach (CondOwner sink in sinks)
                        {
                            StockDispenser(sink, waterCT, null); // mains-fed, free
                        }
                    }
                }
            }
        }

        // Debug trigger (config-manager checkbox): instantly top every installed potable water tank
        // on the player's ships to its configured capacity. Same ships and scan as Run(). A tank
        // already at or over its capacity is left as it is (soft cap: never lowered here).
        // With no player ship loaded (main menu, loading, a transit trip) the request queues and Run
        // delivers it.
        public static void DebugFillAllWaterTanks()
        {
            if (!ModData.Loaded)
            {
                Plugin.Log.LogWarning("[Debug] Fill All Water Tanks: ignored, the Ship's Water data pack is not loaded.");
                return;
            }
            List<Ship> ships = PlayerShips.Loaded();
            if (ships.Count == 0)
            {
                _pendingFill = true;
                Plugin.Log.LogInfo("[Debug] Fill All Water Tanks: no player ship loaded; queued - it will run as soon as one is.");
                return;
            }
            CondTrigger tankCT = ModData.Trigger(TankCT);
            List<CondOwner> tankCOs = InstalledOn(ships, tankCT);
            if (tankCOs.Count == 0)
            {
                Plugin.Log.LogInfo("[Debug] Fill All Water Tanks: no installed water tanks found.");
                return;
            }
            float added = 0f;
            foreach (CondOwner tank in tankCOs)
            {
                float capacity = Balance.TankCapacity(tank);
                float have = (float)tank.GetCondAmount(LiqStat);
                if (capacity - have > Epsilon)
                {
                    tank.AddCondAmount(LiqStat, capacity - have);
                    added += capacity - have;
                }
            }
            Plugin.Log.LogInfo($"[Debug] Filled {tankCOs.Count} water tank(s) to capacity (+{added:0.0} L).");
        }

        // Debug trigger (config-manager checkbox): instantly empty every installed waste water tank
        // on the player's ships. Same ships and scan as Run().
        // With no player ship loaded (main menu, loading, a transit trip) the request queues and Run
        // delivers it.
        public static void DebugClearAllWasteTanks()
        {
            if (!ModData.Loaded)
            {
                Plugin.Log.LogWarning("[Debug] Clear All Waste Tanks: ignored, the Ship's Water data pack is not loaded.");
                return;
            }
            List<Ship> ships = PlayerShips.Loaded();
            if (ships.Count == 0)
            {
                _pendingClear = true;
                Plugin.Log.LogInfo("[Debug] Clear All Waste Tanks: no player ship loaded; queued - it will run as soon as one is.");
                return;
            }
            CondTrigger wasteCT = ModData.Trigger(WasteVesselCT);
            List<CondOwner> wasteCOs = InstalledOn(ships, wasteCT);
            if (wasteCOs.Count == 0)
            {
                Plugin.Log.LogInfo("[Debug] Clear All Waste Tanks: no installed waste tanks found.");
                return;
            }
            float dumped = 0f;
            foreach (CondOwner tank in wasteCOs)
            {
                float have = (float)tank.GetCondAmount(WasteStat);
                if (have > 0f)
                {
                    tank.ZeroCondAmount(WasteStat);
                    dumped += have;
                }
            }
            Plugin.Log.LogInfo($"[Debug] Cleared {wasteCOs.Count} waste tank(s) ({dumped:0.0} L of waste dumped).");
        }

        private static void AddMainsStations(IReadOnlyList<Ship> docked, HashSet<Ship> stations)
        {
            if (docked == null)
            {
                return;
            }
            foreach (Ship other in docked)
            {
                if (IsMainsStation(other))
                {
                    stations.Add(other);
                }
            }
        }

        // Installed top-level objects matching ct across several ships (empty when ct is null).
        private static List<CondOwner> InstalledOn(List<Ship> ships, CondTrigger ct)
        {
            List<CondOwner> found = new List<CondOwner>();
            if (ct == null)
            {
                return found;
            }
            foreach (Ship ship in ships)
            {
                List<CondOwner> cos = ship.GetICOs1(ct, false, false, true);
                if (cos != null)
                {
                    found.AddRange(cos);
                }
            }
            return found;
        }

        // Top a cistern fixture (the toilet) up to its capacity from the tanks. tanks == null means
        // mains-fed: the water is created for free instead of drawn from the player's tanks. The
        // cistern starts full (see the toilet override), so a top-up draw only ever equals genuine
        // flush usage, never an initial fill - and that same volume is banked as reclaimable waste.
        private static void TopUpFixture(CondOwner fix, IReadOnlyList<IWaterTank> tanks, IReadOnlyList<IWaterTank> wasteTanks)
        {
            float capacity = (float)fix.GetCondAmount("StatVolume") * DENSITY_H2O;
            float need = capacity - (float)fix.GetCondAmount(LiqStat);
            if (need > Epsilon)
            {
                if (tanks == null)
                {
                    fix.AddCondAmount(LiqStat, need);
                }
                else if (tanks.Count > 0)
                {
                    float drawn = WaterMath.Draw(tanks, need);
                    if (drawn > 0f)
                    {
                        fix.AddCondAmount(LiqStat, drawn);
                        WaterMath.Deposit(wasteTanks, drawn);
                    }
                }
            }
        }

        // The shower carries no reservoir. Each completed wash bumps a StatShowerPending pulse (see
        // CTShowerConsumeWater -> TUpShowerPending); here we settle that pulse straight against the
        // ship's tanks - draw the wash's litres, bank the same volume as reclaimable waste - and keep
        // IsShowerReady matching "a tank holds at least one full wash". Plumbed-only: no reservoir to
        // hand-fill, and no tanks means no shower.
        private static void SettleShower(CondOwner shower, IReadOnlyList<IWaterTank> tanks, IReadOnlyList<IWaterTank> wasteTanks)
        {
            // Migration: showers installed before the reservoir was removed carry a leftover 50 L
            // StatLiqH2O. Drain it once so the tooltip stops showing a phantom water store.
            if (shower.HasCond(LiqStat) && (float)shower.GetCondAmount(LiqStat) > 0f)
            {
                shower.ZeroCondAmount(LiqStat);
            }

            float wash = Balance.ShowerLitres();
            float pending = (float)shower.GetCondAmount(ShowerPendingCond);
            if (pending > Epsilon && tanks != null && tanks.Count > 0)
            {
                float drawn = WaterMath.Draw(tanks, pending * wash);
                if (drawn > 0f)
                {
                    WaterMath.Deposit(wasteTanks, drawn);
                }
                shower.ZeroCondAmount(ShowerPendingCond);
            }

            bool ready = tanks != null && WaterMath.Total(tanks) >= wash;
            bool marked = shower.HasCond(ShowerReadyCond);
            if (ready && !marked)
            {
                shower.AddCondAmount(ShowerReadyCond, 1.0);
            }
            else if (!ready && marked)
            {
                shower.ZeroCondAmount(ShowerReadyCond);
            }
        }

        // An installed water tank doubles as a drinking fountain: its dispensed LiquidWater is drunk
        // via SeekDrink, which - like the manual Drink - stands on the fountain's "use" tile at range
        // 0 (fTargetPointRange 0). The core sink guarantees that tile is walkable through its install
        // socket (TILWall behind + TILFloor in front); the tank's socket only requires floor tiles
        // under itself, so it can be installed with its authored "use" tile against a wall or
        // obstruction - leaving the dispensed water unreachable and the fountain preference dead with
        // no error (the tap census reads shipTapped=1 reachable=0). Repoint the "use" tile to a
        // walkable neighbouring tile whenever the current one is not walkable, so an already-placed
        // fountain becomes drinkable in place without reinstalling. Idempotent: once the "use" tile is
        // walkable the next tick early-outs. Sinks are left alone (their socket already guarantees it).
        private static void EnsureFountainUsePoint(CondOwner fountain, CondOwner coRef)
        {
            if (fountain == null || fountain.tf == null || fountain.ship == null
                || coRef == null || fountain.mapPoints == null)
            {
                return;
            }
            UnityEngine.Vector2 cur = fountain.GetPos("use");
            Tile curTile = fountain.ship.GetTileAtWorldCoords1(cur.x, cur.y, true);
            if (curTile != null && curTile.IsWalkable(coRef, new PathResult()))
            {
                return; // authored "use" tile is walkable; leave it untouched
            }

            UnityEngine.Vector3 pos = fountain.tf.position;
            foreach (UnityEngine.Vector2 d in NeighbourOffsets(FootprintEdge(fountain)))
            {
                Tile t = fountain.ship.GetTileAtWorldCoords1(pos.x + d.x, pos.y + d.y, true);
                if (t != null && t.IsWalkable(coRef, new PathResult()))
                {
                    fountain.mapPoints["use"] = LocalUseOffset(fountain, d.x, d.y);
                    return;
                }
            }
            // Boxed in on every side: nothing walkable to point at, leave the authored offset.
        }

        // Footprint edge in tiles for a fountain-capable tank. Only the two tank sizes that dispense
        // can reach here, so a cond lookup beats parsing the item def's socket grid.
        private static int FootprintEdge(CondOwner fountain)
        {
            return fountain.HasCond("IsWaterTankMedium") ? 2 : 1;
        }

        // Centres of the tiles immediately outside a size x size footprint, in world units relative to
        // the object's transform, south first to keep the authored feel where possible.
        //
        // An odd footprint is centred ON a tile, so its neighbours are a clean +/-1 on one axis. An even
        // one is centred on a tile CORNER, so the neighbour centres sit at +/-(size/2 + 0.5) on one axis
        // and +/-0.5 on the other - two candidates per side, four sides. Probing +/-1 on a 2x2 (what the
        // 1x1-only version did) lands on the midpoint of the footprint's own edge, i.e. inside the tank.
        private static IEnumerable<UnityEngine.Vector2> NeighbourOffsets(int size)
        {
            float far = size / 2f + 0.5f;
            if (size % 2 == 1)
            {
                yield return new UnityEngine.Vector2(0f, -far);
                yield return new UnityEngine.Vector2(0f, far);
                yield return new UnityEngine.Vector2(far, 0f);
                yield return new UnityEngine.Vector2(-far, 0f);
                yield break;
            }
            float[] lateral = { -0.5f, 0.5f };
            foreach (float l in lateral) { yield return new UnityEngine.Vector2(l, -far); }
            foreach (float l in lateral) { yield return new UnityEngine.Vector2(l, far); }
            foreach (float l in lateral) { yield return new UnityEngine.Vector2(far, l); }
            foreach (float l in lateral) { yield return new UnityEngine.Vector2(-far, l); }
        }

        // Convert a world offset (dx,dy in tiles) into the local "use" mapPoint offset (pixels, 16 =
        // one tile) that GetPos rotates back to that world offset for the fountain's current facing.
        // GetPos computes worldOffset = (1/16)*Rot(theta)*value, so value = 16*Rot(-theta)*(dx,dy).
        private static UnityEngine.Vector2 LocalUseOffset(CondOwner fountain, float dx, float dy)
        {
            UnityEngine.Vector3 right = fountain.tf.right; // unit vector: the fountain's local +x in world
            float rx = right.x, ry = right.y;
            float vx = 16f * (rx * dx + ry * dy);
            float vy = 16f * (-ry * dx + rx * dy);
            return new UnityEngine.Vector2(vx, vy);
        }

        // Keep a dispenser holding a single ready LiquidWater serving (see DispenserServings) - minted
        // just-in-time from the tanks when the last one is drunk, with no reservoir. tanks == null means
        // mains-fed: the serving is minted for free instead of drawn from the player's tanks. Each
        // serving costs Water Per Drink (Balance.DrinkLitres, at least the item's own 0.25 L), read live.
        private static void StockDispenser(CondOwner dispenser, CondTrigger waterCT, IReadOnlyList<IWaterTank> tanks)
        {
            List<CondOwner> contents = waterCT != null ? dispenser.GetCOsSafe(false, waterCT) : dispenser.GetCOsSafe(false);
            int have = contents?.Count ?? 0;
            if (have >= DispenserServings)
            {
                return;
            }
            float serving = Balance.DrinkLitres();
            for (int i = have; i < DispenserServings; i++)
            {
                if (tanks != null && WaterMath.Total(tanks) < serving)
                {
                    break;
                }
                CondOwner water = DataHandler.GetCondOwner("LiquidWater");
                if (water == null)
                {
                    break;
                }
                // Mark it as tap water so the drink AI prefers it over stored/pocket water (DrinkPatch).
                water.AddCondAmount("IsShipsTapWater", 1.0);
                CondOwner leftover = dispenser.AddCO(water, false, true, true);
                if (leftover != null)
                {
                    // Couldn't place the serving: the container has no free cell. The real case is a
                    // "bar" sink topped off with a NON-water liquid (wine/vodka) - liquids we filter out
                    // of 'have', so 'have' reads 0 and we retry forever. Draw NOTHING (the old order drew
                    // here first and bled a serving from the tanks into nowhere every tick - the "tanks drain
                    // into nothingness" bug) and destroy the un-placed serving. GetCondOwner spawns a real
                    // GameObject registered in DataHandler.mapCOs, so dropping it un-destroyed also leaked
                    // an object + a dict entry every tick. Leaves the sink's non-water contents untouched.
                    leftover.Destroy();
                    break; // dispenser is full
                }
                if (tanks != null)
                {
                    float drawn = WaterMath.Draw(tanks, serving);
                    if (drawn > 0f)
                    {
                        water.SetCondAmount(ChargedLitresCond, drawn);
                    }
                }
            }
        }

        // Bank litres of waste water in a ship's installed waste tanks, in scan order, overflow lost.
        // A waste tank at or over its capacity takes nothing (WaterMath.Deposit). Used by the drink
        // return; returns what fit. No waste tank means nothing is banked, as with the
        // shower and toilet. Fills down to a tiny remainder because one drink's share can be well
        // under WaterMath.Epsilon at a low return setting.
        internal static float DepositWaste(Ship ship, float litres)
        {
            if (ship == null || !(litres > 0f))
            {
                return 0f;
            }
            CondTrigger wasteCT = ModData.Trigger(WasteVesselCT);
            if (wasteCT == null)
            {
                return 0f;
            }
            List<CondOwner> wasteCOs = ship.GetICOs1(wasteCT, false, false, true);
            if (wasteCOs == null || wasteCOs.Count == 0)
            {
                return 0f;
            }
            List<IWaterTank> tanks = new List<IWaterTank>(wasteCOs.Count);
            foreach (CondOwner co in wasteCOs)
            {
                tanks.Add(new CoTank(co, WasteStat));
            }
            return WaterMath.Deposit(tanks, litres, WaterMath.TinyLitres);
        }

        // Keep a ship sink's "Plumbed" tag in step with the sink setting, so a player can see at a glance
        // whether it is tank-fed (a sink has no IsWaterFixture tag: that cond would route it into the
        // toilet-cistern pass). Not bPersists, so ModeSwitch leaves it behind when the sink is
        // uninstalled. Station sinks are mains-fed and never tagged.
        private static void MarkSinkPlumbed(CondOwner sink, bool plumbed)
        {
            bool marked = sink.HasCond(SinkPlumbedCond);
            if (plumbed && !marked)
            {
                sink.AddCondAmount(SinkPlumbedCond, 1.0);
            }
            else if (!plumbed && marked)
            {
                sink.ZeroCondAmount(SinkPlumbedCond);
            }
        }

        // Clear a sink of ONLY the mod's own auto-stocked serving (tagged IsShipsTapWater, matched by
        // tapWaterCT), used when Plumb Sink To Tanks is off so we stop auto-stocking it. A residual
        // serving only ever exists right after a live toggle-off; its one drink is dropped, not refunded -
        // negligible, and refunding would let repeated toggling churn tank water. Water the player poured
        // in by hand (untagged) and any non-water liquid the sink holds (wine/vodka in a "bar" sink) are
        // deliberately left untouched. Mirrors the uninstall patch's RemoveCO+Destroy.
        private static void DrainDispenser(CondOwner dispenser, CondTrigger tapWaterCT)
        {
            if (dispenser == null || tapWaterCT == null)
            {
                return;
            }
            List<CondOwner> contents = dispenser.GetCOsSafe(true, tapWaterCT);
            if (contents == null)
            {
                return;
            }
            foreach (CondOwner unit in contents)
            {
                if (unit == null)
                {
                    continue;
                }
                dispenser.RemoveCO(unit);
                unit.Destroy();
            }
        }

        // Emit a one-line water-system census, but only when it changes since the last tick (so a
        // steady ship stays quiet). Reports potable tanks (count, total/capacity litres), waste tanks
        // (count, total/capacity), and recycler + fixture counts - the ground truth for diagnosing a
        // recycler that reports "no room" or "no waste" (potable=0 or waste=0 tells you instantly).
        // An over-full tank (a capacity lowered below what it holds) reads as more litres than
        // capacity, for example 100/75L, which is the true state under the soft cap.
        private static void LogCensus(Ship ship, List<CondOwner> potable, List<CondOwner> waste)
        {
            if (!Plugin.VerboseLogging.Value)
            {
                return;
            }
            float pWater = 0f, pCap = 0f;
            foreach (CondOwner t in potable)
            {
                pWater += (float)t.GetCondAmount(LiqStat);
                pCap += Balance.TankCapacity(t);
            }
            float wWater = 0f, wCap = 0f;
            foreach (CondOwner t in waste)
            {
                wWater += (float)t.GetCondAmount(WasteStat);
                wCap += Balance.TankCapacity(t);
            }
            int recyclers = CountInstalled(ship, RecyclerCT);
            int fixtures = CountInstalled(ship, FixtureCT);
            int fountains = 0;
            foreach (string ctName in FountainCTs)
            {
                fountains += CountInstalled(ship, ctName);
            }
            int sinks = CountInstalled(ship, SinkCT);
            // Note: the count of tagged tap-water servings is deliberately NOT in this always-on census -
            // it toggles every time a fountain serving is drunk and re-minted, which would churn this line
            // on every drink. The Drink AI Debug census (shipTapped) reports it on demand instead.
            string census = $"potable={potable.Count}({pWater:0}/{pCap:0}L) waste={waste.Count}({wWater:0}/{wCap:0}L) recyclers={recyclers} fixtures={fixtures} fountains={fountains} sinks={sinks}";
            string key = ship.strRegID ?? "";
            if (!_lastCensus.TryGetValue(key, out string last) || census != last)
            {
                _lastCensus[key] = census;
                Plugin.Log.LogInfo("[Plumbing] water system (" + key + "): " + census);
            }
        }

        private static int CountInstalled(Ship ship, string ctName)
        {
            CondTrigger ct = ModData.Trigger(ctName);
            if (ct == null)
            {
                return 0;
            }
            List<CondOwner> found = ship.GetICOs1(ct, false, false, true);
            return found?.Count ?? 0;
        }

        // Undo the pre-v0.5.0 gas-simulation enrolment on a tank (see the migration note in Run).
        private static void StripGasSim(CondOwner co)
        {
            if (co == null)
            {
                return;
            }
            if (co.HasCond("IsAirtight"))
            {
                co.ZeroCondAmount("IsAirtight");
            }
            if (co.HasCond("StatGasTemp"))
            {
                co.ZeroCondAmount("StatGasTemp");
            }
            GasContainer gas = co.GetComponent<GasContainer>();
            if (gas != null)
            {
                UnityEngine.Object.Destroy(gas);
            }
        }
    }
}
