using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Ostranauts.Trading;
using UnityEngine.UI;

namespace ShipsWater
{
    // Reactivates the refuel kiosk's cut "Blackwater" service as working Potable Water.
    //
    // The devs left GUIStationRefuel's rowLifeBlack fully wired into the panel's subtotals, totals,
    // and ledger - but SetupFields initialises it with on-board = 0 and max = 0 (so the slider is
    // dead) and OnSubmit never deposits it anywhere. They even left an unused DENSITY_H2O = 1000f
    // constant in the class. We finish the job:
    //   - SetupFields postfix: repopulate the row from the ship's installed water tanks so the
    //     slider becomes live (current fill -> total capacity), priced per litre.
    //   - OnSubmit postfix: once the water's ledger line is booked, deposit the purchased litres into
    //     those tanks (Ledger.AddLI prefix records the line).
    //   - OnSubmit prefix and GUIStationRow.OnSliderChanged postfix: the water row only ever buys,
    //     and float rounding at the fill level is never booked or shown.
    internal static class KioskPatch
    {
        private const string LiqStat = "StatLiqH2O";
        private const string TankCT = "TIsWaterVesselInstalled";
        // Station's potable-water supply, matching the other fluids (O2/N2/RCS/Heavy Water) so a
        // trading station always has water to sell. Shown in the "Inventory" column; re-set every
        // SetupFields, and zeroed in the endgame's empty universe exactly as the game zeroes the
        // rest (see SetupFields below).
        private const float STATION_WATER_INV = 568221.6f;

        private static List<CondOwner> Tanks(Ship ship)
        {
            CondTrigger ct = ModData.Trigger(TankCT);
            // A null trigger would match every object on the ship (Ship.GetCOs visits everything when
            // it has no trigger to test), so no tank trigger means no tanks.
            if (ship == null || ct == null)
            {
                return new List<CondOwner>();
            }
            // bSubObjects:false - installed tanks are top-level; avoids a deep ship/station container walk
            // each time the refuel panel opens or a sale completes.
            return ship.GetICOs1(ct, false, false, true) ?? new List<CondOwner>();
        }

        private static List<IWaterTank> Wrap(List<CondOwner> cos)
        {
            List<IWaterTank> tanks = new List<IWaterTank>(cos.Count);
            foreach (CondOwner co in cos)
            {
                tanks.Add(new Plumbing.CoTank(co, LiqStat));
            }
            return tanks;
        }

        // Price per kg, from Kiosk > Water Price Source (WaterMath.ChooseWaterPrice has the rule).
        //   GasPrices (default): the game's own H2O valuation (GasPrices, 5.6 in vanilla) times Water
        //     Price Multiplier, so a core rebalance or a GasPrices mod re-prices water automatically.
        //   Market: the cargo market's price for Market Water Collection (AnyWater) at the station
        //     hosting the kiosk, per kg, times Market Water Price Multiplier, so an economy mod that
        //     prices goods through the cargo market prices kiosk water too. Any missing piece, or a
        //     price that is not a finite number above 0, falls back to the GasPrices price.
        // Every setting is read here, on each SetupFields, so a change applies the next time the
        // panel is filled.
        internal static WaterMath.WaterPrice WaterPrice(CondOwner kiosk)
        {
            WaterPriceSource source = Plugin.WaterPriceSource.Value;
            string collection = (Plugin.MarketWaterCollection.Value ?? string.Empty).Trim();
            Ship station = kiosk?.ship;

            var reading = new WaterMath.MarketReading();
            bool readFailed = false;
            if (source == WaterPriceSource.Market)
            {
                try
                {
                    reading = ReadMarket(station, collection);
                }
                catch (Exception e)
                {
                    readFailed = true;
                    LogMarketFault(e);
                }
            }

            WaterMath.WaterPrice price = WaterMath.ChooseWaterPrice(source, GasContainer.GetGasPrice("H2O"),
                Plugin.WaterPriceMultiplier.Value, reading, Plugin.MarketWaterPriceMultiplier.Value);
            if (readFailed)
            {
                price.Fallback = WaterMath.MarketFallback.ReadFailed;
            }
            LogPrice(source, station?.strRegID, collection, price);
            return price;
        }

