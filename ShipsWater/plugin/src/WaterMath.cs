using System;
using System.Collections.Generic;

namespace ShipsWater
{
    // A water vessel abstracted away from the game's CondOwner, so the tank algorithms below are
    // pure and unit-testable. Plumbing wraps each real tank in a CoTank adapter; the tests use a
    // simple fake. Water is litres (1 L = 1 kg): StatLiqH2O for potable, StatLiqH2OWaste for waste.
    internal interface IWaterTank
    {
        float Water { get; set; }   // current litres
        float Capacity { get; }     // configured capacity in litres
        bool IsSmall { get; }       // small tanks are the visible buffer: drawn first, refilled from the reserve
    }

    // Kiosk > Water Price Source. Public because Plugin exposes its ConfigEntry; the value names are
    // what the config file shows. Market reads the CoCollection named by Market Water Collection
    // (AnyWater by default), so the value is not named after AnyWater.
    public enum WaterPriceSource
    {
        GasPrices,
        Market,
    }

    // Pure water-tank arithmetic - no game or Unity types, so it links straight into the xUnit test
    // project. Every tank behaviour that matters (small/reserve split, buffer refill, priority draw,
    // waste deposit, the soft capacity cap), the drinking arithmetic (serving size, drinks a day, the
    // share a drink returns as waste), the recycler's per-tick work and filter wear, the salvaged
    // filter rolls, the hardware price rule, the kiosk water price and the kiosk's purchase and
    // delivery rules live here where they can be tested against fakes.
    //
    // Capacity is a soft cap. A tank can hold more than its capacity, because a capacity setting
    // lowered below what it holds, live or by Reset All Settings To Defaults, never removes water.
    // An over-full tank is drawn from as usual, but every path that adds water (Deposit,
    // RefillBuffers, Recycle through Room, the kiosk through FillCeiling) treats its room as zero,
    // so it takes in nothing more until use brings it under the cap. Up to the balance pass the
    // plumbing tick clamped every tank down to its capacity instead, which destroyed the excess.
    internal static class WaterMath
    {
        internal const float Epsilon = 0.01f;

        internal static float Total(IReadOnlyList<IWaterTank> tanks)
        {
            float total = 0f;
            for (int i = 0; i < tanks.Count; i++)
            {
                total += tanks[i].Water;
            }
            return total;
        }

        // The most the tanks can hold once topped up: each tank's capacity, or what it holds now when
        // that is more. The kiosk uses it as its fill ceiling, so the litres on offer (this minus
        // Total) are exactly the free room in the tanks that are under their cap, and an over-full
        // tank neither hides room in the others nor offers any of its own.
        internal static float FillCeiling(IReadOnlyList<IWaterTank> tanks)
        {
            float ceiling = 0f;
            for (int i = 0; i < tanks.Count; i++)
            {
                ceiling += Math.Max(tanks[i].Capacity, tanks[i].Water);
            }
            return ceiling;
        }

        // Split tanks into the small buffers and the larger reserve, preserving order.
        internal static void Partition(IReadOnlyList<IWaterTank> tanks, List<IWaterTank> small, List<IWaterTank> reserve)
        {
            for (int i = 0; i < tanks.Count; i++)
            {
                if (tanks[i].IsSmall)
                {
                    small.Add(tanks[i]);
                }
                else
                {
                    reserve.Add(tanks[i]);
                }
            }
        }

        // Top each small buffer up to capacity from the reserve (a free tank-to-tank transfer, no
        // water created or lost). No-op if either side is empty. A buffer at or over its capacity
        // has no need and is skipped. Returns total litres moved.
        internal static float RefillBuffers(IReadOnlyList<IWaterTank> small, IReadOnlyList<IWaterTank> reserve)
        {
            if (small.Count == 0 || reserve.Count == 0)
            {
                return 0f;
            }
            float moved = 0f;
            for (int i = 0; i < small.Count; i++)
            {
                float need = small[i].Capacity - small[i].Water;
                if (need > Epsilon)
                {
                    float drawn = Draw(reserve, need);
                    if (drawn > 0f)
                    {
                        small[i].Water += drawn;
                        moved += drawn;
                    }
                }
            }
            return moved;
        }

