using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ShipsWater
{
    // Keep a water-tank fountain's drinkable water when it is uninstalled.
    //
    // Uninstall swaps the installed tank for its loose form via CondOwner.ModeSwitch. Decompiled,
    // that method first transfers bPersists conditions to the new form (so the bulk StatLiqH2O rides
    // over) and later DROPS the old container's contents to the floor - the "2 stacks of 2x water"
    // the fountain keeps stocked. So we run a Prefix that, BEFORE any of that, folds the cup's water
    // back into the tank's StatLiqH2O and removes the units, so the (now larger) bulk stat transfers
    // to the loose form and nothing drops or double-counts.
    //
    // Tightly gated to our two fountain tanks (Small 1x1 and Medium 2x2, the only vessels with a
    // fountain container) and wrapped so a failure can never break an install/uninstall. On install
    // (loose -> installed) the loose form has no container, so GetCOsSafe is empty and this is a no-op.
    //
    // The fold-back ignores the tank's capacity on purpose. The servings were drawn from the ship's
    // tanks, and a full Small tank usually has one sitting in its fountain (the buffer refill tops the
    // tank back up after each serving is minted), so capping the fold at the free room would drop that
    // serving on the floor on nearly every uninstall. The tank can end up a serving or so over its
    // capacity; under the soft cap (WaterMath) that only means it takes no more water until it is used.
    [HarmonyPatch(typeof(CondOwner), "ModeSwitch", new[] { typeof(CondOwner), typeof(Vector3) })]
    internal static class Patch_ModeSwitch_KeepFountainWater
    {
        // One LiquidWater ration's own mass, deliberately not Water Per Drink: a tap serving costs at
        // least this much (WaterMath.ServingLitres never goes lower), so folding servings back can never
        // refund more than they cost, and free station servings can't be laundered into tank water.
        private const float WaterUnitLitres = WaterMath.VanillaServingLitres;

        private static void Prefix(CondOwner __instance)
        {
            try
            {
                if (!ModData.Loaded || __instance == null
                    || !(__instance.HasCond("IsWaterTankSmall") || __instance.HasCond("IsWaterTankMedium")))
                {
                    return;
                }
                CondTrigger waterCT = ModData.Trigger("TIsWater");
                if (waterCT == null)
                {
                    return;
                }
                List<CondOwner> water = __instance.GetCOsSafe(true, waterCT);
                if (water == null || water.Count == 0)
                {
                    return;
                }
                float folded = 0f;
                foreach (CondOwner unit in water)
                {
                    if (unit == null)
                    {
                        continue;
                    }
                    // StackCount = aStack.Count + 1, so it covers every unit in a stack; each
                    // LiquidWater is a 0.25 L ration.
                    folded += unit.StackCount * WaterUnitLitres;
                    __instance.RemoveCO(unit);
                    unit.Destroy(); // cascades to stacked members (decompiled Destroy)
                }
                if (folded > 0f)
                {
                    // Fold into the OLD tank's bulk stat BEFORE ModeSwitch copies bPersists conds to
                    // the loose form, so the fountain water rides over instead of dropping.
                    __instance.AddCondAmount("StatLiqH2O", folded);
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Keep-fountain-water on uninstall failed: " + e);
            }
        }
    }
}