        // Every game call of market mode, in a method of its own so a game build without one of these
        // members fails here, when this method is compiled, inside the caller's try. NoInlining keeps
        // the JIT from folding it into WaterPrice, which would move that failure out of the try.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WaterMath.MarketReading ReadMarket(Ship station, string collection)
        {
            var r = new WaterMath.MarketReading();
            if (station == null || string.IsNullOrEmpty(station.strRegID))
            {
                return r;
            }
            r.HasStation = true;

            ShipMarket market = MarketManager.GetShipMarket(station.strRegID);
            if (market == null)
            {
                return r;
            }
            r.HasMarket = true;

            DataCoCollection coll = string.IsNullOrEmpty(collection) ? null : DataHandler.GetDataCoCollection(collection);
            if (coll == null)
            {
                return r;
            }
            r.HasCollection = true;

            // GetPriceModifierForCategory returns 1 for a collection the station does not trade, so the
            // key is checked first.
            Dictionary<string, float> modifiers = market.PriceModifiers;
            if (modifiers == null || !modifiers.ContainsKey(collection))
            {
                return r;
            }
            r.HasStationPrice = true;
            r.Modifier = market.GetPriceModifierForCategory(collection);
            r.AveragePrice = coll.GetAveragePrice();
            r.AverageMass = coll.GetAverageMass();
            return r;
        }

        private static bool _marketFaultLogged;
        private static string _lastPriceLog;

        private static void LogMarketFault(Exception e)
        {
            if (_marketFaultLogged)
            {
                return;
            }
            _marketFaultLogged = true;
            bool missing = e is MissingMemberException || e is TypeLoadException;
            Plugin.Log.LogWarning((missing
                    ? "Kiosk water price: this game build lacks part of the cargo market code Water Price Source = Market reads. "
                    : "Kiosk water price: reading the cargo market failed. ")
                + "The kiosk uses the GasPrices price instead, and this is logged once a session: " + e);
        }

        // One line each time the price outcome changes (source, station, price or fallback reason), so
        // the panel's refresh after every sale and reopening at the same station add nothing.
        private static void LogPrice(WaterPriceSource source, string station, string collection, WaterMath.WaterPrice price)
        {
            string where = string.IsNullOrEmpty(station) ? "no station" : station;
            string line;
            if (price.FromMarket)
            {
                line = $"Kiosk water price at {where}: {price.PerKg:0.##} cr/kg from the {collection} cargo market "
                    + $"(x{WaterMath.MarketPriceFactor(Plugin.MarketWaterPriceMultiplier.Value)}).";
            }
            else if (source == WaterPriceSource.Market)
            {
                line = $"Kiosk water price at {where}: {price.PerKg:0.##} cr/kg from GasPrices (x{Plugin.WaterPriceMultiplier.Value}), "
                    + $"because {WaterMath.Describe(price.Fallback, collection)}; Water Price Source is Market.";
            }
            else
            {
                line = $"Kiosk water price at {where}: {price.PerKg:0.##} cr/kg from GasPrices (x{Plugin.WaterPriceMultiplier.Value}).";
            }
            if (line == _lastPriceLog)
            {
                return;
            }
            _lastPriceLog = line;
            Plugin.Log.LogInfo(line);
        }

