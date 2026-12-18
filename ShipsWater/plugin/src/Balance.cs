using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace ShipsWater
{
    // Owns the player-tunable balance knobs the JSON can't express as live config:
    //
    //   - Thirst, drink and toilet LOOTS. Each is the magnitude of a loot the game applies:
    //     CONDTickHydration (per-tick dehydration), CTDrinkAllowThem (hydration one drink removes),
    //     CTToiletFlush (per flush). We rewrite each merged loot's aCOs in place at runtime -
    //     assigning Loot.aCOs re-parses BOTH the raw strings ApplyCondLoot reads (strType
    //     "condition" -> thirst) AND the aCOLootUnits GetCTLoot reads (strType "trigger" -> drink,
    //     toilet), verified against the decompiled Loot - so the next tick/drink/flush uses the new
    //     number. Vanilla's hydration magnitude is 1.0, so the thirst value IS the x-vanilla
    //     multiplier; the toilet magnitude is raw litres.
    //
    //     The two vanilla loots (hydration tick and drink) are captured as loaded and put back
    //     exactly while Thirst Multiplier is 1.0, so at the default this mod leaves them as the game,
    //     or another mod, defined them. Away from 1.0 the tick is written as x thirst, and a drink
    //     removes 4 hydration instead of 5 (only if it is still vanilla's 5): with 5, the overshoot
    //     below zero is lost, so drinks a day step (1.25 drinks as often as 1.0) instead of following
    //     the thirst (WaterMath.DrinksPerDay).
    //
    //   - The shower is NOT a loot: it draws ShowerLitres() straight from the tanks per wash in the
    //     plumbing tick, and a tap serving draws DrinkLitres() when it is minted.
    //
    //   - Tank CAPACITIES. Read live by the kiosk (fill ceiling) and the waste-deposit code,
    //     so no rewrite is needed - TankCapacity just reports the configured litres for a tank's
    //     size. This is plugin-owned water capacity; the tanks' physical StatVolume/mass are left
    //     untouched, so nothing else in the game's volume/physics systems shifts.
    //
    // The data layer ships the toilet default (CTToiletFlush 1 L, a mod-only loot) so a no-BepInEx
    // install still gets it. Since the balance pass it ships no hydration override: thirst is vanilla.
    internal static class Balance
    {
        private const string HydrationTickLoot = "CONDTickHydration";
        private const string DrinkLoot = "CTDrinkAllowThem";
        private const string DrinkHydrationCond = "TDnHydration";
        private const float VanillaDrinkHydration = 5f;
        private const float SmoothedDrinkHydration = 4f;

        // StatWaterFilterLife a fresh filter carries in the data (ItmWaterFilterWater). The stat stays
        // on this scale; FilterLifeLitres() says how many litres a full filter is worth.
        internal const float FilterStatAtFullLife = 6000f;

        // The vanilla loots as loaded, keyed by name and tied to the Loot instance they were read from,
        // so a data reload (new instances) is recaptured and our own rewrites never are.
        private static readonly Dictionary<string, KeyValuePair<Loot, string[]>> _originals =
            new Dictionary<string, KeyValuePair<Loot, string[]>>();
        private static string _lastDrinkNote;

        internal static void Install()
        {
            DataHandler.LoadComplete = (Action)Delegate.Combine(DataHandler.LoadComplete, new Action(ApplyLoots));
            if (DataHandler.bLoaded)
            {
                ApplyLoots();
            }
        }

        // Clamped live reads. The shower has no reservoir, so its per-wash cost is bounded only by a
        // sanity ceiling (150 L, a long earth-style soak); the toilet by its 20 L cistern; thirst 0..10x;
        // the hardware price multiplier 0.1..10x.
        internal static float Thirst() => Mathf.Clamp(Plugin.ThirstMultiplier.Value, 0f, 10f);
        internal static float ShowerLitres() => Mathf.Clamp(Plugin.ShowerWaterLitres.Value, 1f, 150f);
        internal static float ToiletLitres() => Mathf.Clamp(Plugin.ToiletFlushLitres.Value, 0.5f, 20f);
        internal static float DrinkLitres() => WaterMath.ServingLitres(Plugin.WaterPerDrink.Value);
        internal static float DrinkReturnShare() => Mathf.Clamp01(Plugin.DrinkWaterReturned.Value);
        internal static float FilterLifeLitres() => Mathf.Clamp(Plugin.WaterFilterLife.Value, MinFilterLifeLitres, MaxFilterLifeLitres);
        internal static float HardwarePriceMultiplier() => WaterMath.HardwarePriceFactor(Plugin.HardwarePriceMultiplier.Value);

        // Filter Life's range, shared by its Bind and the clamp above.
        internal const float MinFilterLifeLitres = 50f;
        internal const float MaxFilterLifeLitres = 20000f;

        // A filter's remaining life in litres at the configured Filter Life, and back.
        internal static float FilterLitres(double stat) => WaterMath.FilterLitres((float)stat, FilterLifeLitres(), FilterStatAtFullLife);
        internal static float FilterStat(float litres) => WaterMath.FilterStat(litres, FilterLifeLitres(), FilterStatAtFullLife);

        // Configured water capacity (L) for a storage tank, chosen by its size cond. Falls back
        // to the tank's physical volume for anything unrecognised. Only ever called on installed
        // water/waste vessels.
        internal static float TankCapacity(CondOwner tank)
        {
            if (tank == null)
            {
                return 0f;
            }
            if (tank.HasCond("IsWaterTankWasteSmall"))
            {
                return Mathf.Max(1f, Plugin.SmallWasteTankLitres.Value);
            }
            if (tank.HasCond("IsWaterTankWasteMedium"))
            {
                return Mathf.Max(1f, Plugin.MediumWasteTankLitres.Value);
            }
            if (tank.HasCond("IsWaterTankWaste"))
            {
                return Mathf.Max(1f, Plugin.WasteTankLitres.Value);
            }
            if (tank.HasCond("IsWaterTankLarge"))
            {
                return Mathf.Max(1f, Plugin.LargeTankLitres.Value);
            }
            if (tank.HasCond("IsWaterTankMedium"))
            {
                return Mathf.Max(1f, Plugin.MediumTankLitres.Value);
            }
            if (tank.HasCond("IsWaterTankSmall"))
            {
                return Mathf.Max(1f, Plugin.SmallTankLitres.Value);
            }
            return (float)tank.GetCondAmount("StatVolume") * 1000f;
        }

        // Re-stamp the loots from the current config. Idempotent and cheap, so it doubles as the live
        // SettingChanged handler (a config-manager drag retunes instantly).
        internal static void ApplyLoots()
        {
            if (!ModData.Loaded)
            {
                return;
            }
            float thirst = Thirst();
            bool vanillaThirst = Mathf.Approximately(thirst, 1f);
            try
            {
                ApplyHydrationTick(thirst, vanillaThirst);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"Balance: failed to set '{HydrationTickLoot}': " + e);
            }
            try
            {
                ApplyDrinkHydration(thirst, vanillaThirst);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"Balance: failed to set '{DrinkLoot}': " + e);
            }
            SetLootMagnitude("CTToiletFlush", "TDnLiqH2O", ToiletLitres(),
                v => $"toilet {v} L per flush");
        }

        private static void ApplyHydrationTick(float thirst, bool vanillaThirst)
        {
            Loot loot;
            string[] original = Original(HydrationTickLoot, out loot);
            if (original == null)
            {
                return;
            }
            if (vanillaThirst)
            {
                loot.aCOs = (string[])original.Clone();
                Plugin.Log.LogInfo("Balance: thirst x1, the hydration tick is left as loaded (" + string.Join(", ", original) + ").");
                return;
            }
            SetLootMagnitude(HydrationTickLoot, "StatHydration", thirst,
                v => $"thirst x{v} of vanilla dehydration");
        }

        // The hydration one drink removes. Vanilla 5 while thirst is 1.0; 4 otherwise, so the drinks a
        // day follow the thirst. Left alone (and logged once per state) when another mod changed it.
        private static void ApplyDrinkHydration(float thirst, bool vanillaThirst)
        {
            Loot loot;
            string[] original = Original(DrinkLoot, out loot);
            if (original == null)
            {
                return;
            }
            int at = -1;
            float magnitude = 0f;
            string chance = "1.0";
            for (int i = 0; i < original.Length; i++)
            {
                if (TryParseEntry(original[i], DrinkHydrationCond, out chance, out magnitude))
                {
                    at = i;
                    break;
                }
            }

            string note;
            if (vanillaThirst)
            {
                loot.aCOs = (string[])original.Clone();
                note = "Balance: each drink removes the loaded hydration (" + string.Join(", ", original) + ").";
            }
            else if (at < 0 || !Mathf.Approximately(magnitude, VanillaDrinkHydration))
            {
                loot.aCOs = (string[])original.Clone();
                note = $"Balance: '{DrinkLoot}' is not the vanilla {DrinkHydrationCond} x5 ({string.Join(", ", original)}), "
                    + "probably another mod's change; left alone, so drinks a day may step rather than follow the thirst.";
            }
            else
            {
                string[] smoothed = (string[])original.Clone();
                smoothed[at] = DrinkHydrationCond + "=" + chance + "x"
                    + SmoothedDrinkHydration.ToString("0.####", CultureInfo.InvariantCulture);
                loot.aCOs = smoothed;
                float perDay = WaterMath.DrinksPerDay(thirst, 1f, SmoothedDrinkHydration);
                note = $"Balance: each drink removes {SmoothedDrinkHydration} hydration instead of {VanillaDrinkHydration} "
                    + $"while thirst is x{thirst.ToString("0.###", CultureInfo.InvariantCulture)} (about "
                    + $"{perDay.ToString("0.#", CultureInfo.InvariantCulture)} drinks a day, "
                    + $"{(perDay * DrinkLitres()).ToString("0.##", CultureInfo.InvariantCulture)} L from the tap).";
            }
            if (note != _lastDrinkNote)
            {
                _lastDrinkNote = note;
                Plugin.Log.LogInfo(note);
            }
        }

        // The loot's aCOs as first loaded from this Loot instance, or null (with a warning) when the
        // loot is missing.
        private static string[] Original(string lootName, out Loot loot)
        {
            loot = null;
            if (DataHandler.dictLoot == null || !DataHandler.dictLoot.TryGetValue(lootName, out loot) || loot == null)
            {
                Plugin.Log.LogWarning($"Balance: loot '{lootName}' missing after data load; left as it is.");
                return null;
            }
            KeyValuePair<Loot, string[]> kept;
            if (!_originals.TryGetValue(lootName, out kept) || !ReferenceEquals(kept.Key, loot))
            {
                string[] aCOs = loot.aCOs ?? new string[0];
                kept = new KeyValuePair<Loot, string[]>(loot, (string[])aCOs.Clone());
                _originals[lootName] = kept;
            }
            return kept.Value;
        }

        // Parses "Cond=chance x amount" (for example "TDnHydration=1.0x5") for the named cond.
        private static bool TryParseEntry(string entry, string cond, out string chance, out float amount)
        {
            chance = "1.0";
            amount = 0f;
            if (string.IsNullOrEmpty(entry) || !entry.StartsWith(cond + "=", StringComparison.Ordinal))
            {
                return false;
            }
            string rhs = entry.Substring(cond.Length + 1);
            int x = rhs.IndexOf('x');
            if (x <= 0)
            {
                return false;
            }
            chance = rhs.Substring(0, x);
            return float.TryParse(rhs.Substring(x + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out amount);
        }

        private static void SetLootMagnitude(string lootName, string cond, float mag, Func<string, string> log)
        {
            try
            {
                Loot loot;
                if (DataHandler.dictLoot == null || !DataHandler.dictLoot.TryGetValue(lootName, out loot) || loot == null)
                {
                    Plugin.Log.LogWarning($"Balance: loot '{lootName}' missing after data load; left at its data default.");
                    return;
                }
                string magStr = mag.ToString("0.####", CultureInfo.InvariantCulture);
                // Assign through the property so the setter re-parses aCOLootUnits; the raw string
                // is also re-read by ApplyCondLoot each apply, so either loot path lands next use.
                loot.aCOs = new[] { cond + "=1.0x" + magStr };
                Plugin.Log.LogInfo("Balance: " + log(magStr));
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"Balance: failed to set '{lootName}': " + e);
            }
        }
    }
}
