using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Ostranauts.Pledges;

namespace ShipsWater
{
    // The drink priority for game builds from 1.0.1.6, where pledges became time-sliced coroutines:
    // IEnumerator FindItem(CondOwner coUs, CondTrigger ctItemType, IteratorResult<CondOwner> result).
    // PledgeDrink.Do steps the returned enumerator to completion (yielding while async pathfinding runs)
    // and then reads result.Value. See DrinkPatch for the design; this only changes how it is driven.
    //
    // The prefix replaces the returned enumerator with Decide, which probes the tap through FindItem
    // itself (the tap condtrig passes through the prefix untouched) and either writes the tap water to
    // result or steps through vanilla's own search into the same result. Vanilla is reached by calling
    // the patched FindItem behind _bypass: a Harmony prefix runs when the method is called, not when its
    // enumerator is stepped, so the guard only has to cover the call itself.
    //
    // Only loaded on 1.0.1.6+ (DrinkPatch.InstallCoroutine); IteratorResult<> may not exist on older builds.
    internal static class DrinkPatchCoroutine
    {
        private const string NotCarried = "TIsNotCarriedNotInstalled"; // vanilla's "not being held" filter on this build

        private static MethodInfo _findItem;

        // Private reachability probe FindItem itself uses; the debug tap census re-runs it read-only.
        private static MethodInfo _isReachable;

        [ThreadStatic] private static bool _bypass;

        internal static void Apply(Harmony harmony, MethodInfo findItem)
        {
            _findItem = findItem;
            _isReachable = AccessTools.Method(typeof(BasePledgeFindItem), "IsReachable",
                new[] { typeof(CondOwner), typeof(CondOwner), typeof(IteratorResult<bool>) });
            harmony.Patch(findItem, prefix: new HarmonyMethod(typeof(DrinkPatchCoroutine), nameof(Prefix)));
        }

        private static bool Prefix(BasePledgeFindItem __instance, CondOwner coUs, CondTrigger ctItemType,
            IteratorResult<CondOwner> result, ref IEnumerator __result)
        {
            try
            {
                if (_bypass || result == null)
                {
                    return true;
                }
                if (DrinkPatch.SkipsEmergency(__instance, coUs, ctItemType))
                {
                    // PledgeDrink only runs this search when result.Value is still null, so leaving it
                    // untouched means no drink gets queued.
                    __result = Nothing();
                    return false;
                }
                if (!DrinkPatch.Applies(__instance, coUs, ctItemType))
                {
                    return true;
                }
                __result = new FallbackToVanilla(Decide(__instance, coUs, ctItemType, result),
                    () => Vanilla(__instance, coUs, ctItemType, result), result);
                return false;
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("DrinkPatch failed, deferring to vanilla drinking: " + e);
                return true;
            }
        }

        // A search that finds nothing: the skipped emergency search.
        private static IEnumerator Nothing()
        {
            yield break;
        }

        // Vanilla's own FindItem enumerator for this search, writing into the same result.
        private static IEnumerator Vanilla(BasePledgeFindItem pledge, CondOwner coUs, CondTrigger ctItemType,
            IteratorResult<CondOwner> result)
        {
            _bypass = true;
            try
            {
                return (IEnumerator)_findItem.Invoke(pledge, new object[] { coUs, ctItemType, result });
            }
            finally
            {
                _bypass = false;
            }
        }

        private static IEnumerator Decide(BasePledgeFindItem pledge, CondOwner coUs, CondTrigger ctItemType,
            IteratorResult<CondOwner> result)
        {
            DrinkPatch.Decision d = DrinkPatch.Begin(coUs, ctItemType);
            if (d.ProbeTap)
            {
                CondTrigger tap = ModData.Trigger(DrinkPatch.TapWater);
                CondOwner found = null;
                if (tap != null)
                {
                    // Reuse FindItem for the exact reachability / not-carried / inventory logic; the
                    // tap condtrig differs from GoodHydrator so the prefix passes it through.
                    IteratorResult<CondOwner> tapResult = new IteratorResult<CondOwner>();
                    IEnumerator tapSteps = (IEnumerator)_findItem.Invoke(pledge, new object[] { coUs, tap, tapResult });
                    while (tapSteps.MoveNext())
                    {
                        yield return tapSteps.Current;
                    }
                    found = tapResult.Value;
                }
                DrinkPatch.ResolveTap(d, tap == null, found);
            }

            if (d.PreferTap)
            {
                result.Value = d.TapWater; // drink the tap water instead of deferring to vanilla
            }
            else
            {
                IEnumerator vanillaSteps = Vanilla(pledge, coUs, ctItemType, result);
                while (vanillaSteps.MoveNext())
                {
                    yield return vanillaSteps.Current;
                }
            }

            if (d.Debug)
            {
                // result.Value is what the crew member actually drinks, so unlike the 1.0.1.5 path there
                // is no vanilla recomputation to do here.
                IteratorResult<string> census = new IteratorResult<string>();
                if (d.ProbeTap)
                {
                    IEnumerator censusSteps = TapCensus(pledge, coUs, census);
                    while (censusSteps.MoveNext())
                    {
                        yield return censusSteps.Current;
                    }
                }
                DrinkPatch.LogDecision(d, coUs, result.Value, census.Value);
            }
        }

        // Reachability is a coroutine on this build, so the census is one too. Debug-only: it pathfinds
        // to every not-carried tap serving, the same check FindItem makes. Read-only.
        private static IEnumerator TapCensus(BasePledgeFindItem pledge, CondOwner coUs, IteratorResult<string> census)
        {
            List<CondOwner> items = DrinkPatch.CensusItems(coUs, out string early);
            if (items == null)
            {
                census.Value = early;
                yield break;
            }
            CondTrigger notCarried = ModData.Trigger(NotCarried);
            bool[] nc = new bool[items.Count];
            bool[] reach = new bool[items.Count];
            for (int i = 0; i < items.Count; i++)
            {
                nc[i] = notCarried == null || notCarried.Triggered(items[i]);
                if (nc[i] && _isReachable != null)
                {
                    IteratorResult<bool> r = new IteratorResult<bool>();
                    IEnumerator steps = (IEnumerator)_isReachable.Invoke(pledge, new object[] { coUs, items[i], r });
                    while (steps.MoveNext())
                    {
                        yield return steps.Current;
                    }
                    reach[i] = r.Value;
                }
            }
            census.Value = DrinkPatch.FormatCensus(coUs, items, nc, reach);
        }

        // Steps Decide, and on any exception logs it once and restarts as vanilla's own search, so a
        // fault in the tap preference costs the preference and never the drink. An iterator cannot catch
        // around its own yields, hence a hand-written enumerator.
        private sealed class FallbackToVanilla : IEnumerator
        {
            private IEnumerator _inner;
            private readonly Func<IEnumerator> _vanilla;
            private readonly IteratorResult<CondOwner> _result;
            private bool _fellBack;

            public FallbackToVanilla(IEnumerator inner, Func<IEnumerator> vanilla, IteratorResult<CondOwner> result)
            {
                _inner = inner;
                _vanilla = vanilla;
                _result = result;
            }

            public object Current => _inner.Current;

            public bool MoveNext()
            {
                if (_fellBack)
                {
                    return _inner.MoveNext();
                }
                try
                {
                    return _inner.MoveNext();
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError("DrinkPatch (prefer tap water) failed, deferring to vanilla drinking: " + e);
                    _fellBack = true;
                    _result.Value = null;
                    _inner = _vanilla();
                    return _inner.MoveNext();
                }
            }

            public void Reset()
            {
                throw new NotSupportedException();
            }
        }
    }
}