        // Fill the (formerly dead) water row from installed tanks after the original builds the panel.
        [HarmonyPatch(typeof(GUIStationRefuel), "SetupFields")]
        internal static class Patch_SetupFields
        {
            private static void Postfix(GUIStationRefuel __instance)
            {
                if (!ModData.Loaded)
                {
                    return;
                }
                try
                {
                    Traverse t = Traverse.Create(__instance);
                    Ship ship = t.Field("ship").GetValue<Ship>();
                    GUIStationRow row = t.Field("rowLifeBlack").GetValue<GUIStationRow>();
                    if (row == null)
                    {
                        return;
                    }

                    // On board is the real water held. The ceiling counts an over-full tank (a capacity
                    // lowered below what it holds) at what it holds, so the slider offers exactly the
                    // free room in the other tanks. Summing raw capacities instead would let the
                    // over-full tank's excess eat into that room, and GUIStationRow.Init hides the
                    // slider altogether once on board exceeds the ceiling.
                    List<IWaterTank> tanks = Wrap(Tanks(ship));
                    float current = WaterMath.Total(tanks);
                    float max = WaterMath.FillCeiling(tanks);

                    // The endgame's empty universe has no station selling anything: the game
                    // initialises every other fluid row with no inventory and a zero ceiling, which
                    // leaves the slider dead while still showing what is aboard. Match that, or water
                    // is the one service still trading after everyone has gone.
                    if (Endgame.IsEmptyUniverse)
                    {
                        max = 0f;
                    }

                    // Pass the game's own UpdateFields as the slider callback so the running totals
                    // refresh as the player drags, exactly like the fuel rows.
                    Action onChange = () => Traverse.Create(__instance).Method("UpdateFields").GetValue();
                    // The station hosting the kiosk is COSelf.ship; the private ship field read above
                    // is the docked vessel, which has no market. The label says when the cargo market
                    // set the price; a fallback shows the plain label, as GasPrices does. At 26
                    // characters it is shorter than labels the base game puts in this column, such as
                    // this row's own "Blackwater Pumping (t) - Out of Order".
                    WaterMath.WaterPrice price = WaterPrice(__instance.COSelf);

                    // The game's own Init of this row, just before this postfix, had no ceiling, so it
                    // left the slider with maxValue 0. Init sets the slider's value before its
                    // maxValue, and Unity clamps the value to the old range, so the handle always sat
                    // at the far left: after a fill it jumped back from full to empty, and snapped to
                    // the fill level on the first touch. Restoring the range first lets Init place it.
                    Slider slider = Traverse.Create(row).Field("slider").GetValue<Slider>();
                    if (slider != null)
                    {
                        slider.maxValue = 1f;
                    }

                    // Set before Init, because placing the handle runs OnSliderChanged, whose
                    // rounding Patch_RowSliderChanged clears on this row only.
                    _waterRow = row;
                    row.Init(price.FromMarket ? "Potable Water (kg, market)" : "Potable Water (kg)", price.PerKg,
                        Endgame.IsEmptyUniverse ? 0f : STATION_WATER_INV, 0f, current, max, 0f, onChange);
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError("Kiosk water-row setup failed: " + e);
                }
            }
        }

        // The water row of the panel SetupFields last filled, so the slider patch can act on that
        // one row of the many GUIStationRows the panel holds.
        private static GUIStationRow _waterRow;

        // Deposit the purchased water once the submit has booked it.
        //
        // OnSubmit refuses the whole submit when the unpaid bills plus every row's total exceed the
        // payer's credits. Otherwise it books one ledger line per row through Ledger.AddLI, which
        // drops a line under 0.005 cr or one the ledger already holds, and then pays each unpaid line
        // that the payer can afford at that moment. Whatever it could not pay stays as debt, and the
        // fuel is delivered anyway. So the rule is that the water's own line was booked: it is paid,
        // or still unpaid in the ledger. Patch_LedgerAddLI records that line while this submit runs.
        //
        // The payer's credits are not a reliable sign. Another mod that lets kiosk rows sell can put
        // a sale in the same submit that covers the water's cost, so the credits do not drop although
        // the water was charged. That check survives only as the fallback for a session in which the
        // AddLI hook did not apply.
        [HarmonyPatch(typeof(GUIStationRefuel), "OnSubmit")]
        internal static class Patch_OnSubmit
        {
            private static CondOwner _payer;
            private static Ship _ship;
            private static float _usdBefore;
            private static float _bought;

            // Read by Patch_LedgerAddLI. Set only while a submit with water in it runs, and cleared by
            // the postfix and again by the finalizer, so an exception cannot leave it set.
            internal static bool Submitting;
            internal static string WaterDesc;
            internal static string PayerId;
            internal static LedgerLI WaterLine;

