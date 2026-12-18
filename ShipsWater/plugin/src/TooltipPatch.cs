using System;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using Ostranauts.UI.MegaToolTip.DataModules;
using Ostranauts.UI.MegaToolTip.DataModules.SubElements;
using UnityEngine;
using UnityEngine.UI;

namespace ShipsWater
{
    // The mega tooltip's NumberModule hardcodes 3 decimals ("N3") for every numeric condition,
    // so tank water reads as "79.372 L". Litres deserve one decimal. Both the tooltip's initial
    // build and its per-frame refresh route through this 5-arg NumbElement.SetData, so a single
    // prefix rewriting the already-formatted string covers the water row everywhere.
    [HarmonyPatch(typeof(NumbElement), "SetData",
        new Type[] { typeof(string), typeof(string), typeof(string), typeof(string), typeof(Color) })]
    internal static class Patch_NumbElement_SetData
    {
        private static void Prefix(string strCondName, ref string strData)
        {
            if (!ModData.Loaded || string.IsNullOrEmpty(strData) ||
                (strCondName != "StatLiqH2O" && strCondName != "StatLiqH2OWaste" && strCondName != "StatWaterFilterLife"))
            {
                return;
            }
            // strData arrives as "<N3 number><display suffix>", e.g. "79.372 L". Split at the
            // last digit so the suffix survives, and reparse with the same culture N3 used.
            int cut = strData.Length;
            while (cut > 0 && !char.IsDigit(strData[cut - 1]))
            {
                cut--;
            }
            if (cut == 0)
            {
                return;
            }
            string suffix = strData.Substring(cut);
            if (double.TryParse(strData.Substring(0, cut), NumberStyles.Number, CultureInfo.CurrentCulture, out double litres))
            {
                // The filter's stat is kept on the data's 6,000 scale; show it in litres at the
                // configured Filter Life, the same figure the recycler wears it by.
                if (strCondName == "StatWaterFilterLife")
                {
                    litres = Balance.FilterLitres(litres);
                }
                strData = litres.ToString("N1") + suffix;
            }
        }
    }

    // A stat condition only exists on an object while its count is above zero (ParseCondEquation
    // skips zero-amount starting conds, AddCondAmount ignores zero deltas, and UpdateCondRecords
    // removes a cond the moment its count reaches 0). The tooltip's NumberModule builds one row
    // per *present* nDisplayType=1 cond, so an empty vessel silently loses its gauge: a fresh
    // waste tank shows no "Waste Water" row at all (its StatLiqH2OWaste=1.0x0 starting cond is a
    // no-op), and draining a tank to zero - including the "Clear All Waste Tanks" debug trigger -
    // REMOVES the row instead of showing 0, which reads as "nothing happened". After the module
    // builds its rows, inject a 0-litre row for the gauge stat each of our water objects should
    // always carry. The module's own per-frame refresh (OnUpdateUI) reads GetCondAmount, which is
    // 0 for an absent cond, so a pinned row tracks the live value from then on, up and back down.
    [HarmonyPatch(typeof(NumberModule), "SetData", new Type[] { typeof(CondOwner) })]
    internal static class Patch_NumberModule_SetData
    {
        // Identity cond on the object -> the gauge stat to pin. The toilet is keyed on IsToilet01,
        // not the shared IsWaterFixture, because the shower is also a water fixture but carries no
        // reservoir by design (v0.7.5) and must not grow a phantom water row. The filter pin keeps
        // a fully spent filter showing "Filter Life: 0.0 L" instead of dropping the row.
        private static readonly string[,] PinnedGauges = new string[,]
        {
            { "IsVesselWater",      "StatLiqH2O" },
            { "IsVesselWasteWater", "StatLiqH2OWaste" },
            { "IsToilet01",         "StatLiqH2O" },
            { "IsWaterFilterWater", "StatWaterFilterLife" },
        };

        private static readonly AccessTools.FieldRef<NumberModule, Transform> ContainerRef =
            AccessTools.FieldRefAccess<NumberModule, Transform>("_tfNumbContainer");
        private static readonly AccessTools.FieldRef<NumberModule, GameObject> PrefabRef =
            AccessTools.FieldRefAccess<NumberModule, GameObject>("_numberElement");
        private static readonly AccessTools.FieldRef<NumberModule, List<NumbElement>> RowsRef =
            AccessTools.FieldRefAccess<NumberModule, List<NumbElement>>("_numbList");
        private static readonly AccessTools.FieldRef<ModuleBase, bool> MarkedForDestroyRef =
            AccessTools.FieldRefAccess<ModuleBase, bool>("_IsMarkedForDestroy");

        private static void Postfix(NumberModule __instance, CondOwner co)
        {
            if (!ModData.Loaded || co == null || co.mapConds == null)
            {
                return;
            }
            bool injected = false;
            for (int i = 0; i < PinnedGauges.GetLength(0); i++)
            {
                string stat = PinnedGauges[i, 1];
                // Skip unless this is one of ours, the stat row is genuinely absent (present conds
                // already got a vanilla row), and an earlier pin didn't just add the same stat.
                if (!co.HasCond(PinnedGauges[i, 0]) || co.HasCond(stat) || AlreadyPinned(__instance, stat))
                {
                    continue;
                }
                Condition def = DataHandler.GetCond(stat);
                if (def == null || def.nDisplayType != 1)
                {
                    continue;
                }
                NumbElement row = UnityEngine.Object.Instantiate(PrefabRef(__instance), ContainerRef(__instance).transform)
                    .GetComponent<NumbElement>();
                // Same seed format as the vanilla builder; Patch_NumbElement_SetData trims it to one decimal.
                string strData = 0.0.ToString("N3") + def.strDisplayBonus;
                row.SetData(def.strNameFriendly, def.strName, strData, GrammarUtils.GetInflectedString(def.strDesc, co), DataHandler.GetColor(def.strColor));
                RowsRef(__instance).Add(row);
                row.ForceMeshUpdate();
                injected = true;
            }
            if (injected)
            {
                // A module that found zero vanilla rows has marked itself for destruction; unmark it,
                // and rebuild the layout the same way the vanilla builder does after adding rows.
                MarkedForDestroyRef(__instance) = false;
                LayoutRebuilder.ForceRebuildLayoutImmediate(__instance.transform as RectTransform);
                LayoutRebuilder.ForceRebuildLayoutImmediate(__instance.transform.parent as RectTransform);
            }
        }

        private static bool AlreadyPinned(NumberModule module, string stat)
        {
            List<NumbElement> rows = RowsRef(module);
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i] != null && rows[i].CondName == stat)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