        // Pull up to `amount` litres from the tanks in list order (the caller orders small buffers
        // first). Returns how much was actually drawn.
        internal static float Draw(IReadOnlyList<IWaterTank> tanks, float amount)
        {
            float drawn = 0f;
            float remaining = amount;
            for (int i = 0; i < tanks.Count; i++)
            {
                if (remaining <= 0.0001f)
                {
                    break;
                }
                float available = tanks[i].Water;
                if (available <= 0f)
                {
                    continue;
                }
                float take = Math.Min(remaining, available);
                tanks[i].Water -= take;
                drawn += take;
                remaining -= take;
            }
            return drawn;
        }

        // Add `amount` litres across the tanks, each capped at its capacity; a tank at or over its
        // capacity takes nothing. Returns how much fit; the remainder is overflow (intentionally lost -
        // it's what pressures waste-tank sizing).
        // stopBelow is the remainder at which filling stops. The default (Epsilon) suits a whole wash
        // or flush; the recycler and drink returns pass a far smaller one, because their amounts per
        // call can be below Epsilon and would otherwise never be deposited at all.
        internal static float Deposit(IReadOnlyList<IWaterTank> tanks, float amount, float stopBelow = Epsilon)
        {
            if (amount <= 0f)
            {
                return 0f;
            }
            float remaining = amount;
            float deposited = 0f;
            for (int i = 0; i < tanks.Count; i++)
            {
                if (remaining <= stopBelow)
                {
                    break;
                }
                float room = tanks[i].Capacity - tanks[i].Water;
                if (room <= 0f)
                {
                    continue;
                }
                float add = Math.Min(room, remaining);
                tanks[i].Water += add;
                deposited += add;
                remaining -= add;
            }
            return deposited;
        }

        // Free space across the tanks, measured against each tank's configured capacity. An over-full
        // tank counts as no room, never as negative room.
        internal static float Room(IReadOnlyList<IWaterTank> tanks)
        {
            float room = 0f;
            for (int i = 0; i < tanks.Count; i++)
            {
                float free = tanks[i].Capacity - tanks[i].Water;
                if (free > 0f)
                {
                    room += free;
                }
            }
            return room;
        }

        // ---- Drinking ----

        // The base game's LiquidWater serving: StatMass 0.25, described as "a 1/4 L ration".
        internal const float VanillaServingLitres = 0.25f;
        // Ceiling for Water Per Drink, and for the litres any one drink can return as waste.
        internal const float MaxServingLitres = 2f;
        // Remainder below which the recycler and drink returns stop filling tanks (see Deposit).
        internal const float TinyLitres = 0.0001f;

        // Litres of tank water one tap serving costs. Never below the item's own mass, so the uninstall
        // fold-back (one item mass per serving) can never refund more than the serving cost; never above
        // the ceiling. NaN and negatives fall back to the item mass.
        internal static float ServingLitres(float configured, float itemMass = VanillaServingLitres, float max = MaxServingLitres)
        {
            if (float.IsNaN(configured) || configured < itemMass)
            {
                return itemMass;
            }
            return configured > max ? max : configured;
        }

        // Average drinks per day for one crew member, by simulating the game's hourly hydration tick:
        // StatHydration rises by thirst x rate each hour, the crew member drinks whenever it reaches
        // the threshold (DcHydration01, StatHydration >= 4), and each drink removes `removal`, clipped
        // at zero because a stat cond is deleted at 0. Vanilla is (1, 1, 5): 6 drinks a day. The clip
        // is why 1.25 also gives 6 with removal 5, and why removal 4 makes the count follow the thirst
        // smoothly. Several drinks in one hour are allowed, so it always terminates.
        internal static float DrinksPerDay(float thirst, float rate, float removal, float threshold = 4f, int hours = 24000)
        {
            float gain = thirst * rate;
            if (!(gain > 0f) || !(removal > 0f) || hours <= 0)
            {
                return 0f;
            }
            float hydration = 0f;
            long drinks = 0;
            for (int i = 0; i < hours; i++)
            {
                hydration += gain;
                while (hydration >= threshold)
                {
                    hydration -= removal;
                    if (hydration < 0f)
                    {
                        hydration = 0f;
                    }
                    drinks++;
                }
            }
            return drinks * 24f / hours;
        }

        // Litres a drink returns to the waste tanks: the share (clamped to 0-1, NaN as 0) of what was
        // drunk. Never more than the drink itself, so the return can never create water.
        internal static float ReturnedLitres(float drunk, float share)
        {
            if (!(drunk > 0f) || !(share > 0f))
            {
                return 0f;
            }
            return share >= 1f ? drunk : drunk * share;
        }

        // ---- Recycler ----

