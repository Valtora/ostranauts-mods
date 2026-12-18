using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace ShipsWater
{
    // Kiosk > Hardware Price Multiplier: scales what every Ship's Water hardware item costs and sells
    // for, live. The shipped prices stay in the data (StatBasePrice), so a no-plugin install still
    // gets them; this multiplies the result of CondOwner.GetBasePrice(string), the instance price
    // every vendor row, tooltip, PDA overlay, room value and container total reads. It runs after the
    // pristine, damage and market factors, all of which multiply, so it composes with them, and buy
    // and sell scale together, so no resale margin opens up. Because it is applied at read time it
    // reaches items already in a save or on a kiosk shelf at once, including old-priced items a save
    // kept from before a data reprice.
    //
    // Hardware is told by template name (WaterMath.IsHardwareName: the ItmWaterTank, ItmShower01,
    // ItmWaterRecycler and ItmWaterFilterWater prefixes). The names are resolved into a set once per
    // data load, so the per-call cost is a float compare and, away from 1x, one hash lookup. Tap
    // water (vanilla LiquidWater, priced 0 by TapWaterValue) and every vanilla item, including the
    // core toilet this mod overrides, are untouched.
    //
    // A separate postfix from TapWaterValue's rather than a branch of it: each feature keeps its own
    // install check and warning, and Harmony runs both postfixes on the one method. Applied by hand
    // with the same exact-signature lookup, so a game build that changes GetBasePrice costs only this
    // setting, with a warning that says so.
    internal static class HardwarePrice
    {
        private static HashSet<string> _names = new HashSet<string>(StringComparer.Ordinal);
        private static bool _faultLogged;

        internal static void Install(Harmony harmony)
        {
            DataHandler.LoadComplete = (Action)Delegate.Combine(DataHandler.LoadComplete, new Action(BuildNames));
            if (DataHandler.bLoaded)
            {
                BuildNames();
            }

            MethodInfo price = TapWaterValue.Find("GetBasePrice", typeof(double), typeof(string));
            if (price == null)
            {
                Plugin.Log.LogWarning("Hardware price: CondOwner.GetBasePrice(string) has a signature this version does not "
                    + "recognise. Hardware Price Multiplier has no effect until the mod is updated; items keep their listed prices.");
                return;
            }
            try
            {
                harmony.Patch(price, postfix: new HarmonyMethod(typeof(HardwarePrice), nameof(PricePostfix)));
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Hardware price: patching CondOwner.GetBasePrice failed. Hardware Price Multiplier has no "
                    + "effect this session: " + e);
                return;
            }
            Plugin.Log.LogInfo("Hardware price: patched CondOwner.GetBasePrice.");
        }

        // Every loaded template that is Ship's Water hardware. Reads template names only, so it needs
        // no ModData gate (the postfix has one), and it runs before VersionCheck on LoadComplete.
        private static void BuildNames()
        {
            try
            {
                var names = new HashSet<string>(StringComparer.Ordinal);
                if (DataHandler.dictCOs != null)
                {
                    foreach (string name in DataHandler.dictCOs.Keys)
                    {
                        if (WaterMath.IsHardwareName(name))
                        {
                            names.Add(name);
                        }
                    }
                }
                _names = names;
                if (Plugin.VerboseLogging != null && Plugin.VerboseLogging.Value)
                {
                    Plugin.Log.LogInfo($"Hardware price: {names.Count} hardware template(s) follow Hardware Price Multiplier.");
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Hardware price: could not list the hardware templates; Hardware Price Multiplier has no effect: " + e);
            }
        }

        private static void PricePostfix(CondOwner __instance, ref double __result)
        {
            try
            {
                if (__result == 0.0 || !ModData.Loaded || Plugin.HardwarePriceMultiplier == null)
                {
                    return;
                }
                float factor = Balance.HardwarePriceMultiplier();
                if (factor == 1f || __instance == null || !_names.Contains(__instance.strName ?? string.Empty))
                {
                    return;
                }
                __result *= factor;
            }
            catch (Exception e)
            {
                if (!_faultLogged)
                {
                    _faultLogged = true;
                    Plugin.Log.LogError("Hardware price check failed; the game's own price was kept: " + e);
                }
            }
        }
    }
}