            private static bool _fallbackWarned;

            // Last, so it reads the rows after every other mod's prefix has had its say, and the
            // purchase it snaps is the one the game is about to book.
            [HarmonyPriority(Priority.Last)]
            private static void Prefix(GUIStationRefuel __instance)
            {
                Clear();
                if (!ModData.Loaded)
                {
                    return;
                }

                try
                {
                    Traverse t = Traverse.Create(__instance);
                    Ship ship = t.Field("ship").GetValue<Ship>();
                    GUIStationRow row = t.Field("rowLifeBlack").GetValue<GUIStationRow>();
                    if (row == null)
                    {
                        return;
                    }

                    // The water row never sells, and rounding never reaches the ledger: the game books
                    // fTotal as it stands, so a row the slider left at a tiny or negative purchase is
                    // zeroed here, before anything is booked.
                    if (WaterMath.KioskPurchaseKg(row.fPurchased) <= 0f)
                    {
                        row.fPurchased = 0f;
                        row.fTotal = 0f;
                        return;
                    }
                    if (ship == null)
                    {
                        return;
                    }

                    CondOwner coSelf = __instance.COSelf;
                    CondOwner payer = coSelf?.GetInteractionCurrent()?.objThem;
                    if (payer == null)
                    {
                        return;
                    }

                    _payer = payer;
                    _ship = ship;
                    _bought = row.fPurchased;
                    _usdBefore = (float)payer.GetCondAmount("StatUSD");
                    // The description OnSubmit books the water row under, whatever label the row shows.
                    WaterDesc = DataHandler.GetString("GUI_REFUEL_SERVICE_BLACKWATER");
                    PayerId = payer.strID;
                    Submitting = true;
                }
                catch (Exception e)
                {
                    Clear();
                    Plugin.Log.LogError("Kiosk water pre-submit capture failed: " + e);
                }
            }

            private static void Postfix(GUIStationRefuel __instance)
            {
                CondOwner payer = _payer;
                Ship ship = _ship;
                float bought = _bought;
                float usdBefore = _usdBefore;
                LedgerLI line = WaterLine;
                Clear();

                if (payer == null || ship == null || bought <= 0f)
                {
                    return;
                }

                try
                {
                    bool deposit;
                    if (LedgerHooked())
                    {
                        bool paid = line != null && line.Paid;
                        bool owed = line != null && !paid
                            && Ledger.GetUnpaidLIs(line.strPayee, line.strPayor, line.strDesc, false).Contains(line);
                        deposit = WaterMath.KioskDeposits(true, paid, owed, false);
                    }
                    else
                    {
                        WarnFallback();
                        bool dropped = (float)payer.GetCondAmount("StatUSD") < usdBefore - 0.001f;
                        deposit = WaterMath.KioskDeposits(false, false, false, dropped);
                    }
                    if (!deposit)
                    {
                        return;
                    }

                    // Fill in scan order, each tank up to its capacity; an over-full tank takes nothing.
                    WaterMath.Deposit(Wrap(Tanks(ship)), bought, WaterMath.TinyLitres);

                    // Refresh the panel so the water row shows the new tank levels. The game's own
                    // refresh at the end of OnSubmit ran before this deposit.
                    Traverse.Create(__instance).Method("SetupFields", ship).GetValue();
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError("Kiosk water deposit failed: " + e);
                }
            }

            // Runs after the postfix, and also when OnSubmit throws and the postfix never runs.
            private static void Finalizer()
            {
                Clear();
            }

            private static void Clear()
            {
                _payer = null;
                _ship = null;
                _bought = 0f;
                _usdBefore = 0f;
                Submitting = false;
                WaterDesc = null;
                PayerId = null;
                WaterLine = null;
            }

            private static void WarnFallback()
            {
                if (_fallbackWarned)
                {
                    return;
                }
                _fallbackWarned = true;
                Plugin.Log.LogWarning("Kiosk water: the Ledger.AddLI hook is not active this session, so a water purchase "
                    + "is confirmed by the payer's credits dropping instead. A submit that also sells something to the "
                    + "kiosk can then charge for water without delivering it. This is logged once a session.");
            }
        }