        // A filter's StatWaterFilterLife is kept on the data's own scale (a fresh filter carries
        // statAtFull) and converted to litres at the configured life. So a changed Filter Life
        // rescales every filter, in use or not, and each keeps the same share of its life.
        internal static float FilterLitres(float stat, float lifeLitres, float statAtFull)
        {
            return statAtFull > 0f ? stat * lifeLitres / statAtFull : 0f;
        }

        internal static float FilterStat(float litres, float lifeLitres, float statAtFull)
        {
            return lifeLitres > 0f ? litres * statAtFull / lifeLitres : 0f;
        }

        // ---- Salvaged filters ----
        //
        // A filter found on a derelict holds a share of a new filter's life, never litres, so it
        // scales with Filter Life and can never hold more than a new filter (up to the balance pass a
        // recycler's filter was 150-750 L at the configured life, which beat a new filter below 750 L).
        // Two sources, both sized so a player can run a recycler on salvage alone at the default life:
        //   - a used filter already loaded in a derelict recycler: 25% to 100% of a new one;
        //   - 1 to 3 spare filters lying loose aboard a derelict: 40% to 100% each.
        // Constants rather than settings: the per-derelict chances are the player's lever, and four
        // more sliders for the share ranges would crowd the Salvage section for little gain.
        internal const float MinRecyclerFilterShare = 0.25f;
        internal const float MaxRecyclerFilterShare = 1f;
        internal const float MinSpareFilterShare = 0.40f;
        internal const float MaxSpareFilterShare = 1f;
        internal const int MinSpareFilters = 1;
        internal const int MaxSpareFilters = 3;

        // `roll` is a uniform 0-1 draw; out-of-range and NaN rolls are clamped.
        internal static float FilterShare(double roll, float min, float max)
        {
            double r = Clamp01(roll);
            return (float)(min + r * (max - min));
        }

        internal static float RecyclerFilterShare(double roll) => FilterShare(roll, MinRecyclerFilterShare, MaxRecyclerFilterShare);

        internal static float SpareFilterShare(double roll) => FilterShare(roll, MinSpareFilterShare, MaxSpareFilterShare);

        // How many spare filters a derelict that won the spare-filter roll carries: MinSpareFilters to
        // MaxSpareFilters, each count equally likely for a uniform roll.
        internal static int SpareFilterCount(double roll)
        {
            int span = MaxSpareFilters - MinSpareFilters + 1;
            int n = MinSpareFilters + (int)Math.Floor(Clamp01(roll) * span);
            return n > MaxSpareFilters ? MaxSpareFilters : n;
        }

        private static double Clamp01(double roll)
        {
            return double.IsNaN(roll) ? 0.0 : Math.Max(0.0, Math.Min(1.0, roll));
        }

        // ---- Hardware prices ----

        // The template-name prefixes of every Ship's Water hardware item: the water and waste tanks,
        // the shower, the recycler and the filter, in every installed, loose and damaged form. Vanilla
        // has no item under any of them (checked against the 1.1.0.4 data), and the core toilet this
        // mod overrides (ItmToilet01) matches none, so it keeps its vanilla price.
        internal static readonly string[] HardwarePrefixes =
        {
            "ItmWaterTank", "ItmShower01", "ItmWaterRecycler", "ItmWaterFilterWater",
        };

