using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Ostranauts.Pledges;

namespace ShipsWater
{
    // The drink priority for game builds up to 1.0.1.5, where FindItem is synchronous:
    // CondOwner FindItem(CondOwner coUs, CondTrigger ctItemType). See DrinkPatch for the design.
    // Everything game-specific is reached by reflection so this compiles against 1.0.1.6, which no
    // longer has these signatures; Install only applies it when they exist.
    internal static class DrinkPatchLegacy
    {
        private const string NotCarried = "TIsNotCarried"; // vanilla's "not being held" filter on this build

        private static MethodInfo _findItem;

        // Private reachability probe FindItem itself uses; the debug tap census re-runs it read-only.
        private static MethodInfo _isReachable;

        // Re-entry guard. The debug logger recomputes the vanilla pick by calling the (patched) FindItem
        // with the SAME good-hydrator condtrig, which would re-enter this prefix; while set, the prefix is
        // a pure pass-through (no decision, no logging) so that recomputation returns the untouched vanilla
        // result and cannot recurse. Single game thread, but ThreadStatic keeps it correct regardless.
        [ThreadStatic] private static bool _inDiag;

        internal static void Apply(Harmony harmony, MethodInfo findItem)
        {
            _findItem = findItem;
            _isReachable = AccessTools.Method(typeof(BasePledgeFindItem), "IsReachable", new[] { typeof(CondOwner), typeof(CondOwner) });
            harmony.Patch(findItem, prefix: new HarmonyMethod(typeof(DrinkPatchLegacy), nameof(Prefix)));
        }

        private static bool Prefix(BasePledgeFindItem __instance, CondOwner coUs, CondTrigger ctItemType, ref CondOwner __result)
        {
            try
            {
                // Diagnostic recomputation is in flight (see _inDiag): behave as pure vanilla.
                if (_inDiag)
                {
                    return true;
                }
                if (DrinkPatch.SkipsEmergency(__instance, coUs, ctItemType))
                {
                    __result = null; // no item, so PledgeDrink queues no drink
                    return false;
                }
                if (!DrinkPatch.Applies(__instance, coUs, ctItemType))
                {
                    return true;
                }

                DrinkPatch.Decision d = DrinkPatch.Begin(coUs, ctItemType);
                if (d.ProbeTap)
                {
                    CondTrigger tap = ModData.Trigger(DrinkPatch.TapWater);
                    // Reuse FindItem for the exact reachability / not-carried / inventory logic; the
                    // tap condtrig differs from GoodHydrator so this same prefix passes it through.
                    CondOwner found = tap != null ? _findItem.Invoke(__instance, new object[] { coUs, tap }) as CondOwner : null;
                    DrinkPatch.ResolveTap(d, tap == null, found);
                }

                if (d.PreferTap)
                {
                    __result = d.TapWater; // drink the tap water instead of deferring to vanilla
                }

                if (d.Debug)
                {
                    LogDrink(__instance, coUs, ctItemType, d);
                }

                return !d.PreferTap;
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("DrinkPatch failed, deferring to vanilla drinking: " + e);
                return true;
            }
        }

        // To name the item the crew member actually ends up drinking, use the tap pick when we forced
        // one, otherwise recompute vanilla's own choice by re-invoking FindItem behind the _inDiag
        // re-entry guard (a pure search - it mutates nothing).
        private static void LogDrink(BasePledgeFindItem pledge, CondOwner coUs, CondTrigger ctItemType, DrinkPatch.Decision d)
        {
            try
            {
                CondOwner chosen;
                if (d.PreferTap)
                {
                    chosen = d.TapWater;
                }
                else
                {
                    _inDiag = true;
                    try { chosen = _findItem.Invoke(pledge, new object[] { coUs, ctItemType }) as CondOwner; }
                    finally { _inDiag = false; }
                }
                string census = d.ProbeTap ? TapCensus(pledge, coUs) : null;
                DrinkPatch.LogDecision(d, coUs, chosen, census);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Drink AI Debug logging failed: " + e);
            }
        }

        // Read-only: GetCOs, a not-carried cond test, and IsReachable (a pathfinding CheckGoal) mutate nothing.
        private static string TapCensus(BasePledgeFindItem pledge, CondOwner coUs)
        {
            try
            {
                List<CondOwner> items = DrinkPatch.CensusItems(coUs, out string early);
                if (items == null)
                {
                    return early;
                }
                CondTrigger notCarried = ModData.Trigger(NotCarried);
                bool[] nc = new bool[items.Count];
                bool[] reach = new bool[items.Count];
                for (int i = 0; i < items.Count; i++)
                {
                    nc[i] = notCarried == null || notCarried.Triggered(items[i]);
                    reach[i] = nc[i] && _isReachable != null
                        && (bool)_isReachable.Invoke(pledge, new object[] { coUs, items[i] });
                }
                return DrinkPatch.FormatCensus(coUs, items, nc, reach);
            }
            catch (Exception e)
            {
                return "census-error:" + e.Message;
            }
        }
    }
}
