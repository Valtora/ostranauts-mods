using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace ShipsWater.Tests
{
    // Tests for the pure tank arithmetic that drives the plumbing tick. IWaterTank / WaterMath are
    // internal in the plugin and compiled straight into this test assembly (see the .csproj), so
    // these exercise exactly the code the mod runs - just with a fake tank instead of a CondOwner.
    public class WaterMathTests
    {
        private sealed class FakeTank : IWaterTank
        {
            public float Water { get; set; }
            public float Capacity { get; set; }
            public bool IsSmall { get; set; }

            public FakeTank(float water, float capacity, bool isSmall = false)
            {
                Water = water;
                Capacity = capacity;
                IsSmall = isSmall;
            }
        }

        // ---- Total ----

        [Fact]
        public void Total_sums_all_tanks()
        {
            var tanks = new List<IWaterTank> { new FakeTank(50, 200), new FakeTank(150, 1000) };
            Assert.Equal(200f, WaterMath.Total(tanks), 3);
        }

        // ---- Soft capacity cap: a lowered capacity never destroys water ----

        [Fact]
        public void Overfull_tank_keeps_its_water_and_takes_no_deposit()
        {
            var t = new FakeTank(200, 25);
            float deposited = WaterMath.Deposit(new List<IWaterTank> { t }, 50f);
            Assert.Equal(0f, deposited, 3);
            Assert.Equal(200f, t.Water, 3);
        }

        [Fact]
        public void Overfull_tank_is_skipped_and_the_next_tank_fills()
        {
            var over = new FakeTank(100, 75);
            var under = new FakeTank(10, 600);
            float deposited = WaterMath.Deposit(new List<IWaterTank> { over, under }, 30f, WaterMath.TinyLitres);
            Assert.Equal(30f, deposited, 3);
            Assert.Equal(100f, over.Water, 3);
            Assert.Equal(40f, under.Water, 3);
        }

        [Fact]
        public void Overfull_tank_is_drawn_from_as_usual()
        {
            var t = new FakeTank(200, 25);
            float drawn = WaterMath.Draw(new List<IWaterTank> { t }, 150f);
            Assert.Equal(150f, drawn, 3);
            Assert.Equal(50f, t.Water, 3);   // still over the cap, so it still takes nothing
            Assert.Equal(0f, WaterMath.Deposit(new List<IWaterTank> { t }, 5f), 3);

            WaterMath.Draw(new List<IWaterTank> { t }, 30f); // now under the cap
            Assert.Equal(5f, WaterMath.Deposit(new List<IWaterTank> { t }, 5f), 3);
            Assert.Equal(25f, t.Water, 3);
        }

        [Fact]
        public void Overfull_small_buffer_is_not_refilled_and_the_reserve_is_untouched()
        {
            var small = new FakeTank(200, 25, isSmall: true);
            var large = new FakeTank(1000, 2000);
            float moved = WaterMath.RefillBuffers(new List<IWaterTank> { small }, new List<IWaterTank> { large });
            Assert.Equal(0f, moved, 3);
            Assert.Equal(200f, small.Water, 3);
            Assert.Equal(1000f, large.Water, 3);
        }

        [Fact]
        public void Overfull_reserve_still_refills_the_buffer()
        {
            var small = new FakeTank(0, 75, isSmall: true);
            var large = new FakeTank(3000, 2000);
            WaterMath.RefillBuffers(new List<IWaterTank> { small }, new List<IWaterTank> { large });
            Assert.Equal(75f, small.Water, 3);
            Assert.Equal(2925f, large.Water, 3);
        }

        [Fact]
        public void Recycler_puts_nothing_into_overfull_potable_tanks_and_wears_no_filter()
        {
            var waste = new FakeTank(100, 2000);
            var potable = new FakeTank(100, 75);
            float filter = 3600f;
            float processed = WaterMath.Recycle(new List<IWaterTank> { waste }, new List<IWaterTank> { potable },
                10f, 0.98f, ref filter, out float cleaned);
            Assert.Equal(0f, processed, 5);
            Assert.Equal(0f, cleaned, 5);
            Assert.Equal(100f, waste.Water, 3);
            Assert.Equal(100f, potable.Water, 3);
            Assert.Equal(3600f, filter, 3);
        }

        [Fact]
        public void Recycler_drains_an_overfull_waste_tank_into_free_potable_room()
        {
            var waste = new FakeTank(800, 600);
            var potable = new FakeTank(0, 2000);
            float filter = 3600f;
            float processed = WaterMath.Recycle(new List<IWaterTank> { waste }, new List<IWaterTank> { potable },
                50f, 1f, ref filter, out float cleaned);
            Assert.Equal(50f, processed, 3);
            Assert.Equal(750f, waste.Water, 3);
            Assert.Equal(50f, potable.Water, 3);
        }

        [Fact]
        public void Room_and_fill_ceiling_never_go_negative_for_overfull_tanks()
        {
            var tanks = new List<IWaterTank> { new FakeTank(100, 75), new FakeTank(0, 0) };
            Assert.Equal(0f, WaterMath.Room(tanks), 3);
            Assert.Equal(100f, WaterMath.FillCeiling(tanks), 3);
            Assert.Equal(WaterMath.Total(tanks), WaterMath.FillCeiling(tanks), 3); // nothing to buy
        }

        [Fact]
        public void Fill_ceiling_offers_exactly_the_free_room_in_tanks_under_their_cap()
        {
            // A 75 L Small left at 100 L by a lowered cap, beside an empty 600 L Medium. Summing raw
            // capacities (675) would offer only 575 L; the ceiling offers the Medium's full 600 L.
            var tanks = new List<IWaterTank> { new FakeTank(100, 75), new FakeTank(0, 600) };
            float offered = WaterMath.FillCeiling(tanks) - WaterMath.Total(tanks);
            Assert.Equal(600f, offered, 3);
            Assert.Equal(WaterMath.Room(tanks), offered, 3);
            Assert.Equal(600f, WaterMath.Deposit(tanks, offered, WaterMath.TinyLitres), 3);
            Assert.Equal(100f, tanks[0].Water, 3);
        }

        [Fact]
        public void Fill_ceiling_is_total_capacity_when_no_tank_is_overfull()
        {
            var tanks = new List<IWaterTank> { new FakeTank(50, 75), new FakeTank(300, 600) };
            Assert.Equal(675f, WaterMath.FillCeiling(tanks), 3);
            Assert.Equal(325f, WaterMath.FillCeiling(tanks) - WaterMath.Total(tanks), 3);
        }

        // ---- Partition ----

        [Fact]
        public void Partition_splits_small_from_reserve_preserving_order()
        {
            var s1 = new FakeTank(10, 25, isSmall: true);
            var l1 = new FakeTank(500, 1000);
            var s2 = new FakeTank(5, 25, isSmall: true);
            var small = new List<IWaterTank>();
            var reserve = new List<IWaterTank>();
            WaterMath.Partition(new List<IWaterTank> { s1, l1, s2 }, small, reserve);
            Assert.Equal(new List<IWaterTank> { s1, s2 }, small);
            Assert.Equal(new List<IWaterTank> { l1 }, reserve);
        }

        // ---- RefillBuffers ----

        [Fact]
        public void RefillBuffers_tops_small_from_reserve_conserving_water()
        {
            var small = new FakeTank(0, 25, isSmall: true);
            var large = new FakeTank(1000, 1000);
            float moved = WaterMath.RefillBuffers(new List<IWaterTank> { small }, new List<IWaterTank> { large });
            Assert.Equal(25f, small.Water, 3);
            Assert.Equal(975f, large.Water, 3);
            Assert.Equal(25f, moved, 3);
        }

        [Fact]
        public void RefillBuffers_is_noop_without_a_reserve()
        {
            var small = new FakeTank(5, 25, isSmall: true);
            float moved = WaterMath.RefillBuffers(new List<IWaterTank> { small }, new List<IWaterTank>());
            Assert.Equal(5f, small.Water, 3);
            Assert.Equal(0f, moved, 3);
        }

        [Fact]
        public void RefillBuffers_partial_when_reserve_insufficient()
        {
            var small = new FakeTank(0, 25, isSmall: true);
            var large = new FakeTank(10, 1000);
            WaterMath.RefillBuffers(new List<IWaterTank> { small }, new List<IWaterTank> { large });
            Assert.Equal(10f, small.Water, 3);
            Assert.Equal(0f, large.Water, 3);
        }

        // ---- Draw ----

        [Fact]
        public void Draw_pulls_in_list_order_small_first()
        {
            var small = new FakeTank(20, 25, isSmall: true);
            var large = new FakeTank(1000, 1000);
            float drawn = WaterMath.Draw(new List<IWaterTank> { small, large }, 15);
            Assert.Equal(15f, drawn, 3);
            Assert.Equal(5f, small.Water, 3);
            Assert.Equal(1000f, large.Water, 3);
        }

        [Fact]
        public void Draw_spills_to_next_tank_when_first_runs_out()
        {
            var small = new FakeTank(10, 25, isSmall: true);
            var large = new FakeTank(1000, 1000);
            float drawn = WaterMath.Draw(new List<IWaterTank> { small, large }, 35);
            Assert.Equal(35f, drawn, 3);
            Assert.Equal(0f, small.Water, 3);
            Assert.Equal(975f, large.Water, 3);
        }

        [Fact]
        public void Draw_returns_only_what_is_available()
        {
            var t = new FakeTank(10, 200);
            float drawn = WaterMath.Draw(new List<IWaterTank> { t }, 50);
            Assert.Equal(10f, drawn, 3);
            Assert.Equal(0f, t.Water, 3);
        }

        // ---- Deposit ----

        [Fact]
        public void Deposit_caps_at_capacity_and_loses_overflow()
        {
            var waste = new FakeTank(990, 1000);
            float deposited = WaterMath.Deposit(new List<IWaterTank> { waste }, 35);
            Assert.Equal(10f, deposited, 3);
            Assert.Equal(1000f, waste.Water, 3);
        }

        // ---- Integration: the small-tank buffer lifecycle (#4) ----

        [Fact]
        public void Buffer_lifecycle_small_dips_then_reserve_refills_next_tick()
        {
            var small = new FakeTank(25, 25, isSmall: true);
            var large = new FakeTank(1000, 1000);
            var all = new List<IWaterTank> { small, large };

            // Tick 1: a 35 L wash draws small-first.
            WaterMath.Draw(new List<IWaterTank> { small, large }, 35);
            Assert.Equal(0f, small.Water, 3);
            Assert.Equal(990f, large.Water, 3);

            // Tick 2 start: the buffer refills from the reserve.
            var s = new List<IWaterTank>();
            var r = new List<IWaterTank>();
            WaterMath.Partition(all, s, r);
            WaterMath.RefillBuffers(s, r);
            Assert.Equal(25f, small.Water, 3);   // buffer full again
            Assert.Equal(965f, large.Water, 3);  // reserve down only by the wash total
            Assert.Equal(990f, WaterMath.Total(all), 3);
        }

        // ---- Integration: lowering both caps keeps every litre and the ship drains back under ----

        [Fact]
        public void Lowering_capacities_keeps_all_water_until_use_brings_the_tanks_under()
        {
            var small = new FakeTank(200, 25, isSmall: true);
            var large = new FakeTank(3000, 2835);
            var all = new List<IWaterTank> { small, large };
            float start = WaterMath.Total(all);

            // A tick with no use: nothing is shed, nothing moves.
            var s = new List<IWaterTank>();
            var r = new List<IWaterTank>();
            WaterMath.Partition(all, s, r);
            WaterMath.RefillBuffers(s, r);
            Assert.Equal(start, WaterMath.Total(all), 3);

            // Use draws small-first; the buffer only refills once it is back under its cap.
            var ordered = new List<IWaterTank> { small, large };
            WaterMath.Draw(ordered, 190f);
            Assert.Equal(10f, small.Water, 3);
            WaterMath.RefillBuffers(s, r);
            Assert.Equal(25f, small.Water, 3);
            Assert.Equal(2985f, large.Water, 3);
            Assert.Equal(start - 190f, WaterMath.Total(all), 3);
        }

        // ---- Salvaged filters ----

        [Theory]
        [InlineData(0.0, 0.25f)]
        [InlineData(0.5, 0.625f)]
        [InlineData(1.0, 1f)]
        [InlineData(-1.0, 0.25f)]
        [InlineData(2.0, 1f)]
        [InlineData(double.NaN, 0.25f)]
        public void Recycler_filter_share_spans_a_quarter_to_a_whole_filter(double roll, float expected)
        {
            Assert.Equal(expected, WaterMath.RecyclerFilterShare(roll), 5);
        }

        [Theory]
        [InlineData(0.0, 0.40f)]
        [InlineData(0.5, 0.70f)]
        [InlineData(1.0, 1f)]
        [InlineData(-3.0, 0.40f)]
        [InlineData(7.0, 1f)]
        [InlineData(double.NaN, 0.40f)]
        public void Spare_filter_share_spans_forty_percent_to_a_whole_filter(double roll, float expected)
        {
            Assert.Equal(expected, WaterMath.SpareFilterShare(roll), 5);
        }

        [Theory]
        [InlineData(0.0, 1)]
        [InlineData(0.33, 1)]
        [InlineData(0.34, 2)]
        [InlineData(0.66, 2)]
        [InlineData(0.67, 3)]
        [InlineData(0.999999, 3)]
        [InlineData(1.0, 3)]
        [InlineData(-1.0, 1)]
        [InlineData(5.0, 3)]
        [InlineData(double.NaN, 1)]
        public void Spare_filter_count_is_one_to_three(double roll, int expected)
        {
            Assert.Equal(expected, WaterMath.SpareFilterCount(roll));
        }

        [Fact]
        public void Spare_filter_counts_are_equally_likely_for_a_uniform_roll()
        {
            var counts = new int[4];
            const int n = 30000;
            for (int i = 0; i < n; i++)
            {
                counts[WaterMath.SpareFilterCount((i + 0.5) / n)]++;
            }
            Assert.Equal(0, counts[0]);
            for (int c = 1; c <= 3; c++)
            {
                Assert.InRange(counts[c], n / 3 - 1, n / 3 + 1);
            }
        }

        [Fact]
        public void Salvaged_filters_never_exceed_a_new_filter_at_any_filter_life()
        {
            foreach (float life in new[] { 50f, 130f, 749f, 3600f, 20000f })
            {
                for (double roll = -0.5; roll <= 1.5; roll += 0.05)
                {
                    foreach (float share in new[] { WaterMath.RecyclerFilterShare(roll), WaterMath.SpareFilterShare(roll) })
                    {
                        float litres = WaterMath.FilterLitres(6000f * share, life, 6000f);
                        Assert.True(litres <= life + 1e-3f, $"life {life} roll {roll}: {litres} L");
                        Assert.True(litres >= life * 0.25f - 1e-3f, $"life {life} roll {roll}: {litres} L");
                    }
                }
            }
        }

        [Fact]
        public void Default_filter_lasts_about_two_weeks_for_one_crew_member()
        {
            // 130 L at about 9.1 L of waste a crew-day (README "Consumption").
            float days = WaterMath.FilterLitres(6000f, 130f, 6000f) / 9.1f;
            Assert.InRange(days, 13f, 15f);
        }

        // ---- Hardware prices ----

        [Theory]
        [InlineData("ItmWaterTankSmall", true)]
        [InlineData("ItmWaterTankLargeDmgLoose", true)]
        [InlineData("ItmWaterTankWasteMediumLoose", true)]
        [InlineData("ItmShower01", true)]
        [InlineData("ItmShower01DmgLoose", true)]
        [InlineData("ItmWaterRecycler", true)]
        [InlineData("ItmWaterRecyclerDmgLoose", true)]
        [InlineData("ItmWaterFilterWater", true)]
        [InlineData("ItmWaterFilterWaterDmg", true)]
        [InlineData("ItmToilet01", false)]
        [InlineData("LiquidWater", false)]
        [InlineData("ItmSink01", false)]
        [InlineData("ItmFilterCO201", false)]
        [InlineData("itmwatertanksmall", false)]
        [InlineData("", false)]
        [InlineData(null, false)]
        public void Hardware_is_told_by_template_name(string name, bool expected)
        {
            Assert.Equal(expected, WaterMath.IsHardwareName(name));
        }

        [Fact]
        public void Every_mod_template_but_the_core_toilet_is_hardware()
        {
            string dir = Path.Combine(RepoRoot(), "data", "condowners");
            var names = new List<string>();
            foreach (string file in Directory.GetFiles(dir, "*.json"))
            {
                foreach (Match m in Regex.Matches(File.ReadAllText(file), "\"strName\"\\s*:\\s*\"([^\"]+)\""))
                {
                    names.Add(m.Groups[1].Value);
                }
            }
            Assert.Contains("ItmToilet01", names);
            Assert.True(names.Count > 30, $"only {names.Count} templates found");
            foreach (string name in names)
            {
                Assert.Equal(name != "ItmToilet01", WaterMath.IsHardwareName(name));
            }
        }

        [Theory]
        [InlineData(1f, 1f)]
        [InlineData(2.5f, 2.5f)]
        [InlineData(0.1f, 0.1f)]
        [InlineData(0.01f, 0.1f)]
        [InlineData(-4f, 0.1f)]
        [InlineData(10f, 10f)]
        [InlineData(50f, 10f)]
        [InlineData(float.NaN, 1f)]
        public void Hardware_price_factor_is_clamped_to_its_range(float configured, float expected)
        {
            Assert.Equal(expected, WaterMath.HardwarePriceFactor(configured), 5);
        }

        private static string RepoRoot()
        {
            string dir = AppContext.BaseDirectory;
            while (dir != null && !File.Exists(Path.Combine(dir, "mod_info.json")))
            {
                dir = Path.GetDirectoryName(dir);
            }
            Assert.NotNull(dir);
            return dir;
        }

        [Fact]
        public void Deposit_default_skips_amounts_below_epsilon_but_a_smaller_stop_fills_them()
        {
            var a = new FakeTank(0, 100);
            Assert.Equal(0f, WaterMath.Deposit(new List<IWaterTank> { a }, 0.004f), 6);
            var b = new FakeTank(0, 100);
            Assert.Equal(0.004f, WaterMath.Deposit(new List<IWaterTank> { b }, 0.004f, WaterMath.TinyLitres), 6);
            Assert.Equal(0.004f, b.Water, 6);
        }

        [Fact]
        public void Room_sums_free_space_and_ignores_overfull_tanks()
        {
            var tanks = new List<IWaterTank> { new FakeTank(50, 75), new FakeTank(700, 600), new FakeTank(0, 2000) };
            Assert.Equal(2025f, WaterMath.Room(tanks), 3);
        }

        // ---- Kiosk water price ----

        // The vanilla AnyWater reading at a station that trades it: one LiquidWater, 150 cr for 0.25 kg.
        private static WaterMath.MarketReading VanillaMarket(double modifier = 1.0)
        {
            return new WaterMath.MarketReading
            {
                HasStation = true,
                HasMarket = true,
                HasCollection = true,
                HasStationPrice = true,
                AveragePrice = 150.0,
                AverageMass = 0.25,
                Modifier = modifier,
            };
        }

        [Fact]
        public void GasPricePerKg_applies_the_multiplier_and_floors_a_missing_price_at_vanilla()
        {
            Assert.Equal(8.4f, WaterMath.GasPricePerKg(5.6f, 1.5f), 4);
            Assert.Equal(20f, WaterMath.GasPricePerKg(10f, 2f), 4);
            Assert.Equal(5.6f, WaterMath.GasPricePerKg(0f, 1f), 4);
            Assert.Equal(5.6f, WaterMath.GasPricePerKg(-3f, 1f), 4);
            Assert.Equal(5.6f, WaterMath.GasPricePerKg(float.NaN, 1f), 4);
            Assert.Equal(5.6f, WaterMath.GasPricePerKg(float.PositiveInfinity, 1f), 4);
        }

        [Fact]
        public void MarketPriceFactor_clamps_to_its_range_and_treats_nan_as_one()
        {
            Assert.Equal(1f, WaterMath.MarketPriceFactor(1f));
            Assert.Equal(0.5f, WaterMath.MarketPriceFactor(0.5f));
            Assert.Equal(WaterMath.MinMarketPriceMultiplier, WaterMath.MarketPriceFactor(0f));
            Assert.Equal(WaterMath.MinMarketPriceMultiplier, WaterMath.MarketPriceFactor(-5f));
            Assert.Equal(WaterMath.MaxMarketPriceMultiplier, WaterMath.MarketPriceFactor(50f));
            Assert.Equal(1f, WaterMath.MarketPriceFactor(float.NaN));
        }

        [Fact]
        public void MarketPricePerKg_is_unit_price_times_modifier_over_mass_times_multiplier()
        {
            Assert.Equal(WaterMath.MarketFallback.None, WaterMath.MarketPricePerKg(VanillaMarket(), 1f, out float perKg));
            Assert.Equal(600f, perKg, 3);

            WaterMath.MarketPricePerKg(VanillaMarket(1.8), 1f, out perKg);
            Assert.Equal(1080f, perKg, 2);

            WaterMath.MarketPricePerKg(VanillaMarket(0.2), 0.5f, out perKg);
            Assert.Equal(60f, perKg, 3);

            WaterMath.MarketPricePerKg(VanillaMarket(), 0.01f, out perKg);
            Assert.Equal(6f, perKg, 4);

            WaterMath.MarketPricePerKg(VanillaMarket(), 10f, out perKg);
            Assert.Equal(6000f, perKg, 1);
        }

        [Fact]
        public void MarketPricePerKg_clamps_the_multiplier_it_is_given()
        {
            WaterMath.MarketPricePerKg(VanillaMarket(), 0f, out float floor);
            Assert.Equal(6f, floor, 4);
            WaterMath.MarketPricePerKg(VanillaMarket(), 1000f, out float ceiling);
            Assert.Equal(6000f, ceiling, 1);
            WaterMath.MarketPricePerKg(VanillaMarket(), float.NaN, out float nan);
            Assert.Equal(600f, nan, 3);
        }

        [Fact]
        public void MarketPricePerKg_reports_the_first_missing_piece()
        {
            var m = VanillaMarket();
            m.HasStation = false;
            Assert.Equal(WaterMath.MarketFallback.NoStation, WaterMath.MarketPricePerKg(m, 1f, out float perKg));
            Assert.Equal(0f, perKg);

            m = VanillaMarket();
            m.HasMarket = false;
            Assert.Equal(WaterMath.MarketFallback.NoMarket, WaterMath.MarketPricePerKg(m, 1f, out _));

            m = VanillaMarket();
            m.HasCollection = false;
            Assert.Equal(WaterMath.MarketFallback.NoCollection, WaterMath.MarketPricePerKg(m, 1f, out _));

            // A station that does not trade the collection: the game would answer 1 for the modifier,
            // so the flag, not the modifier, has to decide.
            m = VanillaMarket(1.0);
            m.HasStationPrice = false;
            Assert.Equal(WaterMath.MarketFallback.NoStationPrice, WaterMath.MarketPricePerKg(m, 1f, out perKg));
            Assert.Equal(0f, perKg);

            // An empty reading (what ReadMarket returns before it finds a station) is NoStation.
            Assert.Equal(WaterMath.MarketFallback.NoStation, WaterMath.MarketPricePerKg(new WaterMath.MarketReading(), 1f, out _));
        }

        [Theory]
        [InlineData(0.0)]
        [InlineData(-0.25)]
        [InlineData(double.NaN)]
        [InlineData(double.PositiveInfinity)]
        public void MarketPricePerKg_rejects_a_mass_that_is_not_a_finite_number_above_zero(double mass)
        {
            var m = VanillaMarket();
            m.AverageMass = mass;
            Assert.Equal(WaterMath.MarketFallback.BadMass, WaterMath.MarketPricePerKg(m, 1f, out float perKg));
            Assert.Equal(0f, perKg);
        }

        [Theory]
        [InlineData(0.0, 1.0)]               // an empty collection averages to 0
        [InlineData(-150.0, 1.0)]
        [InlineData(double.NaN, 1.0)]
        [InlineData(150.0, 0.0)]
        [InlineData(150.0, double.NaN)]
        [InlineData(150.0, double.PositiveInfinity)]
        [InlineData(1e300, 1.0)]             // finite in double, infinite as a float price
        public void MarketPricePerKg_rejects_a_price_that_is_not_a_finite_number_above_zero(double price, double modifier)
        {
            var m = VanillaMarket(modifier);
            m.AveragePrice = price;
            Assert.Equal(WaterMath.MarketFallback.BadPrice, WaterMath.MarketPricePerKg(m, 1f, out float perKg));
            Assert.Equal(0f, perKg);
        }

        [Fact]
        public void ChooseWaterPrice_in_GasPrices_mode_ignores_the_market()
        {
            WaterMath.WaterPrice p = WaterMath.ChooseWaterPrice(WaterPriceSource.GasPrices, 5.6f, 1.5f, VanillaMarket(), 1f);
            Assert.False(p.FromMarket);
            Assert.Equal(WaterMath.MarketFallback.None, p.Fallback);
            Assert.Equal(8.4f, p.PerKg, 4);
        }

        [Fact]
        public void ChooseWaterPrice_in_Market_mode_uses_the_market_with_its_own_multiplier()
        {
            WaterMath.WaterPrice p = WaterMath.ChooseWaterPrice(WaterPriceSource.Market, 5.6f, 1.5f, VanillaMarket(1.2), 0.5f);
            Assert.True(p.FromMarket);
            Assert.Equal(WaterMath.MarketFallback.None, p.Fallback);
            Assert.Equal(360f, p.PerKg, 2); // 150 x 1.2 / 0.25 x 0.5; the GasPrices 1.5 plays no part
        }

        [Fact]
        public void ChooseWaterPrice_in_Market_mode_falls_back_to_GasPrices_with_its_multiplier_and_the_reason()
        {
            var m = VanillaMarket();
            m.HasStationPrice = false;
            WaterMath.WaterPrice p = WaterMath.ChooseWaterPrice(WaterPriceSource.Market, 5.6f, 1.5f, m, 1f);
            Assert.False(p.FromMarket);
            Assert.Equal(WaterMath.MarketFallback.NoStationPrice, p.Fallback);
            Assert.Equal(8.4f, p.PerKg, 4);

            m = VanillaMarket();
            m.AverageMass = 0.0;
            p = WaterMath.ChooseWaterPrice(WaterPriceSource.Market, 0f, 2f, m, 1f);
            Assert.False(p.FromMarket);
            Assert.Equal(WaterMath.MarketFallback.BadMass, p.Fallback);
            Assert.Equal(11.2f, p.PerKg, 4); // a missing GasPrices entry still floors at 5.6
        }

        [Fact]
        public void Describe_names_every_fallback_and_the_collection()
        {
            foreach (WaterMath.MarketFallback f in Enum.GetValues(typeof(WaterMath.MarketFallback)))
            {
                Assert.False(string.IsNullOrEmpty(WaterMath.Describe(f, "AnyWater")));
            }
            Assert.Contains("MyWater", WaterMath.Describe(WaterMath.MarketFallback.NoStationPrice, "MyWater"));
            Assert.Contains("MyWater", WaterMath.Describe(WaterMath.MarketFallback.NoCollection, "MyWater"));
        }

        // ---- Kiosk water purchase ----

        [Theory]
        [InlineData(50f, 50f)]
        [InlineData(0.01f, 0.01f)]
        [InlineData(1200.5f, 1200.5f)]
        [InlineData(0f, 0f)]
        [InlineData(0.005f, 0f)]
        [InlineData(0.0001f, 0f)]
        [InlineData(-0.00002f, 0f)]
        [InlineData(-25f, 0f)]   // a mod that removes the slider's clamp: the water row still never sells
        public void KioskPurchaseKg_keeps_real_purchases_and_zeroes_the_rest(float purchased, float expected)
        {
            Assert.Equal(expected, WaterMath.KioskPurchaseKg(purchased), 5);
        }

        [Fact]
        public void KioskPurchaseKg_treats_nan_and_infinity_as_no_purchase()
        {
            Assert.Equal(0f, WaterMath.KioskPurchaseKg(float.NaN));
            Assert.Equal(0f, WaterMath.KioskPurchaseKg(float.PositiveInfinity));
            Assert.Equal(0f, WaterMath.KioskPurchaseKg(float.NegativeInfinity));
        }

        // GUIStationRow.OnSliderChanged with the slider clamped to the fill level: the purchase is
        // fMax * (fOnBoard / fMax) - fOnBoard, which float rounding leaves a few ulps off zero. This
        // checks the rounding is real (some results are negative, which would pay the player) and
        // that the threshold clears every one of them across ship-sized totals.
        [Fact]
        public void KioskPurchaseKg_clears_the_slider_rounding_at_the_fill_level()
        {
            int negatives = 0;
            float worst = 0f;
            for (float max = 25f; max < 65536f; max *= 1.37f)
            {
                for (int i = 1; i <= 400; i++)
                {
                    float onBoard = max * i / 400f;
                    float slider = onBoard / max;
                    float purchased = max * slider - onBoard;
                    if (purchased < 0f)
                    {
                        negatives++;
                    }
                    worst = Math.Max(worst, Math.Abs(purchased));
                    Assert.Equal(0f, WaterMath.KioskPurchaseKg(purchased));
                }
            }
            Assert.True(negatives > 0, "expected float rounding to leave some negative purchases");
            Assert.True(worst < WaterMath.KioskMinPurchaseKg / 2f, $"worst rounding {worst} kg");
        }

        [Fact]
        public void Kiosk_deposits_when_the_water_line_was_paid()
        {
            Assert.True(WaterMath.KioskDeposits(ledgerHooked: true, linePaid: true, lineOwed: false, creditsDropped: true));
        }

        [Fact]
        public void Kiosk_deposits_when_a_sale_in_the_same_submit_covers_the_water()
        {
            // Another mod lets a kiosk row sell: the payer's credits rise, but the water line was paid.
            Assert.True(WaterMath.KioskDeposits(ledgerHooked: true, linePaid: true, lineOwed: false, creditsDropped: false));
        }

        [Fact]
        public void Kiosk_deposits_when_the_water_line_is_carried_as_debt()
        {
            Assert.True(WaterMath.KioskDeposits(ledgerHooked: true, linePaid: false, lineOwed: true, creditsDropped: false));
        }

        [Fact]
        public void Kiosk_does_not_deposit_when_the_water_line_was_never_booked()
        {
            // A refused submit, or a line the ledger dropped. Credits that fell for other rows' sake
            // do not count.
            Assert.False(WaterMath.KioskDeposits(ledgerHooked: true, linePaid: false, lineOwed: false, creditsDropped: false));
            Assert.False(WaterMath.KioskDeposits(ledgerHooked: true, linePaid: false, lineOwed: false, creditsDropped: true));
        }

        [Fact]
        public void Kiosk_without_the_ledger_hook_falls_back_to_the_credits_check()
        {
            Assert.True(WaterMath.KioskDeposits(ledgerHooked: false, linePaid: false, lineOwed: false, creditsDropped: true));
            Assert.False(WaterMath.KioskDeposits(ledgerHooked: false, linePaid: false, lineOwed: false, creditsDropped: false));
            Assert.False(WaterMath.KioskDeposits(ledgerHooked: false, linePaid: true, lineOwed: true, creditsDropped: false));
        }

        // ---- ServingLitres ----

        [Theory]
        [InlineData(0.42f, 0.42f)]
        [InlineData(0.25f, 0.25f)]
        [InlineData(0.1f, 0.25f)]
        [InlineData(0f, 0.25f)]
        [InlineData(-3f, 0.25f)]
        [InlineData(2f, 2f)]
        [InlineData(9f, 2f)]
        public void ServingLitres_clamps_between_item_mass_and_ceiling(float configured, float expected)
        {
            Assert.Equal(expected, WaterMath.ServingLitres(configured), 5);
        }

        [Fact]
        public void ServingLitres_treats_nan_as_the_item_mass()
        {
            Assert.Equal(0.25f, WaterMath.ServingLitres(float.NaN), 5);
            Assert.Equal(2f, WaterMath.ServingLitres(float.PositiveInfinity), 5);
        }

        // ---- DrinksPerDay ----

        [Theory]
        [InlineData(1.0f, 5f, 6f)]
        [InlineData(1.25f, 5f, 6f)]     // the clip at zero: 1.25 still drinks every 4 h
        [InlineData(1.334f, 5f, 8f)]
        [InlineData(2.0f, 5f, 12f)]
        [InlineData(4.0f, 5f, 24f)]
        [InlineData(1.0f, 4f, 6f)]      // the smoothed removal leaves vanilla thirst unchanged
        [InlineData(1.25f, 4f, 7.5f)]   // and makes 1.25 drink 25% more often
        [InlineData(2.0f, 4f, 12f)]
        public void DrinksPerDay_matches_the_hourly_tick(float thirst, float removal, float expected)
        {
            Assert.Equal(expected, WaterMath.DrinksPerDay(thirst, 1f, removal), 2);
        }

        [Fact]
        public void DrinksPerDay_is_zero_without_thirst_and_terminates_at_extreme_thirst()
        {
            Assert.Equal(0f, WaterMath.DrinksPerDay(0f, 1f, 5f), 5);
            Assert.Equal(48f, WaterMath.DrinksPerDay(10f, 1f, 5f), 2); // two drinks an hour
        }

        [Fact]
        public void Default_serving_at_vanilla_thirst_is_about_two_and_a_half_litres_a_day()
        {
            float perDay = WaterMath.DrinksPerDay(1f, 1f, 5f) * WaterMath.ServingLitres(0.42f);
            Assert.InRange(perDay, 2.5f, 2.55f);
        }

        // ---- ReturnedLitres ----

        [Theory]
        [InlineData(0.42f, 0.95f, 0.399f)]
        [InlineData(0.25f, 0f, 0f)]
        [InlineData(0.25f, 1f, 0.25f)]
        [InlineData(0.25f, 3f, 0.25f)]
        [InlineData(0.25f, -1f, 0f)]
        [InlineData(-0.25f, 0.95f, 0f)]
        public void ReturnedLitres_is_the_clamped_share_of_the_drink(float drunk, float share, float expected)
        {
            Assert.Equal(expected, WaterMath.ReturnedLitres(drunk, share), 5);
        }

        [Fact]
        public void ReturnedLitres_never_exceeds_the_drink()
        {
            for (float share = -0.5f; share <= 1.5f; share += 0.05f)
            {
                for (float drunk = 0f; drunk <= 2f; drunk += 0.07f)
                {
                    Assert.True(WaterMath.ReturnedLitres(drunk, share) <= drunk + 1e-6f);
                }
            }
            Assert.Equal(0f, WaterMath.ReturnedLitres(0.42f, float.NaN), 5);
        }

        // ---- Filter life scale ----

        [Fact]
        public void Filter_scale_reads_a_fresh_filter_at_the_configured_life_and_keeps_its_share()
        {
            Assert.Equal(3600f, WaterMath.FilterLitres(6000f, 3600f, 6000f), 2);
            Assert.Equal(1800f, WaterMath.FilterLitres(3000f, 3600f, 6000f), 2);   // half-used stays half-used
            Assert.Equal(6000f, WaterMath.FilterStat(3600f, 3600f, 6000f), 2);
            Assert.Equal(1234f, WaterMath.FilterStat(WaterMath.FilterLitres(1234f, 3600f, 6000f), 3600f, 6000f), 2);
            Assert.Equal(0f, WaterMath.FilterStat(10f, 0f, 6000f), 5);
        }

        // ---- Recycle ----

        private static float RunRecycle(FakeTank waste, FakeTank potable, float maxLitres, float recovery, ref float filter, out float cleaned)
        {
            return WaterMath.Recycle(new List<IWaterTank> { waste }, new List<IWaterTank> { potable }, maxLitres, recovery, ref filter, out cleaned);
        }

        [Fact]
        public void Recycle_is_capped_by_throughput()
        {
            var waste = new FakeTank(100, 2000);
            var potable = new FakeTank(0, 2000);
            float filter = 3600f;
            float processed = RunRecycle(waste, potable, 5f, 0.98f, ref filter, out float cleaned);
            Assert.Equal(5f, processed, 4);
            Assert.Equal(95f, waste.Water, 4);
            Assert.Equal(4.9f, cleaned, 4);
            Assert.Equal(4.9f, potable.Water, 4);
            Assert.Equal(3595f, filter, 3);
        }

        [Fact]
        public void Recycle_is_capped_by_waste_and_by_filter_life()
        {
            var waste = new FakeTank(3, 2000);
            var potable = new FakeTank(0, 2000);
            float filter = 3600f;
            Assert.Equal(3f, RunRecycle(waste, potable, 50f, 0.5f, ref filter, out _), 4);

            var waste2 = new FakeTank(100, 2000);
            var potable2 = new FakeTank(0, 2000);
            float nearlySpent = 2f;
            Assert.Equal(2f, RunRecycle(waste2, potable2, 50f, 0.5f, ref nearlySpent, out _), 4);
            Assert.Equal(0f, nearlySpent, 6); // worn to exactly 0
        }

        [Fact]
        public void Recycle_output_always_fits_the_potable_room()
        {
            var waste = new FakeTank(500, 2000);
            var potable = new FakeTank(70, 75);
            float filter = 3600f;
            float processed = RunRecycle(waste, potable, 100f, 0.5f, ref filter, out float cleaned);
            Assert.Equal(10f, processed, 3);      // 5 L of room at 50% recovery
            Assert.Equal(5f, cleaned, 3);
            Assert.Equal(75f, potable.Water, 3);
            Assert.Equal(490f, waste.Water, 3);
        }

        [Fact]
        public void Recycle_idles_without_filter_waste_or_room()
        {
            float spent = 0f;
            Assert.Equal(0f, RunRecycle(new FakeTank(100, 2000), new FakeTank(0, 2000), 10f, 1f, ref spent, out _), 5);
            float filter = 3600f;
            Assert.Equal(0f, RunRecycle(new FakeTank(0.005f, 2000), new FakeTank(0, 2000), 10f, 1f, ref filter, out _), 5);
            Assert.Equal(0f, RunRecycle(new FakeTank(100, 2000), new FakeTank(75, 75), 10f, 1f, ref filter, out _), 5);
            Assert.Equal(3600f, filter, 3);
        }

        [Fact]
        public void Recycle_processes_tiny_per_tick_amounts()
        {
            // 60 L/day over a 3 s tick at 1x speed: about 0.002 L, well below Epsilon.
            var waste = new FakeTank(100, 2000);
            var potable = new FakeTank(0, 2000);
            float filter = 3600f;
            float step = 60f / 86400f * 3f;
            float processed = RunRecycle(waste, potable, step, 0.98f, ref filter, out float cleaned);
            Assert.Equal(step, processed, 6);
            Assert.Equal(step * 0.98f, cleaned, 6);
            Assert.Equal(step * 0.98f, potable.Water, 6);
        }

        [Fact]
        public void Recycle_at_full_recovery_conserves_water()
        {
            var waste = new FakeTank(40, 2000);
            var potable = new FakeTank(100, 2000);
            float filter = 3600f;
            RunRecycle(waste, potable, 25f, 1f, ref filter, out _);
            Assert.Equal(140f, waste.Water + potable.Water, 3);
        }

        [Fact]
        public void Recycle_fills_potable_tanks_in_list_order()
        {
            var large = new FakeTank(1990, 2000);
            var small = new FakeTank(0, 75);
            var waste = new FakeTank(100, 2000);
            float filter = 3600f;
            WaterMath.Recycle(new List<IWaterTank> { waste }, new List<IWaterTank> { large, small }, 30f, 1f, ref filter, out _);
            Assert.Equal(2000f, large.Water, 3);
            Assert.Equal(20f, small.Water, 3);
        }

        // ---- Conservation: drinking, washing, flushing and recycling never make water ----

        [Theory]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(42)]
        [InlineData(1234)]
        public void Ship_never_ends_with_more_water_than_it_started_with(int seed)
        {
            var rng = new System.Random(seed);
            for (int run = 0; run < 25; run++)
            {
                float serving = WaterMath.ServingLitres((float)(rng.NextDouble() * 2.5));
                float share = (float)(rng.NextDouble() * 1.2 - 0.1);
                float recovery = (float)(0.05 + rng.NextDouble() * 0.95);
                float shower = (float)(1 + rng.NextDouble() * 40);
                float flush = (float)(0.5 + rng.NextDouble() * 6);

                var small = new FakeTank(75, 75, isSmall: true);
                var large = new FakeTank((float)(rng.NextDouble() * 2000), 2000);
                var waste = new FakeTank((float)(rng.NextDouble() * 200), 600);
                var potable = new List<IWaterTank> { small, large };
                var wasteTanks = new List<IWaterTank> { waste };
                float filter = 3600f;
                float start = WaterMath.Total(potable) + waste.Water;
                float previous = start;

                for (int tick = 0; tick < 400; tick++)
                {
                    // A drink: the serving is charged from the tanks at mint; the drink returns its share.
                    if (WaterMath.Total(potable) >= serving)
                    {
                        float drawn = WaterMath.Draw(potable, serving);
                        WaterMath.Deposit(wasteTanks, WaterMath.ReturnedLitres(drawn, share), WaterMath.TinyLitres);
                    }
                    // Now and then a wash and a flush, each banking what it drew.
                    if (tick % 25 == 0)
                    {
                        WaterMath.Deposit(wasteTanks, WaterMath.Draw(potable, shower));
                    }
                    if (tick % 24 == 0)
                    {
                        WaterMath.Deposit(wasteTanks, WaterMath.Draw(potable, flush));
                    }
                    WaterMath.Recycle(wasteTanks, potable, (float)(rng.NextDouble() * 5), recovery, ref filter, out _);

                    float now = WaterMath.Total(potable) + waste.Water;
                    Assert.True(now <= previous + 1e-3f, $"seed {seed} run {run} tick {tick}: {now} after {previous}");
                    Assert.True(small.Water >= 0f && large.Water >= 0f && waste.Water >= 0f);
                    Assert.True(filter >= 0f);
                    previous = now;
                }
                Assert.True(previous <= start + 1e-3f);
            }
        }
    }
}
