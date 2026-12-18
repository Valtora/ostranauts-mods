using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace ShipsWater
{
    // The Ship's Water code mod. Jobs the JSON data layer can't do because they are
    // cross-object, ship-wide logic living in compiled code:
    //   1. Plumbing  - top fixtures (the shower) up from onboard water tanks each tick.
    //   2. Kiosk     - reactivate the refuel panel's dead "Blackwater" row as Potable Water, priced
    //                  from GasPrices or, optionally, the station's cargo market (KioskPatch).
    //   3. Stock     - append our wares to every furnishing/supply/general kiosk pool after
    //                  data load, so shop-mod compatibility no longer depends on load order (KioskStock).
    //   4. Hygiene   - seed the shower into the crew's learned AI (the Abner profile) so they prefer
    //                  it over wipes, and strip the never-autonomous water-wash from the sink (Hygiene).
    //   5. Tap value - price the plumbing's own water servings at 0 to vendors and keep them out of
    //                  stacks of other water, so tap water cannot be resold (TapWaterValue).
    //   6. Drink return - bank a share of every drink taken aboard the player's ships in the waste
    //                  tanks for the recycler (DrinkReturn).
    //   7. Hardware price - scale every Ship's Water hardware item's price by a live multiplier
    //                  (HardwarePrice).
    // The data mod supplies the tanks, the shower, the StatLiqH2O stat, and the IsVesselWater flag;
    // this plugin wires the systemic behaviour on top.
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.ostranauts.shipswater";
        public const string PluginName = "Ship's Water";
        public const string PluginVersion = "0.16.13";

        // On-screen name of the AllowSinkDrinking entry (its key is still "Allow Drinking From Sink").
        public const string SinkSettingName = "Plumb Sink To Tanks";

        public static ManualLogSource Log;
        public static ConfigEntry<WaterPriceSource> WaterPriceSource;
        public static ConfigEntry<float> WaterPriceMultiplier;
        public static ConfigEntry<float> MarketWaterPriceMultiplier;
        public static ConfigEntry<string> MarketWaterCollection;
        public static ConfigEntry<float> HardwarePriceMultiplier;
        public static ConfigEntry<bool> TapWaterNoResale;
        public static ConfigEntry<float> ThirstMultiplier;
        public static ConfigEntry<float> WaterPerDrink;
        public static ConfigEntry<float> DrinkWaterReturned;
        public static ConfigEntry<float> WaterFilterLife;
        public static ConfigEntry<float> ShowerWaterLitres;
        public static ConfigEntry<float> ToiletFlushLitres;
        public static ConfigEntry<bool> AllowSinkDrinking;
        public static ConfigEntry<DrinkPriority> DrinkWaterPriority;
        public static ConfigEntry<bool> CrewPreferShower;
        public static ConfigEntry<float> SmallTankLitres;
        public static ConfigEntry<float> MediumTankLitres;
        public static ConfigEntry<float> LargeTankLitres;
        public static ConfigEntry<float> WasteTankLitres;
        public static ConfigEntry<float> MediumWasteTankLitres;
        public static ConfigEntry<float> SmallWasteTankLitres;
        public static ConfigEntry<float> PlumbingInterval;
        public static ConfigEntry<float> DerelictTankChance;
        public static ConfigEntry<float> DerelictLargeTankChance;
        public static ConfigEntry<bool> VerboseLogging;
        public static ConfigEntry<bool> HygieneDebug;
        public static ConfigEntry<bool> DrinkDebug;
        public static ConfigEntry<bool> DebugFillWaterTanks;
        public static ConfigEntry<bool> DebugClearWasteTanks;
        public static ConfigEntry<float> RecyclerThroughputPerDay;
        public static ConfigEntry<float> RecyclerRecovery;
        public static ConfigEntry<float> DerelictWasteTankChance;
        public static ConfigEntry<float> DerelictRecyclerChance;
        public static ConfigEntry<float> DerelictRecyclerBrokenChance;
        public static ConfigEntry<float> DerelictRecyclerFilterChance;
        public static ConfigEntry<float> DerelictSpareFilterChance;
        public static ConfigEntry<bool> DebugResetConfig;

        // Config self-heal bookkeeping. _configVersion records the version that last wrote the file
        // (used to refresh it on update); _defaultsRevision records which default moves the file has
        // already had (MigrateRevisionedDefaults); _applyingReset guards the SettingChanged cascade
        // during a bulk reset. See the tail of Awake and ResetConfigToDefaults.
        private static ConfigEntry<string> _configVersion;
        private static ConfigEntry<int> _defaultsRevision;
        private static bool _applyingReset;

        private float _timer;

        // On-screen layout for the config manager (see ConfigurationManagerAttributes). The manager lists
        // sections alphabetically and entries by Order, higher first. The Debug section shows under this
        // name, which sorts last, and the one-entry Plumbing section is shown inside it. Display only:
        // every entry keeps its saved section and key.
        internal const string ToolsCategory = "Tools and Debug";

        private static ConfigurationManagerAttributes Ui(int order, bool advanced = false, string category = null,
            string dispName = null, bool hideDefault = false)
        {
            return new ConfigurationManagerAttributes
            {
                Order = order,
                IsAdvanced = advanced ? (bool?)true : null,
                Category = category,
                DispName = dispName,
                HideDefaultButton = hideDefault ? (bool?)true : null,
            };
        }

        private void Awake()
        {
            Log = Logger;

            // Hidden internal stamp: the version that last wrote this file. Bound first so it exists
            // for the self-heal at the end of Awake. Browsable=false keeps it out of the tuning UI.
            _configVersion = Config.Bind(
                "Meta",
                "Config Version",
                "",
                new ConfigDescription(
                    "Internal bookkeeping: the Ship's Water version that last wrote this file. Do not edit.",
                    null,
                    new ConfigurationManagerAttributes { Browsable = false }));

            // Hidden internal stamp: the last default move this file has had. See
            // MigrateRevisionedDefaults for why it is separate from the version stamp.
            _defaultsRevision = Config.Bind(
                "Meta",
                "Defaults Revision",
                0,
                new ConfigDescription(
                    "Internal bookkeeping: which Ship's Water default changes this file has already been given. Do not edit.",
                    null,
                    new ConfigurationManagerAttributes { Browsable = false }));

            // Descriptions state the default, the unit and range, what the setting does and when a change
            // takes effect. The config manager shows sections alphabetically and, inside each, entries by
            // Order (higher first): see Ui() and ToolsCategory below.

            // ---- Kiosk ----

            // The four water price entries are read by KioskPatch.WaterPrice on every SetupFields, so
            // they need no SettingChanged handler. The enum is qualified because the field shares its name.
            WaterPriceSource = Config.Bind(
                "Kiosk",
                "Water Price Source",
                global::ShipsWater.WaterPriceSource.GasPrices,
                new ConfigDescription(
                    "Where the refuel kiosk's water price comes from. GasPrices (default): the game's own water price, "
                    + "5.6 cr per kg in the base game, times Water Price Multiplier. Market: what the station's cargo "
                    + "market charges for drinking water, per kg, times Market Water Price Multiplier. In the base game "
                    + "that is 600 cr per kg, moved up or down by the station's supply and demand. Choose Market if "
                    + "another mod sets prices through the cargo market. At a station whose market does not trade "
                    + "water, or that has no market, the kiosk uses the GasPrices price. The kiosk row reads Potable "
                    + "Water (kg, market) while the market price is in use. Takes effect the next time you open the "
                    + "refuel panel.",
                    null,
                    Ui(25)));

            WaterPriceMultiplier = Config.Bind(
                "Kiosk",
                "Water Price Multiplier",
                1.5f,
                new ConfigDescription(
                    "Used when Water Price Source is GasPrices, and at stations where Market cannot find a price. What "
                    + "the refuel kiosk charges for potable water, as a multiple of the game's own water price (5.6 cr "
                    + "per kg in the base game). Default 1.5, which is 8.4 cr per kg. Range 0.1 to 120. At about 107 the "
                    + "price matches the base game's bottled water ration (600 cr per kg). Takes effect the next time "
                    + "you open the refuel panel.",
                    new AcceptableValueRange<float>(0.1f, 120f),
                    Ui(20)));

            MarketWaterPriceMultiplier = Config.Bind(
                "Kiosk",
                "Market Water Price Multiplier",
                1.0f,
                new ConfigDescription(
                    "Used only when Water Price Source is Market. What the refuel kiosk charges for potable water, as a "
                    + "multiple of the station's cargo market price for it. Default 1.0, the market price. Range 0.01 "
                    + "to 10. The base game's market price is about 600 cr per kg, so 0.01 gives about 6 cr per kg, "
                    + "close to the GasPrices default. Takes effect the next time you open the refuel panel.",
                    new AcceptableValueRange<float>(WaterMath.MinMarketPriceMultiplier, WaterMath.MaxMarketPriceMultiplier),
                    Ui(18)));

            MarketWaterCollection = Config.Bind(
                "Kiosk",
                "Market Water Collection",
                "AnyWater",
                new ConfigDescription(
                    "Used only when Water Price Source is Market. The name of the cargo market goods category "
                    + "(CoCollection) the kiosk takes its water price from. Default AnyWater, the base game's drinking "
                    + "water. Change it only if a mod replaces AnyWater with a water category of its own. A station "
                    + "whose market does not trade that category gets the GasPrices price. Takes effect the next time "
                    + "you open the refuel panel.",
                    null,
                    Ui(17, advanced: true)));

            // Read live by HardwarePrice's GetBasePrice postfix, so it needs no SettingChanged handler.
            HardwarePriceMultiplier = Config.Bind(
                "Kiosk",
                "Hardware Price Multiplier",
                1.0f,
                new ConfigDescription(
                    "Multiplies the price of every Ship's Water item: water and waste tanks, the shower, the recycler "
                    + "and filters, new or damaged. Vendors charge and pay this multiple of their usual price. Default "
                    + "1.0, where the base prices are 150, 600 and 1,350 cr for the Small, Medium and Large Water Tank, "
                    + "120, 480 and 1,080 cr for the waste tanks, 600 cr for the shower, 7,000 cr for the recycler and "
                    + "450 cr for a filter, before each vendor's markup. Range 0.1 to 10. Water bought at the refuel "
                    + "kiosk is set by Water Price Source and its multipliers instead. Applies at once, to items you "
                    + "already have too.",
                    new AcceptableValueRange<float>(WaterMath.MinHardwarePriceMultiplier, WaterMath.MaxHardwarePriceMultiplier),
                    Ui(15)));

            // Read live by TapWaterValue's two postfixes, so it needs no SettingChanged handler.
            TapWaterNoResale = Config.Bind(
                "Kiosk",
                "Tap Water Has No Resale Value",
                true,
                new ConfigDescription(
                    "On (default): water from your ships' sinks and tank fountains, and from the sinks this mod keeps "
                    + "stocked at docked stations, is worth 0 cr to vendors. It drinks the same, and it does not stack "
                    + "with water you buy or find, so that water keeps its price. Off: tap water has the base game's "
                    + "value of 150 cr a serving and stacks with other water. A serving costs you about 3.5 cr of tank "
                    + "water, and station servings are free, so with this off you can sell tap water for up to about "
                    + "150 cr a serving. Applies at once.",
                    null,
                    Ui(10)));

            // ---- Balance ----

            // The key keeps its name so saved values survive; the default moved from 1.25 to vanilla in the
            // balance pass (MigrateBalanceDefaults), and drinking volume became Water Per Drink. The loot
            // it rewrites is global, so it reaches every character in the game (Balance.ApplyLoots).
            ThirstMultiplier = Config.Bind(
                "Balance",
                "Thirst Multiplier",
                1.0f,
                new ConfigDescription(
                    "How fast characters get thirsty, as a multiple of the base game. Default 1.0: someone with no "
                    + "water dies of thirst in about 72 hours. At 2.0 it is about 36 hours and they drink twice as "
                    + "often. 0 means nobody gets thirsty. Range 0 to 10. This affects every character in the game, "
                    + "station NPCs included, not only your crew. Above about 3, crew drink often enough to stay sated "
                    + "and skip meals, so their nutrition slowly falls. What each drink costs your tanks is set by "
                    + "Water Per Drink. Applies at once.",
                    new AcceptableValueRange<float>(0f, 10f),
                    Ui(60)));

            // Read live by Plumbing.StockDispenser (Balance.DrinkLitres) for each serving it mints.
            WaterPerDrink = Config.Bind(
                "Balance",
                "Water Per Drink",
                0.42f,
                new ConfigDescription(
                    "Litres of tank water each drink from a ship sink or tank fountain costs. Default 0.42: at "
                    + "base-game thirst a crew member drinks about six times a day, so about 2.5 L, NASA's daily "
                    + "allowance for drinking and food water. Range 0.25 to 2.0. Water rations and bottled water still "
                    + "hold 0.25 L. Applies from the next serving.",
                    new AcceptableValueRange<float>(WaterMath.VanillaServingLitres, WaterMath.MaxServingLitres),
                    Ui(50)));

            ShowerWaterLitres = Config.Bind(
                "Balance",
                "Water Usage Per Shower",
                6f,
                new ConfigDescription(
                    "Litres one shower takes from your tanks. Default 6, about the water-limited shower NASA tested "
                    + "for long missions. Range 1 to 150. Nobody can shower while your tanks hold less than this in "
                    + "total. All of it goes to your waste tanks if you have one. Applies at once, and shower "
                    + "descriptions update.",
                    new AcceptableValueRange<float>(1f, 150f),
                    Ui(40)));

            ToiletFlushLitres = Config.Bind(
                "Balance",
                "Water Usage Per Flush",
                1f,
                new ConfigDescription(
                    "Litres one toilet flush takes from your tanks. Default 1, about what a spacecraft or aircraft "
                    + "vacuum toilet uses. Range 0.5 to 20 (an Earth cistern uses about 6). All of it goes to your "
                    + "waste tanks if you have one. Applies at once.",
                    new AcceptableValueRange<float>(0.5f, 20f),
                    Ui(30)));

            // The key keeps its pre-v0.16.9 name so saved values survive; the config manager shows
            // SinkSettingName instead, because the old name read as "off blocks the sink", which it never
            // did (two players reported the sink as broken with this off).
            AllowSinkDrinking = Config.Bind(
                "Balance",
                "Allow Drinking From Sink",
                true,
                new ConfigDescription(
                    "On (default): ship sinks refill from your water tanks one serving at a time and show a Plumbed "
                    + "tag. Each serving costs Water Per Drink. Off: sinks keep the water they already hold and are "
                    + "never refilled, as in the base game. The shower, toilet and tank fountains are not affected. "
                    + "Applies within a few seconds.",
                    null,
                    Ui(20, dispName: SinkSettingName)));

            DrinkWaterPriority = Config.Bind(
                "Balance",
                "Drink Water Priority",
                DrinkPriority.FountainFirst,
                new ConfigDescription(
                    "Where thirsty crew look for water first. FountainFirst (default): a tank fountain or plumbed sink "
                    + "on the ship, then water in their pockets, then stored bottles. InventoryFirst: pockets, then the "
                    + "fountain, then stored bottles, which suits long salvage or mining trips. Nearest: the base game's "
                    + "search, which takes the first water it finds, not always the closest. On your ships, crew with "
                    + "no reachable water wait instead of walking to alcohol. Applies at once.",
                    null,
                    Ui(10)));

            // Read live by Hygiene (the profile seed and the per-tick pin); the SettingChanged handler
            // re-applies the profile at once.
            CrewPreferShower = Config.Bind(
                "Balance",
                "Crew Prefer Shower",
                true,
                new ConfigDescription(
                    "On (default): crew on your ships choose the shower over wipes whenever one is installed, has water "
                    + "and is free, and use wipes otherwise. Off: crew clean up as in the base game, with wipes, and "
                    + "shower only when you order it. Turning it off removes the shower from each crew member's learned "
                    + "habits and puts wipes back at the base game's starting value; crew you hire later start as in "
                    + "the base game. Applies within a few seconds.",
                    null,
                    Ui(5)));

            // ---- Tanks ----

            SmallTankLitres = Config.Bind(
                "Tanks",
                "Small Tank Capacity",
                75f,
                new ConfigDescription(
                    "Capacity of the Small (1x1) Water Tank, in litres. Default 75. Range 5 to 1000. Lowering it never "
                    + "removes water: a tank holding more than the new capacity keeps it and is drawn from as usual, "
                    + "but takes in no more until use brings it under the limit. The item description updates to match. "
                    + "Applies at once.",
                    new AcceptableValueRange<float>(5f, 1000f),
                    Ui(60)));

            MediumTankLitres = Config.Bind(
                "Tanks",
                "Medium Tank Capacity",
                600f,
                new ConfigDescription(
                    "Capacity of the Medium (2x2) Water Tank, in litres. Default 600. Range 10 to 3000. Lowering it "
                    + "never removes water: a tank holding more than the new capacity keeps it and is drawn from as "
                    + "usual, but takes in no more until use brings it under the limit. The item description updates "
                    + "to match. Applies at once.",
                    new AcceptableValueRange<float>(10f, 3000f),
                    Ui(50)));

            LargeTankLitres = Config.Bind(
                "Tanks",
                "Large Tank Capacity",
                2000f,
                new ConfigDescription(
                    "Capacity of the Large (3x3) Water Tank, in litres. Default 2000. Range 50 to 5000. Lowering it "
                    + "never removes water: a tank holding more than the new capacity keeps it and is drawn from as "
                    + "usual, but takes in no more until use brings it under the limit. The item description updates "
                    + "to match. Applies at once.",
                    new AcceptableValueRange<float>(50f, 5000f),
                    Ui(40)));

            // The key is the 3x3's original name; the panel shows it as "Large Waste Tank Capacity" so
            // it sorts and reads beside the other two waste sizes.
            WasteTankLitres = Config.Bind(
                "Tanks",
                "Waste Tank Capacity",
                2000f,
                new ConfigDescription(
                    "Capacity of the Waste Water Tank (the 3x3), in litres. Default 2000. Range 50 to 5000. Lowering "
                    + "it never removes waste water: a tank holding more than the new capacity keeps it and the "
                    + "recycler still draws from it, but it takes in no more until the recycler brings it under the "
                    + "limit. The item description updates to match. Applies at once.",
                    new AcceptableValueRange<float>(50f, 5000f),
                    Ui(10, dispName: "Large Waste Tank Capacity")));

            MediumWasteTankLitres = Config.Bind(
                "Tanks",
                "Medium Waste Tank Capacity",
                600f,
                new ConfigDescription(
                    "Capacity of the Medium (2x2) Waste Water Tank, in litres. Default 600. Range 10 to 3000. Lowering "
                    + "it never removes waste water: a tank holding more than the new capacity keeps it and the "
                    + "recycler still draws from it, but it takes in no more until the recycler brings it under the "
                    + "limit. The item description updates to match. Applies at once.",
                    new AcceptableValueRange<float>(10f, 3000f),
                    Ui(20)));

            SmallWasteTankLitres = Config.Bind(
                "Tanks",
                "Small Waste Tank Capacity",
                75f,
                new ConfigDescription(
                    "Capacity of the Small (1x1) Waste Water Tank, in litres. Default 75. Range 5 to 1000. Lowering it "
                    + "never removes waste water: a tank holding more than the new capacity keeps it and the recycler "
                    + "still draws from it, but it takes in no more until the recycler brings it under the limit. The "
                    + "item description updates to match. Applies at once.",
                    new AcceptableValueRange<float>(5f, 1000f),
                    Ui(30)));

            // ---- Plumbing (shown under Tools and Debug) ----

            // The key keeps its original name; it has always driven the whole plumbing, recycler and
            // hygiene tick (Update), not only fixture refills. The range topped out at 30 s until the
            // balance pass; nothing depends on a longer tick, and BepInEx clamps a saved value above 10
            // down to 10 on load.
            PlumbingInterval = Config.Bind(
                "Plumbing",
                "Refill Interval Seconds",
                3.0f,
                new ConfigDescription(
                    "How often, in real seconds, the plumbing update runs. Each update restocks sinks and fountains, "
                    + "charges showers and flushes to your tanks, runs the recycler and applies Crew Prefer Shower. "
                    + "Default 3. Range 0.5 to 10. Shorter values refill fountains sooner and cost more processor time "
                    + "on big ships. Longer values make fountains and showers lag, most of all when you speed up time. "
                    + "Recycler output follows game time and does not change with this. Applies at once.",
                    new AcceptableValueRange<float>(0.5f, 10f),
                    Ui(30, advanced: true, category: ToolsCategory, dispName: "Plumbing Update Interval (seconds)")));

            // ---- Salvage ----
            // Each derelict rolls once, on its first full load (DerelictSpawn, gated on Ship.bPrefill), and
            // keeps the result, so these only reach derelicts the player has not visited yet.

            DerelictTankChance = Config.Bind(
                "Salvage",
                "Derelict Tank Chance",
                0.3f,
                new ConfigDescription(
                    "Chance, from 0 to 1, that a derelict has a part-filled water tank aboard. Default 0.3. Each "
                    + "derelict rolls once, on your first visit, and keeps the result, so a change only affects "
                    + "derelicts you have not visited yet.",
                    new AcceptableValueRange<float>(0f, 1f),
                    Ui(60)));

            DerelictLargeTankChance = Config.Bind(
                "Salvage",
                "Derelict Large Tank Chance",
                0.25f,
                new ConfigDescription(
                    "When a derelict gets a water or waste tank, the chance, from 0 to 1, that it is a bulk tank. "
                    + "Default 0.25. A bulk tank is the Large 3x3 where a 3x3 bay is free, the Medium 2x2 where only a "
                    + "2x2 is, and a Small otherwise. Only affects derelicts you have not visited yet.",
                    new AcceptableValueRange<float>(0f, 1f),
                    Ui(50)));

            DerelictWasteTankChance = Config.Bind(
                "Salvage",
                "Derelict Waste Tank Chance",
                0.15f,
                new ConfigDescription(
                    "Chance, from 0 to 1, that a derelict has an empty Waste Water Tank aboard. Default 0.15. Only "
                    + "affects derelicts you have not visited yet.",
                    new AcceptableValueRange<float>(0f, 1f),
                    Ui(40)));

            DerelictRecyclerChance = Config.Bind(
                "Salvage",
                "Derelict Recycler Chance",
                0.10f,
                new ConfigDescription(
                    "Chance, from 0 to 1, that a derelict has a Water Recycler aboard. Default 0.1. Only affects "
                    + "derelicts you have not visited yet.",
                    new AcceptableValueRange<float>(0f, 1f),
                    Ui(30)));

            DerelictRecyclerBrokenChance = Config.Bind(
                "Salvage",
                "Derelict Recycler Broken Chance",
                0.30f,
                new ConfigDescription(
                    "When a derelict has a recycler, the chance, from 0 to 1, that it is damaged and needs repair "
                    + "before use. Default 0.3. Only affects derelicts you have not visited yet.",
                    new AcceptableValueRange<float>(0f, 1f),
                    Ui(20, advanced: true)));

            // Default 0.33 until the filter pass (MigrateRevisionedDefaults moves an untouched 0.33).
            DerelictRecyclerFilterChance = Config.Bind(
                "Salvage",
                "Derelict Recycler Filter Chance",
                0.75f,
                new ConfigDescription(
                    "When a derelict has a working recycler, the chance, from 0 to 1, that it comes with a used Water "
                    + "Filter loaded. That filter holds 25% to 100% of a new one's life (about 33 to 130 L at the "
                    + "default Filter Life). Default 0.75. Only affects derelicts you have not visited yet.",
                    new AcceptableValueRange<float>(0f, 1f),
                    Ui(10, advanced: true)));

            // A top-level roll like the tank, waste tank and recycler ones, so it is not advanced.
            DerelictSpareFilterChance = Config.Bind(
                "Salvage",
                "Derelict Spare Filter Chance",
                0.35f,
                new ConfigDescription(
                    "Chance, from 0 to 1, that a derelict has 1 to 3 spare Water Filters lying loose aboard. Each holds "
                    + "40% to 100% of a new filter's life (52 to 130 L at the default Filter Life). Default 0.35: at the "
                    + "defaults, boarding about four derelicts a month finds enough filters to run a one-crew recycler. "
                    + "Only affects derelicts you have not visited yet.",
                    new AcceptableValueRange<float>(0f, 1f),
                    Ui(25)));

            // ---- Recycler ----

            RecyclerThroughputPerDay = Config.Bind(
                "Recycler",
                "Water Processed Per Day",
                60f,
                new ConfigDescription(
                    "Litres of waste water one Water Recycler processes in a game day. Default 60: at default water use "
                    + "each crew member sends about 9 L a day to the waste tanks, so one recycler keeps up with about "
                    + "six crew. Range 1 to 2000. Each recycler you install adds this much. Applies at once.",
                    new AcceptableValueRange<float>(1f, 2000f),
                    Ui(40)));

            RecyclerRecovery = Config.Bind(
                "Recycler",
                "Recovery Fraction",
                0.98f,
                new ConfigDescription(
                    "Share of the waste water the recycler processes that comes back as drinkable water; the rest is "
                    + "lost. 0.98 means 98%. Default 0.98, what the ISS reaches with its brine processor (0.93 without "
                    + "it). Range 0.05 to 1. Applies at once, and recycler descriptions update.",
                    new AcceptableValueRange<float>(0.05f, 1f),
                    Ui(30)));

            // Read live by the recycler tick, the filter's tooltip gauge and the filter descriptions. The
            // default was 3600 (range 500-20000) until the filter pass made filters a regular purchase or
            // find; MigrateRevisionedDefaults moves an untouched 3600.
            WaterFilterLife = Config.Bind(
                "Recycler",
                "Filter Life",
                130f,
                new ConfigDescription(
                    "Litres of waste water one Water Filter processes before it is spent. Default 130: each crew member "
                    + "sends about 9 L a day to the waste tanks, so a filter lasts about two weeks for one crew member "
                    + "and two days for six. 3600 is about where the ISS filter bed first breaks through. Range 50 to "
                    + "20000. Changing it rescales every filter, including loaded and stored ones, so a half-used filter "
                    + "stays half-used. Applies at once, and filter descriptions update.",
                    new AcceptableValueRange<float>(Balance.MinFilterLifeLitres, Balance.MaxFilterLifeLitres),
                    Ui(20)));

            // Read live by DrinkReturn's postfix, so it needs no SettingChanged handler.
            DrinkWaterReturned = Config.Bind(
                "Recycler",
                "Drinking Water Returned As Waste",
                0.95f,
                new ConfigDescription(
                    "Share of each drink taken aboard your ships that ends up in your waste tanks, as urine and as "
                    + "moisture condensed from breath and sweat. Default 0.95 (95%). It returns at most what the drink "
                    + "held, from a tap or a ration. Drinks taken anywhere else return nothing, and with no Waste Water "
                    + "Tank aboard the water is lost. 0 turns it off. Applies at once.",
                    new AcceptableValueRange<float>(0f, 1f),
                    Ui(10)));

            // ---- Debug (shown as Tools and Debug) ----

            DebugFillWaterTanks = Config.Bind(
                "Debug",
                "Fill All Water Tanks",
                false,
                new ConfigDescription(
                    "Tick to fill every installed water tank on your ships to its capacity. It unticks itself. Ticked "
                    + "at the main menu, it runs as soon as a game loads. Only a tick in this menu works; editing the "
                    + "config file does nothing.",
                    null,
                    Ui(60, category: ToolsCategory, hideDefault: true)));

            DebugClearWasteTanks = Config.Bind(
                "Debug",
                "Clear All Waste Tanks",
                false,
                new ConfigDescription(
                    "Tick to empty every installed Waste Water Tank on your ships. It unticks itself. Ticked at the main "
                    + "menu, it runs as soon as a game loads. Only a tick in this menu works; editing the config file "
                    + "does nothing.",
                    null,
                    Ui(50, category: ToolsCategory, hideDefault: true)));

            DebugResetConfig = Config.Bind(
                "Debug",
                "Reset All Settings To Defaults",
                false,
                new ConfigDescription(
                    "Tick to set every Ship's Water setting back to this version's default. It unticks itself. It does "
                    + "the same as deleting the config file, but keeps the file. Your tanks keep all their water, even "
                    + "where a capacity drops below what a tank holds.",
                    null,
                    Ui(40, category: ToolsCategory, hideDefault: true)));

            // Off by default since the balance pass (MigrateBalanceDefaults moves an untouched 'on').
            VerboseLogging = Config.Bind(
                "Debug",
                "Verbose Logging",
                false,
                new ConfigDescription(
                    "Off by default. When on, the BepInEx log gets extra detail on derelict salvage rolls, the "
                    + "recycler's state, each ship's water tanks and which shop lists were stocked. Turn it on when you "
                    + "report a problem. Applies at once.",
                    null,
                    Ui(20, advanced: true, category: ToolsCategory)));

            HygieneDebug = Config.Bind(
                "Debug",
                "Hygiene AI Debug",
                false,
                new ConfigDescription(
                    "Off by default. When on, the log gets a line each time a dirty crew member's shower situation "
                    + "changes: their hygiene and shift, whether a shower was usable, and why not. Use it if crew choose "
                    + "wipes over the shower. Applies at once.",
                    null,
                    Ui(10, advanced: true, category: ToolsCategory)));

            DrinkDebug = Config.Bind(
                "Debug",
                "Drink AI Debug",
                false,
                new ConfigDescription(
                    "Off by default. When on, the log gets a Drink line for each drink decision: who drank, the Drink "
                    + "Water Priority mode, whether they carried water, whether a ship tap was reachable, where the "
                    + "water came from and why. It also logs how much of each drink went to the waste tanks. Use it "
                    + "when crew ignore a fountain. Applies at once.",
                    null,
                    Ui(5, advanced: true, category: ToolsCategory)));

            // Self-resetting triggers must never load armed. A stale 'true' in the .cfg (hand-edited,
            // or persisted by a save racing a trigger) binds silently - Config.Bind fires no
            // SettingChanged - so the checkbox renders already-ON and the user's first click turns it
            // OFF as a no-op, reading as "the trigger does nothing". Disarm them before the handler
            // below is attached; setting false->false fires nothing, true->false fires into no handler.
            DisarmStaleTrigger(DebugFillWaterTanks);
            DisarmStaleTrigger(DebugClearWasteTanks);
            DisarmStaleTrigger(DebugResetConfig);

            // Runs before the SettingChanged handler is attached and before the self-heal below stamps
            // the new version, so it sees the version that last wrote the file.
            MigrateTankDefaults();
            MigrateSinkDefault();
            MigrateBalanceDefaults();
            MigrateRevisionedDefaults();

            ApplyPatches();

            // Not Harmony patches: these run off DataHandler.LoadComplete, the game's own "all mod
            // data merged" signal. VersionCheck confirms the DLL and the data pack are the same
            // release (they ship through different pipelines and have drifted before); Balance
            // rewrites the hydration tick, drink and toilet loots; JobSpeed matches the install and repair
            // job rates to vanilla's; Hygiene seeds the shower into the crew's learned AI so they
            // prefer it over wipes.
            VersionCheck.Install();
            KioskStock.Install();
            Balance.Install();
            JobSpeed.Install();
            Descriptions.Install();
            Hygiene.Install();

            // Let a config-manager slider re-tune the cost loots live, without a restart. Tank
            // capacities are read live by the kiosk/plumbing, so they need no re-apply, but the item
            // descriptions quote them and are re-stamped.
            Config.SettingChanged += (sender, args) =>
            {
                // During a bulk reset every entry changes in turn; ignore that cascade here (the
                // reset re-applies the loots once itself at the end) so we don't do it N times.
                if (_applyingReset)
                {
                    return;
                }

                if (args.ChangedSetting == ThirstMultiplier
                    || args.ChangedSetting == ShowerWaterLitres
                    || args.ChangedSetting == ToiletFlushLitres)
                {
                    Balance.ApplyLoots();
                }

                if (Descriptions.Quotes(args.ChangedSetting))
                {
                    Descriptions.Apply();
                }

                if (args.ChangedSetting == CrewPreferShower)
                {
                    Hygiene.ApplyProfile(); // crew aboard are pinned or unpinned on the next tick
                }

                if (args.ChangedSetting == DebugFillWaterTanks && DebugFillWaterTanks.Value)
                {
                    Plumbing.DebugFillAllWaterTanks();
                    DebugFillWaterTanks.Value = false; // self-resetting trigger, not a persistent toggle
                }
                else if (args.ChangedSetting == DebugClearWasteTanks && DebugClearWasteTanks.Value)
                {
                    Plumbing.DebugClearAllWasteTanks();
                    DebugClearWasteTanks.Value = false; // self-resetting trigger, not a persistent toggle
                }
                else if (args.ChangedSetting == DebugResetConfig && DebugResetConfig.Value)
                {
                    ResetConfigToDefaults();
                }
            };

            // Config self-heal. On a version change, force a re-save so the file's header and its set
            // of keys always match the loaded DLL - new options appear, removed ones are pruned, and
            // the "created by plugin vX" header updates - even in a release that only retuned values
            // (which BepInEx would not otherwise re-save). User values are preserved; to pull this
            // version's *default* values instead, tick 'Reset All Settings To Defaults' in Debug.
            if (_configVersion.Value != PluginVersion)
            {
                string from = string.IsNullOrEmpty(_configVersion.Value) ? "new install" : "v" + _configVersion.Value;
                _configVersion.Value = PluginVersion;
                Config.Save();
                Log.LogInfo($"Config refreshed ({from} -> v{PluginVersion}); your settings were preserved. "
                    + $"Tick 'Reset All Settings To Defaults' in the {ToolsCategory} section for this version's defaults.");
            }

            // The two drinking knobs are reported under the names the config manager shows, because
            // this line is the first thing a bug report is read for and neither knob shows up anywhere
            // else in the log. Both are behaviour-shaping and both are easy to mistake for a fault:
            // "my sink doesn't draw from the tanks" is nearly always the sink setting switched off (the
            // sink then stays vanilla and is never refilled, so nothing about the symptom hints at a
            // setting), and "my crew ignore the fountain" is Drink Water Priority. The tap water value is
            // here for the same reason: "my water sells for 0" and "water won't stack" are that setting.
            // Printing the values makes them self-diagnosing from an attached log, with no round trip.
            Log.LogInfo($"{PluginName} {PluginVersion} loaded. Water price source {WaterPriceSource.Value}: "
                + $"x{WaterPriceMultiplier.Value} of GasPrices H2O, market x{MarketWaterPriceMultiplier.Value} of "
                + $"'{MarketWaterCollection.Value}'; "
                + $"hardware price x{Balance.HardwarePriceMultiplier()}, "
                + $"{TapWaterNoResale.Definition.Key}={(TapWaterNoResale.Value ? "on" : "off")}, plumbing every {PlumbingInterval.Value}s; "
                + $"thirst x{ThirstMultiplier.Value}, {Balance.DrinkLitres()} L per drink, shower {ShowerWaterLitres.Value} L, "
                + $"toilet {ToiletFlushLitres.Value} L; {SinkSettingName}={(AllowSinkDrinking.Value ? "on" : "off")}, "
                + $"Drink Water Priority={DrinkWaterPriority.Value}, Crew Prefer Shower={(CrewPreferShower.Value ? "on" : "off")}; "
                + $"drinking water returned as waste x{Balance.DrinkReturnShare()}, "
                + $"recycler {RecyclerThroughputPerDay.Value} L/day at {RecyclerRecovery.Value}, filter life {Balance.FilterLifeLitres()} L.");
        }

        // Harmony.CreateAndPatchAll is all-or-nothing: one patch whose target a game update removed
        // throws out of PatchAll, skipping every patch class after it and the rest of Awake (1.0.1.6 did
        // this to v0.16.2 via FindItem). Patch class by class instead, so a missing target costs only
        // that feature and is named in the log. The drink priority is applied by hand because its
        // target differs between game builds (DrinkPatch.Install), the tap water value because its
        // two patches depend on each other and each checks its exact signature first (TapWaterValue.Install),
        // and the drinking water return because its target runs every interaction in the game and is
        // checked by exact signature and members first (DrinkReturn.Install), and the hardware price
        // because it patches the same GetBasePrice behind the same signature check (HardwarePrice.Install).
        private static void ApplyPatches()
        {
            Harmony harmony = new Harmony(PluginGuid);
            foreach (System.Type type in AccessTools.GetTypesFromAssembly(typeof(Plugin).Assembly))
            {
                if (!System.Attribute.IsDefined(type, typeof(HarmonyPatch), false))
                {
                    continue;
                }
                try
                {
                    harmony.CreateClassProcessor(type).Patch();
                }
                catch (System.Exception e)
                {
                    Log.LogError($"Patch {type.FullName} failed; that feature is off this session, the rest of the mod still loads. "
                        + "This usually means a game update changed the method it patches: " + e);
                }
            }
            try
            {
                DrinkPatch.Install(harmony);
            }
            catch (System.Exception e)
            {
                Log.LogError("Drink priority patch failed; crew drink the vanilla way this session: " + e);
            }
            try
            {
                TapWaterValue.Install(harmony);
            }
            catch (System.Exception e)
            {
                Log.LogError("Tap water value patch failed; tap water keeps its vanilla value this session: " + e);
            }
            try
            {
                DrinkReturn.Install(harmony);
            }
            catch (System.Exception e)
            {
                Log.LogError("Drinking water return patch failed; drinks add nothing to the waste tanks this session: " + e);
            }
            try
            {
                HardwarePrice.Install(harmony);
            }
            catch (System.Exception e)
            {
                Log.LogError("Hardware price patch failed; Hardware Price Multiplier has no effect this session: " + e);
            }
        }

        // A trigger entry that loaded as ON from the config file was never fired (binding raises no
        // SettingChanged); reset it to OFF and tell the log why, so "I set it to true in the file
        // and nothing happened" self-diagnoses.
        private static void DisarmStaleTrigger(ConfigEntry<bool> trigger)
        {
            if (trigger.Value)
            {
                trigger.Value = false;
                Log.LogWarning($"Config trigger '{trigger.Definition.Key}' was ON in the saved config file and has been reset to OFF. "
                    + "Triggers only fire when ticked live in the config manager (F1 in game), not by editing the file.");
            }
        }

        // Opt-in bulk reset: restore every tunable to this version's shipped default - the one-click
        // equivalent of deleting the .cfg, but keeping the file. The internal version stamp and the
        // self-resetting triggers are skipped. _applyingReset suppresses the per-entry SettingChanged
        // cascade so the cost loots are re-applied exactly once, at the end.
        private void ResetConfigToDefaults()
        {
            _applyingReset = true;
            try
            {
                foreach (var key in Config.Keys)
                {
                    ConfigEntryBase entry = Config[key];
                    if (entry == _configVersion
                        || entry == _defaultsRevision
                        || entry == DebugResetConfig
                        || entry == DebugFillWaterTanks
                        || entry == DebugClearWasteTanks)
                    {
                        continue;
                    }
                    entry.BoxedValue = entry.DefaultValue;
                }
                _configVersion.Value = PluginVersion;
                Config.Save();
            }
            finally
            {
                _applyingReset = false;
            }

            Balance.ApplyLoots(); // re-apply the hydration, drink and toilet loots once, now at defaults
            Descriptions.Apply();
            Hygiene.ApplyProfile(); // Crew Prefer Shower is back on
            // Tank water is untouched: capacity is a soft cap (WaterMath), so a tank left above a
            // default capacity keeps its water and simply takes no more until it is used.
            DebugResetConfig.Value = false; // self-resetting trigger, not a persistent toggle
            Log.LogInfo($"All settings reset to their v{PluginVersion} defaults.");
        }

        // v0.16.0 rescaled the tank defaults by volume (Small 200 -> 75, Large and Waste 1000 -> 2000,
        // Small Waste 200 -> 75; both Mediums stay 600). BepInEx keeps whatever the file holds, so an
        // upgrading player would otherwise keep the old numbers forever unless they found Reset. Any
        // entry still sitting exactly on its old default is taken as never tuned and moved to the new
        // one; anything else was chosen by the player and is left alone. Gated on the file's version
        // stamp so a player who sets 200 on purpose after upgrading is never overridden. An unstamped
        // file (a fresh install, or one from before v0.10.1) is migrated too, which is a no-op for the
        // fresh install because its values are already the new defaults.
        private static void MigrateTankDefaults()
        {
            System.Version from;
            if (System.Version.TryParse(_configVersion.Value, out from) && from >= new System.Version(0, 16, 0))
            {
                return;
            }

            var migrated = new System.Collections.Generic.List<string>();
            MigrateIfUntouched(SmallTankLitres, 200f, migrated);
            MigrateIfUntouched(LargeTankLitres, 1000f, migrated);
            MigrateIfUntouched(WasteTankLitres, 1000f, migrated);
            MigrateIfUntouched(SmallWasteTankLitres, 200f, migrated);
            if (migrated.Count > 0)
            {
                Log.LogInfo("Tank capacities still at the pre-v0.16.0 defaults moved to the new defaults: "
                    + string.Join(", ", migrated) + ". Custom values were left as they were.");
            }
        }

        // v0.16.9 turned sink plumbing on by default (it had been off since v0.8.0, while the Workshop
        // page still promised a plumbed sink). Unlike a tank capacity, a bool sitting on the old default
        // can't be told apart from one the player chose, so every file from before v0.16.9 that still
        // reads off is moved to on, once, and the log says how to undo it. Same version gate as
        // MigrateTankDefaults, so turning it back off after upgrading sticks.
        private static void MigrateSinkDefault()
        {
            System.Version from;
            if (System.Version.TryParse(_configVersion.Value, out from) && from >= new System.Version(0, 16, 9))
            {
                return;
            }
            if (!AllowSinkDrinking.Value)
            {
                AllowSinkDrinking.Value = true;
                Log.LogInfo($"'{SinkSettingName}' is now on by default and has been switched on: your ships' sinks refill "
                    + "from the water tanks once their own water runs out. Switch it off in the config manager (F1) "
                    + "to keep sinks as the base game has them.");
            }
        }

        // The balance pass moved five defaults to sourced real-world figures: shower 35 -> 6 L, flush
        // 6 -> 1 L, thirst 1.25 -> 1.0 (vanilla; drinking volume is now Water Per Drink), recovery
        // 0.60 -> 0.98 and recycler throughput 120 -> 60 L/day. Same rule as MigrateTankDefaults: an
        // entry still exactly on its old default moves, a tuned one is kept. It also turned Verbose
        // Logging off by default; as with MigrateSinkDefault, a bool still on its old default can't be
        // told apart from one the player chose, so any pre-balance-pass file still reading on is moved
        // to off once, and turning it back on afterwards sticks. The gate is the first
        // version after v0.16.11, the last release with the old defaults, which is the PluginVersion
        // this release carries. A file a 0.16.12 build has already stamped skips this for good, so a
        // default that moves later in the same release goes in MigrateRevisionedDefaults instead.
        private static readonly System.Version BalancePassVersion = new System.Version(0, 16, 12);

        private static void MigrateBalanceDefaults()
        {
            System.Version from;
            if (System.Version.TryParse(_configVersion.Value, out from) && from >= BalancePassVersion)
            {
                return;
            }

            var migrated = new System.Collections.Generic.List<string>();
            MigrateIfUntouched(ShowerWaterLitres, 35f, migrated);
            MigrateIfUntouched(ToiletFlushLitres, 6f, migrated);
            MigrateIfUntouched(ThirstMultiplier, 1.25f, migrated, "x");
            MigrateIfUntouched(RecyclerRecovery, 0.60f, migrated, "");
            MigrateIfUntouched(RecyclerThroughputPerDay, 120f, migrated, " L/day");
            MigrateIfUntouched(VerboseLogging, true, migrated);
            if (migrated.Count > 0)
            {
                Log.LogInfo("Settings still at their pre-balance-pass defaults moved to the new defaults: "
                    + string.Join(", ", migrated) + ". Custom values were left as they were. Tick 'Reset All "
                    + $"Settings To Defaults' in the {ToolsCategory} section to take every new default.");
            }
        }

        // Default moves gated on the hidden Meta / Defaults Revision counter instead of the version
        // stamp. The version gate cannot carry a default that moves after PluginVersion was bumped but
        // before the release ships: every dev launch of the bumped build stamps the file with that
        // version, and MigrateBalanceDefaults then skips it for good, so the owner's own configs would
        // keep the old value while players' moved. The counter is stamped only here, so a file moves
        // exactly once per revision whatever version wrote it: a v0.16.11 file, an unstamped one, and a
        // file a dev build already stamped 0.16.12 all start below revision 1 and move, and a value set
        // back to an old default after that sticks. Reset All Settings To Defaults leaves the counter
        // alone for the same reason. A fresh install binds every entry at its new default, so its
        // migration is a no-op that only stamps the counter.
        //
        // Revision 1, the filter pass: Filter Life 3600 -> 130 L (a key new in the v0.16.12 balance
        // pass, so only dev configs can hold 3600; a v0.16.11 file has no such key and binds 130) and
        // Derelict Recycler Filter Chance 0.33 -> 0.75 (in every file since v0.7.0).
        // A future default move adds "if (from < 2) { ... }" and raises DefaultsRevision.
        private const int DefaultsRevision = 1;

        private static void MigrateRevisionedDefaults()
        {
            int from = _defaultsRevision.Value;
            if (from >= DefaultsRevision)
            {
                return;
            }

            var migrated = new System.Collections.Generic.List<string>();
            if (from < 1)
            {
                MigrateIfUntouched(WaterFilterLife, 3600f, migrated);
                MigrateIfUntouched(DerelictRecyclerFilterChance, 0.33f, migrated, "");
            }
            _defaultsRevision.Value = DefaultsRevision;
            if (migrated.Count > 0)
            {
                Log.LogInfo("Settings still at their previous defaults moved to the new defaults: "
                    + string.Join(", ", migrated) + ". Custom values were left as they were.");
            }
        }

        private static void MigrateIfUntouched(ConfigEntry<float> entry, float oldDefault, System.Collections.Generic.List<string> migrated,
            string unit = " L")
        {
            float newDefault = (float)entry.DefaultValue;
            if (Mathf.Approximately(entry.Value, oldDefault) && !Mathf.Approximately(entry.Value, newDefault))
            {
                entry.Value = newDefault;
                migrated.Add($"{entry.Definition.Key} {oldDefault}{unit} -> {newDefault}{unit}");
            }
        }

        // The bool form: an entry still on the old default moves to the new one. A no-op when the two
        // defaults are the same.
        private static void MigrateIfUntouched(ConfigEntry<bool> entry, bool oldDefault, System.Collections.Generic.List<string> migrated)
        {
            bool newDefault = (bool)entry.DefaultValue;
            if (entry.Value == oldDefault && oldDefault != newDefault)
            {
                entry.Value = newDefault;
                migrated.Add($"{entry.Definition.Key} {(oldDefault ? "on" : "off")} -> {(newDefault ? "on" : "off")}");
            }
        }

        // Background plumbing tick. Throttled, and fully guarded so it no-ops out of gameplay
        // (main menu, loading) when there is no player ship.
        private void Update()
        {
            // A shortened interval takes effect at once instead of waiting out the old countdown.
            float interval = PlumbingInterval.Value;
            _timer = Mathf.Min(_timer - Time.deltaTime, interval);
            if (_timer > 0f)
            {
                return;
            }
            _timer = interval;

            // No data pack, no tick: every scan below depends on the mod's own triggers (ModData).
            if (!ModData.Loaded)
            {
                return;
            }

            // Each system is isolated: a throw in one must not skip the others. In particular the
            // Hygiene pin (which re-asserts the crew's shower preference every tick) previously ran
            // last inside a shared try, so any Plumbing/Recycler exception silently starved it - and a
            // crew that stops being pinned drifts back toward wiping. Keep them independent.
            try { Plumbing.Run(); } catch (System.Exception e) { Log.LogError("Plumbing tick failed: " + e); }
            try { Recycler.Run(); } catch (System.Exception e) { Log.LogError("Recycler tick failed: " + e); }
            try { Hygiene.Run(); } catch (System.Exception e) { Log.LogError("Hygiene tick failed: " + e); }
        }
    }
}