        internal static bool IsHardwareName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }
            for (int i = 0; i < HardwarePrefixes.Length; i++)
            {
                if (name.StartsWith(HardwarePrefixes[i], StringComparison.Ordinal))
                {
                    return true;
                }
            }
            return false;
        }

        internal const float MinHardwarePriceMultiplier = 0.1f;
        internal const float MaxHardwarePriceMultiplier = 10f;

        // The Hardware Price Multiplier as applied: clamped to its range, and 1 (no change) for NaN.
        internal static float HardwarePriceFactor(float configured)
        {
            if (float.IsNaN(configured))
            {
                return 1f;
            }
            return Math.Max(MinHardwarePriceMultiplier, Math.Min(MaxHardwarePriceMultiplier, configured));
        }

        // ---- Kiosk water price ----
        //
        // The refuel kiosk prices water per kg from one of two sources (Kiosk > Water Price Source).
        // GasPrices: the game's own H2O valuation times Water Price Multiplier. Market: the cargo
        // market's price for one unit of a CoCollection at the station hosting the kiosk (the
        // collection's average base price times the station's price modifier for it), divided by the
        // collection's average mass, times Market Water Price Multiplier. KioskPatch reads the game
        // into a MarketReading; everything from there to the price and the fallback reason is here.

        // The base game's GasPrices["H2O"]; the price used when a mod removes that entry.
        internal const float VanillaGasPriceH2O = 5.6f;

        internal const float MinMarketPriceMultiplier = 0.01f;
        internal const float MaxMarketPriceMultiplier = 10f;

        // What the game told KioskPatch about the station's market. Each flag is checked before the
        // fields after it mean anything: HasStationPrice is false when the station's PriceModifiers
        // has no entry for the collection, because ShipMarket.GetPriceModifierForCategory then
        // returns 1 and the price would look plausible while coming from no market at all.
        internal struct MarketReading
        {
            internal bool HasStation;
            internal bool HasMarket;
            internal bool HasCollection;
            internal bool HasStationPrice;
            internal double AveragePrice;  // DataCoCollection.GetAveragePrice: cr for one unit
            internal double AverageMass;   // DataCoCollection.GetAverageMass: kg for one unit
            internal double Modifier;      // ShipMarket.GetPriceModifierForCategory
        }

        // Why market mode fell back to GasPrices. None means the market price was used, or that the
        // source is GasPrices and no market was asked.
        internal enum MarketFallback
        {
            None,
            NoStation,
            NoMarket,
            NoCollection,
            NoStationPrice,
            BadMass,
            BadPrice,
            ReadFailed,
        }

        internal struct WaterPrice
        {
            internal float PerKg;
            internal bool FromMarket;
            internal MarketFallback Fallback;
        }

        // The GasPrices price per kg: the H2O valuation (the vanilla 5.6 when it is missing, zero,
        // negative or NaN) times the multiplier.
        internal static float GasPricePerKg(float gasPrice, float multiplier)
        {
            float basePrice = gasPrice > 0f && !float.IsInfinity(gasPrice) ? gasPrice : VanillaGasPriceH2O;
            return basePrice * multiplier;
        }

        // Market Water Price Multiplier as applied: clamped to its range, and 1 for NaN.
        internal static float MarketPriceFactor(float configured)
        {
            if (float.IsNaN(configured))
            {
                return 1f;
            }
            return Math.Max(MinMarketPriceMultiplier, Math.Min(MaxMarketPriceMultiplier, configured));
        }

        // The market price per kg, or the reason there is none. A mass that is zero, negative or not
        // finite is BadMass; a result that is not a finite number above 0 (a zero-price collection, a
        // zero or NaN modifier, a float overflow) is BadPrice.
        internal static MarketFallback MarketPricePerKg(MarketReading m, float multiplier, out float perKg)
        {
            perKg = 0f;
            if (!m.HasStation)
            {
                return MarketFallback.NoStation;
            }
            if (!m.HasMarket)
            {
                return MarketFallback.NoMarket;
            }
            if (!m.HasCollection)
            {
                return MarketFallback.NoCollection;
            }
            if (!m.HasStationPrice)
            {
                return MarketFallback.NoStationPrice;
            }
            if (!(m.AverageMass > 0.0) || double.IsInfinity(m.AverageMass))
            {
                return MarketFallback.BadMass;
            }
            double price = m.AveragePrice * m.Modifier / m.AverageMass * MarketPriceFactor(multiplier);
            float result = (float)price;
            if (!(result > 0f) || float.IsInfinity(result))
            {
                return MarketFallback.BadPrice;
            }
            perKg = result;
            return MarketFallback.None;
        }

        // The kiosk's price per kg. GasPrices mode never looks at the reading. Market mode uses the
        // market price when there is one and otherwise the GasPrices price, with the reason.
        internal static WaterPrice ChooseWaterPrice(WaterPriceSource source, float gasPrice, float gasMultiplier,
            MarketReading market, float marketMultiplier)
        {
            float gas = GasPricePerKg(gasPrice, gasMultiplier);
            if (source != WaterPriceSource.Market)
            {
                return new WaterPrice { PerKg = gas, FromMarket = false, Fallback = MarketFallback.None };
            }
            MarketFallback fallback = MarketPricePerKg(market, marketMultiplier, out float perKg);
            if (fallback == MarketFallback.None)
            {
                return new WaterPrice { PerKg = perKg, FromMarket = true, Fallback = MarketFallback.None };
            }
            return new WaterPrice { PerKg = gas, FromMarket = false, Fallback = fallback };
        }

        // The fallback reason as the log states it.
        internal static string Describe(MarketFallback fallback, string collection)
        {
            switch (fallback)
            {
                case MarketFallback.NoStation: return "the kiosk is not on a station";
                case MarketFallback.NoMarket: return "this station has no cargo market";
                case MarketFallback.NoCollection: return $"no CoCollection named '{collection}' is loaded";
                case MarketFallback.NoStationPrice: return $"this station's market does not trade '{collection}'";
                case MarketFallback.BadMass: return $"'{collection}' has no usable average mass";
                case MarketFallback.BadPrice: return $"'{collection}' gives no price above 0";
                case MarketFallback.ReadFailed: return "the market could not be read";
                default: return "none";
            }
        }

        // ---- Kiosk water purchase ----
        //
        // The kiosk's water row can only ever buy. GUIStationRow works out the purchase as
        // fMax * slider - fOnBoard, and with the slider at the fill level (where its clamp puts it)
        // float rounding leaves a few ulps either side of zero instead of zero. A few ulps of a
        // ship's total water, at any price, is still a booked ledger line once it reaches 0.005 cr,
        // and a negative one pays the player for nothing on every Submit. So anything under this
        // many kg counts as no purchase at all. TinyLitres (0.0001) is too small for this: one ulp
        // of a total of 1024 kg or more is already 0.000122 kg. 0.01 kg (10 mL) covers two ulps of
        // any total below 65,536 kg, and nobody buys less water than that on purpose.
        internal const float KioskMinPurchaseKg = 0.01f;

        // The water purchase the kiosk acts on: the row's kg when it is a real purchase, otherwise 0.
        // Negatives (rounding, or a mod that removes the slider's clamp), anything under
        // KioskMinPurchaseKg, NaN and infinity are all 0.
        internal static float KioskPurchaseKg(float purchasedKg)
        {
            if (!(purchasedKg >= KioskMinPurchaseKg) || float.IsInfinity(purchasedKg))
            {
                return 0f;
            }
            return purchasedKg;
        }

        // Whether a Submit delivers the water. With the Ledger.AddLI hook in place the rule is that
        // the water's own ledger line was booked: it was paid, or it is still in the ledger unpaid
        // (the submit went through and the line is carried as debt, which is also when the game
        // still delivers fuel). A refused submit, or a line the ledger dropped, delivers nothing.
        // Without the hook the old check stands in: the payer's credits dropped during the submit.
        // That check misses a submit that also sells something to the kiosk, because the sale can
        // cover the water's cost, so it is only the fallback.
        internal static bool KioskDeposits(bool ledgerHooked, bool linePaid, bool lineOwed, bool creditsDropped)
        {
            return ledgerHooked ? linePaid || lineOwed : creditsDropped;
        }

        // One recycler's work for one tick. Processes up to maxLitres of waste (throughput x elapsed
        // game-seconds), never more than the waste held, the filter's remaining litres, or what the
        // potable tanks can take once recovered. Draws the processed litres from the waste tanks in
        // list order, deposits processed x recovery into the potable tanks in list order, and wears the
        // filter by the litres processed (to exactly 0 once it is spent). Returns the litres processed;
        // `cleaned` is what reached the potable tanks. Any positive amount is processed: at the default
        // throughput one plumbing tick is a few thousandths of a litre, and it accrues across ticks.
        internal static float Recycle(IReadOnlyList<IWaterTank> waste, IReadOnlyList<IWaterTank> potable,
            float maxLitres, float recovery, ref float filterLife, out float cleaned)
        {
            cleaned = 0f;
            if (!(filterLife > 0f) || !(maxLitres > 0f))
            {
                return 0f;
            }
            float wasteAvail = Total(waste);
            float room = Room(potable);
            if (wasteAvail <= Epsilon || room <= Epsilon)
            {
                return 0f;
            }
            if (float.IsNaN(recovery) || recovery < 0f)
            {
                recovery = 0f;
            }
            else if (recovery > 1f)
            {
                recovery = 1f;
            }
            float roomCeiling = room / Math.Max(recovery, TinyLitres); // the reclaimed output must fit
            float toProcess = Math.Min(Math.Min(maxLitres, wasteAvail), Math.Min(filterLife, roomCeiling));
            if (toProcess <= 0f)
            {
                return 0f;
            }
            Draw(waste, toProcess);
            cleaned = Deposit(potable, toProcess * recovery, TinyLitres);
            filterLife -= toProcess;
            if (filterLife <= TinyLitres)
            {
                filterLife = 0f; // spent: a hard stop until the player swaps it
            }
            return toProcess;
        }
    }
}
