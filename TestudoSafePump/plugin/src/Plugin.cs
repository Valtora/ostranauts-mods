using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace TestudoSafePump
{
    // The Testudo Safe Pump code mod. The data layer supplies the cabinet fixture (a powered,
    // wired container with a pump-style OFF/AUTO/ON panel) that holds up to three O2 Bottles plus
    // an O2 Canister. This plugin does the one thing JSON can't: a safe, self-limiting fill.
    //
    // The vanilla air pump (GasPump) force-transfers gas every tick with no per-target cutoff, so
    // an O2 Bottle overpressures and bursts unless the player nurses it in Slow mode with the game
    // clock slowed. This plugin instead computes, per stored bottle, the exact oxygen needed to
    // reach a safe fraction of the bottle's StatGasPressureMax, moves only that much out of the
    // stored O2 Canister, and stops - so a bottle can never be overfilled, in AUTO or ON.
    //
    // Idea by pgames-food.
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.ostranauts.testudosafepump";
        public const string PluginName = "Testudo Safe Pump";
        public const string PluginVersion = "0.3.7";

        public static ManualLogSource Log;

        // How full each bottle is filled, as a fraction of its StatGasPressureMax. Kept below 1.0
        // so the bottle never touches the burst threshold (pressure differential > max + 150).
        public static ConfigEntry<float> FillTargetPercent;

        // Real seconds between fill ticks. The fill amount is scaled by elapsed game-time, so this
        // only governs responsiveness/cost, not throughput.
        public static ConfigEntry<float> TickIntervalSeconds;

        // How long (in game-seconds) the cabinet takes to fill one empty bottle to target, so the
        // gauge visibly rises and stops instead of snapping full in a single tick.
        public static ConfigEntry<float> SecondsToFillBottle;

        public static ConfigEntry<bool> VerboseLogging;

        // Salvage: chance a generated derelict arrives with a Testudo Safe Pump installed, how often
        // it is damaged, and how often a working one comes with a part-full O2 Canister already loaded.
        public static ConfigEntry<float> DerelictSpawnChance;
        public static ConfigEntry<float> DerelictBrokenChance;
        public static ConfigEntry<float> DerelictCanisterChance;

        private float _timer;

        private void Awake()
        {
            Log = Logger;

            FillTargetPercent = Config.Bind(
                "Balance",
                "Fill Target Percent",
                99f,
                new ConfigDescription(
                    "How full the cabinet fills each O2 Bottle, as a percent of the bottle's maximum "
                    + "safe pressure. Default 99. Kept below 100 so the bottle never reaches the burst "
                    + "threshold. Lower it for an extra safety margin.",
                    new AcceptableValueRange<float>(50f, 99.9f)));

            TickIntervalSeconds = Config.Bind(
                "Plumbing",
                "Fill Tick Seconds",
                2.0f,
                new ConfigDescription(
                    "How often (in real seconds) the cabinet tops up stored bottles from the canister.",
                    new AcceptableValueRange<float>(0.5f, 30f)));

            SecondsToFillBottle = Config.Bind(
                "Balance",
                "Seconds To Fill A Bottle",
                45f,
                new ConfigDescription(
                    "How long, in in-game seconds, the cabinet takes to fill one empty O2 Bottle from "
                    + "empty to target. Default 45. The rate is constant, so a part-full bottle finishes "
                    + "proportionally sooner. Lower for a faster fill, higher for a slow trickle.",
                    new AcceptableValueRange<float>(1f, 600f)));

            VerboseLogging = Config.Bind(
                "Debug",
                "Verbose Logging",
                true,
                "Log detailed diagnostics to the BepInEx log for each cabinet (power/canister/bottle "
                + "state and fill progress) and for derelict salvage rolls. Safe to turn off once "
                + "everything is confirmed working.");

            DerelictSpawnChance = Config.Bind(
                "Salvage",
                "Derelict Spawn Chance",
                0.08f,
                new ConfigDescription(
                    "Chance (0-1) that a generated derelict ship comes with a Testudo Safe Pump installed, "
                    + "so you can salvage one instead of only buying it. 0 disables derelict spawning.",
                    new AcceptableValueRange<float>(0f, 1f)));

            DerelictBrokenChance = Config.Bind(
                "Salvage",
                "Derelict Broken Chance",
                0.35f,
                new ConfigDescription(
                    "When a derelict gets a Safe Pump, chance (0-1) it spawns damaged and must be repaired before use.",
                    new AcceptableValueRange<float>(0f, 1f)));

            DerelictCanisterChance = Config.Bind(
                "Salvage",
                "Derelict Canister Chance",
                0.4f,
                new ConfigDescription(
                    "When a derelict gets a working Safe Pump, chance (0-1) it comes with a part-full O2 "
                    + "Canister already loaded - a leg-up, never a full free one.",
                    new AcceptableValueRange<float>(0f, 1f)));

            // DerelictSpawn is a Harmony postfix on Ship.InitShip; KioskStock and JobSpeed run off the
            // game's own "all mod data merged" signal (DataHandler.LoadComplete). ModData subscribes
            // first so it has confirmed the data pack before anything else reads ModData.Loaded.
            Harmony.CreateAndPatchAll(typeof(Plugin).Assembly, PluginGuid);
            ModData.Install();
            KioskStock.Install();
            JobSpeed.Install();

            Log.LogInfo($"{PluginName} {PluginVersion} loaded. Fill target {FillTargetPercent.Value}%, "
                + $"tick every {TickIntervalSeconds.Value}s.");
        }

        // Background fill tick. Throttled, and fully guarded so it no-ops out of gameplay
        // (main menu, loading) when there is no player ship.
        private void Update()
        {
            _timer -= Time.deltaTime;
            if (_timer > 0f)
            {
                return;
            }
            _timer = TickIntervalSeconds.Value;

            // No data pack, no tick: the cabinet scan depends on the mod's own trigger (ModData).
            if (!ModData.Loaded)
            {
                return;
            }

            try { SafePump.Run(); } catch (System.Exception e) { Log.LogError("Safe pump tick failed: " + e); }
        }
    }
}