        // Whether Patch_LedgerAddLI's prefix is on Ledger.AddLI. Plugin patches class by class and logs
        // a class that fails, so asking Harmony is the one check that covers a failed patch, a missing
        // method and a changed signature alike. Read once, at the first submit with water in it, which
        // is long after patching.
        private static bool? _ledgerHooked;

        private static bool LedgerHooked()
        {
            if (_ledgerHooked.HasValue)
            {
                return _ledgerHooked.Value;
            }
            bool hooked = false;
            try
            {
                MethodBase target = AccessTools.Method(typeof(Ledger), nameof(Ledger.AddLI), new[] { typeof(LedgerLI) });
                Patches info = target == null ? null : Harmony.GetPatchInfo(target);
                if (info != null)
                {
                    foreach (Patch p in info.Prefixes)
                    {
                        if (p.PatchMethod?.DeclaringType == typeof(Patch_LedgerAddLI))
                        {
                            hooked = true;
                            break;
                        }
                    }
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Kiosk water: could not read the Ledger.AddLI patch state: " + e);
            }
            _ledgerHooked = hooked;
            return hooked;
        }

        // Records the water's ledger line while Patch_OnSubmit's submit runs: the line booked under the
        // water row's description, for the payer, for a positive amount. The prefix runs before
        // AddLI's own checks, so what it records may still be dropped; Patch_OnSubmit's postfix finds
        // that out from the ledger itself. Ledger.AddLI runs for every bill in the game, so outside a
        // submit this is one static bool test.
        [HarmonyPatch(typeof(Ledger), nameof(Ledger.AddLI), new[] { typeof(LedgerLI) })]
        internal static class Patch_LedgerAddLI
        {
            private static void Prefix(LedgerLI __0)
            {
                if (!Patch_OnSubmit.Submitting || Patch_OnSubmit.WaterLine != null || __0 == null)
                {
                    return;
                }
                if (__0.fAmount > 0f && __0.strDesc == Patch_OnSubmit.WaterDesc && __0.strPayor == Patch_OnSubmit.PayerId)
                {
                    Patch_OnSubmit.WaterLine = __0;
                }
            }
        }

        // Keeps rounding out of the water row's display. GUIStationRow.OnSliderChanged works out the
        // purchase as fMax * slider - fOnBoard; at the fill level that leaves a few ulps instead of
        // zero, which shows as -0.01 or 0.01 at a high enough price, at full tanks too. On the water
        // row only, a purchase KioskPurchaseKg rejects becomes 0, in the fields and in the text the
        // way the game formats them. The game's own listener order puts this before UpdateFields, so
        // the panel totals read the cleared row. Patch_OnSubmit's prefix zeroes the row again before
        // booking, so this patch failing costs only the display.
        [HarmonyPatch(typeof(GUIStationRow), "OnSliderChanged")]
        internal static class Patch_RowSliderChanged
        {
            private static bool _faultLogged;

            private static void Postfix(GUIStationRow __instance)
            {
                if (!ReferenceEquals(__instance, _waterRow))
                {
                    return;
                }
                if (WaterMath.KioskPurchaseKg(__instance.fPurchased) > 0f
                    || (__instance.fPurchased == 0f && __instance.fTotal == 0f))
                {
                    return;
                }
                try
                {
                    __instance.fPurchased = 0f;
                    __instance.fTotal = 0f;
                    __instance.fTotalLast = 0f;
                    // TMP_Text is not referenced by this project, so the text goes through Traverse.
                    string zero = 0f.ToString("#.00");
                    Traverse t = Traverse.Create(__instance);
                    t.Field("txtPurchased").Property("text").SetValue(zero);
                    t.Field("txtTotal").Property("text").SetValue(zero);
                }
                catch (Exception e)
                {
                    if (!_faultLogged)
                    {
                        _faultLogged = true;
                        Plugin.Log.LogError("Kiosk water row display fix failed; logged once a session: " + e);
                    }
                }
            }
        }
    }
}
