using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace ShipsWater
{
    // Drinking water returns to the waste tanks. Every water drink in the game, AI or manual, resolves
    // to the reply interaction SeekDrinkAllowWater: its "us" is the water item (CTTestUs TIsWater, loot
    // "RemoveUs"), its "them" is the drinker, and its effects (CTDrinkAllowThem) and the item's removal
    // are applied in Interaction.ApplyEffects(List<string>, bool). A prefix there notes the drink before
    // the item goes, and a postfix banks a share of it in the drinker's ship's waste tanks once the
    // removal has run:
    //
    //   - Only drinks taken aboard one of the player's ships (PlayerShips) count, wherever the water
    //     came from: a tap serving, a ration from a pocket, a bottle from a locker.
    //   - The drink is what the item cost, never more: a tap serving minted from the tanks carries the
    //     litres it was charged (Plumbing.ChargedLitresCond); any other water, including free station
    //     servings and servings minted before the stamp existed, counts its own StatMass (0.25 kg). The
    //     return is Drinking Water Returned As Waste times that (WaterMath.ReturnedLitres), read live,
    //     so it can never put back more water than went in.
    //   - No waste tank aboard, or a full one, means the water is lost, as for the shower and toilet.
    //   - Nothing is saved: the deposit happens in the same call.
    //
    // ApplyEffects runs for every interaction in the game, so the prefix is one string compare for
    // everything else, and both bodies sit in their own methods called inside try/catch, so a member a
    // future build renamed fails inside the catch (disabling only this) rather than in the patched
    // method. Applied by hand with an exact-signature lookup and a member check, the TapWaterValue way:
    // a build that changes either costs only this feature, with a warning that says so.
    internal static class DrinkReturn
    {
        private const string DrinkReply = "SeekDrinkAllowWater";

        private static bool _faultLogged;

        internal sealed class Drink
        {
            internal Ship Ship;
            internal float Litres;
            internal string Drinker;
        }

        internal static void Install(Harmony harmony)
        {
            const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            MethodInfo target = typeof(Interaction).GetMethod("ApplyEffects", Flags, null,
                new[] { typeof(List<string>), typeof(bool) }, null);
            if (target == null || target.ReturnType != typeof(void))
            {
                Plugin.Log.LogWarning("Drinking water return: Interaction.ApplyEffects(List<string>, bool) has a signature this "
                    + "version does not recognise. Drinks add nothing to the waste tanks until the mod is updated.");
                return;
            }
            string missing = MissingMember(Flags);
            if (missing != null)
            {
                Plugin.Log.LogWarning($"Drinking water return: Interaction.{missing} is not the shape this version expects. "
                    + "Drinks add nothing to the waste tanks until the mod is updated.");
                return;
            }
            try
            {
                harmony.Patch(target,
                    prefix: new HarmonyMethod(typeof(DrinkReturn), nameof(Prefix)),
                    postfix: new HarmonyMethod(typeof(DrinkReturn), nameof(Postfix)));
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Drinking water return: patching Interaction.ApplyEffects failed. Drinks add nothing to the "
                    + "waste tanks this session: " + e);
                return;
            }
            Plugin.Log.LogInfo("Drinking water return: patched Interaction.ApplyEffects.");
        }

        // The members Capture and Settle read, by exact type, so a reshaped build is caught at startup.
        private static string MissingMember(BindingFlags flags)
        {
            Type ia = typeof(Interaction);
            FieldInfo name = ia.GetField("strName", flags);
            if (name == null || name.FieldType != typeof(string))
            {
                return "strName";
            }
            FieldInfo removing = ia.GetField("aLootItemRemoveContract", flags);
            if (removing == null || removing.FieldType != typeof(List<CondOwner>))
            {
                return "aLootItemRemoveContract";
            }
            foreach (string prop in new[] { "objUs", "objThem" })
            {
                PropertyInfo p = ia.GetProperty(prop, flags);
                if (p == null || p.PropertyType != typeof(CondOwner) || p.GetGetMethod(true) == null)
                {
                    return prop;
                }
            }
            return null;
        }

        private static void Prefix(Interaction __instance, out Drink __state)
        {
            __state = null;
            if (!ModData.Loaded)
            {
                return;
            }
            try
            {
                __state = Capture(__instance);
            }
            catch (Exception e)
            {
                LogFault(e);
            }
        }

        private static void Postfix(Interaction __instance, Drink __state)
        {
            if (__state == null)
            {
                return;
            }
            try
            {
                Settle(__instance, __state);
            }
            catch (Exception e)
            {
                LogFault(e);
            }
        }

        // Before ApplyEffects: is this a water drink that will consume its item, and what did it cost?
        private static Drink Capture(Interaction ia)
        {
            if (ia == null || ia.strName != DrinkReply || Balance.DrinkReturnShare() <= 0f)
            {
                return null;
            }
            CondOwner water = ia.objUs;
            CondOwner drinker = ia.objThem;
            List<CondOwner> removing = ia.aLootItemRemoveContract;
            if (water == null || drinker == null || removing == null || !removing.Contains(water))
            {
                return null; // ApplyEffects aborts on a null side; no removal contract, nothing is drunk
            }
            Ship ship = drinker.ship;
            if (ship == null)
            {
                return null;
            }
            double charged = water.GetCondAmount(Plumbing.ChargedLitresCond);
            float litres = charged > 0.0 ? (float)charged : (float)water.GetCondAmount("StatMass");
            if (!(litres > 0f))
            {
                return null;
            }
            return new Drink
            {
                Ship = ship,
                Litres = Math.Min(litres, WaterMath.MaxServingLitres),
                Drinker = drinker.strName,
            };
        }

        // After ApplyEffects: the removal loop nulls the contract once it has run, so a non-null one
        // means the item was not consumed. Bank the share aboard a player ship only.
        private static void Settle(Interaction ia, Drink drink)
        {
            if (ia.aLootItemRemoveContract != null || !PlayerShips.Contains(drink.Ship))
            {
                return;
            }
            float returned = WaterMath.ReturnedLitres(drink.Litres, Balance.DrinkReturnShare());
            float banked = Plumbing.DepositWaste(drink.Ship, returned);
            if (Plugin.DrinkDebug.Value)
            {
                Plugin.Log.LogInfo($"Drink[{drink.Drinker}] return: drank {drink.Litres:0.###} L, {banked:0.###} of "
                    + $"{returned:0.###} L banked as waste on {drink.Ship.strRegID}"
                    + (banked + WaterMath.TinyLitres < returned ? " (no room or no Waste Water Tank; the rest is lost)" : "") + ".");
            }
        }

        private static void LogFault(Exception e)
        {
            if (_faultLogged)
            {
                return;
            }
            _faultLogged = true;
            Plugin.Log.LogError("Drinking water return failed; that drink added nothing to the waste tanks: " + e);
        }
    }
}
