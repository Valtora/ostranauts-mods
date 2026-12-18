using System;
using System.Reflection;
using HarmonyLib;

namespace ShipsWater
{
    // Tap water has no resale value. The plumbing mints the game's own LiquidWater (StatBasePrice 150
    // for a 0.25 kg serving) into ship sinks, tank fountains and docked-station sinks, tagged
    // IsShipsTapWater (Plumbing.StockDispenser). A serving costs about 3.5 cr of tank water at the
    // default Water Per Drink (0.42 L at 8.4 cr/kg), and the
    // station mains ones cost nothing, yet many vendors buy LiquidWater for 60 to 187 cr: the OKLG
    // supply kiosk, every station scrap kiosk, the Aerostat scrap kiosk, the Flotilla Broker and
    // Organizer, and the furnishings kiosks. Two postfixes close that, while the toggle
    // (Plugin.TapWaterNoResale) is on:
    //
    //   - CondOwner.GetBasePrice returns 0 for a tagged item. Every vendor row, tooltip, PDA overlay
    //     and room or ship value reads the instance price through it, after the instance's
    //     StatBasePrice and the station market modifier, so one override covers every buyer without
    //     listing them. Exactly 0, not the kiosk cost: a cost price still profits at the Aerostat scrap
    //     kiosk (x0.9-1.25) and on free mains water.
    //   - CondOwner.CanStackOnItem refuses to stack a tagged serving with an untagged one. Stacking is
    //     decided by template name alone, and the trade window prices a whole stack, and tests the
    //     vendor's buy rule, on the head item only (GUITrade.AddSingleRow, GUITradeRowBase.GetPrice),
    //     so a mixed stack would sell a tap serving at the vanilla price. Tap with tap and vanilla with
    //     vanilla stack as before.
    //
    // The serving stays LiquidWater with the same conds, so drinking, dispensing, hygiene and the drink
    // AI are unchanged. The tag is already on every serving the mod has minted and conds are saved per
    // instance, so servings in existing saves are covered with no migration. Vanilla water, including
    // the self-restocking trader sinks this mod never stocks, is untouched.
    //
    // Both postfixes read the toggle on every call, so switching it in the config manager applies at
    // once with no re-patching. Applied by hand rather than by [HarmonyPatch] attributes so a game
    // build that changes either signature costs only this fix, with a warning that says so (the same
    // approach as DrinkPatch.Install).
    internal static class TapWaterValue
    {
        // Set once a postfix has thrown, so a fault logs once instead of on every tooltip refresh.
        private static bool _faultLogged;

        internal static void Install(Harmony harmony)
        {
            MethodInfo price = Find("GetBasePrice", typeof(double), typeof(string));
            if (price == null)
            {
                Plugin.Log.LogWarning("Tap water value: CondOwner.GetBasePrice(string) has a signature this version does not "
                    + "recognise. Tap water keeps its vanilla value (150 cr a serving) until the mod is updated.");
                return;
            }
            try
            {
                harmony.Patch(price, postfix: new HarmonyMethod(typeof(TapWaterValue), nameof(PricePostfix)));
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Tap water value: patching CondOwner.GetBasePrice failed. Tap water keeps its vanilla "
                    + "value (150 cr a serving) this session: " + e);
                return;
            }

            // Only worth guarding stacks once the price patch is in: on its own the guard would keep tap
            // and vanilla water in separate cells for no benefit.
            MethodInfo stack = Find("CanStackOnItem", typeof(int), typeof(CondOwner));
            if (stack == null)
            {
                Plugin.Log.LogWarning("Tap water value: CondOwner.CanStackOnItem(CondOwner) has a signature this version does "
                    + "not recognise. Tap water is worth 0, but a stack mixing it with vanilla water sells at the top item's price.");
                return;
            }
            try
            {
                harmony.Patch(stack, postfix: new HarmonyMethod(typeof(TapWaterValue), nameof(StackPostfix)));
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Tap water value: patching CondOwner.CanStackOnItem failed. Tap water is worth 0, but a "
                    + "stack mixing it with vanilla water sells at the top item's price: " + e);
                return;
            }
            Plugin.Log.LogInfo("Tap water value: patched CondOwner.GetBasePrice and CondOwner.CanStackOnItem.");
        }

        // Exact signature and return type, through System.Reflection rather than AccessTools, which logs
        // its own warning for a missing member. A changed return type matters as much as the parameters:
        // the postfixes take __result by ref as double and int. HardwarePrice uses it for its own
        // GetBasePrice postfix.
        internal static MethodInfo Find(string name, Type returns, Type parameter)
        {
            MethodInfo m = typeof(CondOwner).GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null, new[] { parameter }, null);
            return m != null && m.ReturnType == returns ? m : null;
        }

        private static bool Active
        {
            get { return ModData.Loaded && Plugin.TapWaterNoResale != null && Plugin.TapWaterNoResale.Value; }
        }

        private static bool IsTap(CondOwner co)
        {
            return co != null && co.HasCond(DrinkPatch.TapWaterCond);
        }

        private static void PricePostfix(CondOwner __instance, ref double __result)
        {
            try
            {
                if (__result != 0.0 && Active && IsTap(__instance))
                {
                    __result = 0.0;
                }
            }
            catch (Exception e)
            {
                LogFault(e);
            }
        }

        // Runs inside the inventory, container and tile placement loops, so the cheap tests come first:
        // most calls already return 0 (different template, full stack) and need nothing more.
        private static void StackPostfix(CondOwner __instance, CondOwner objIncoming, ref int __result)
        {
            try
            {
                if (__result > 0 && Active && IsTap(__instance) != IsTap(objIncoming))
                {
                    __result = 0;
                }
            }
            catch (Exception e)
            {
                LogFault(e);
            }
        }

        private static void LogFault(Exception e)
        {
            if (_faultLogged)
            {
                return;
            }
            _faultLogged = true;
            Plugin.Log.LogError("Tap water value check failed; the game's own price or stacking result was kept: " + e);
        }
    }
}
