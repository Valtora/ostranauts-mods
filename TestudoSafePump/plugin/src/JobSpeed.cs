using System;
using System.Collections.Generic;

namespace TestudoSafePump
{
    // Keeps the cabinet's install, uninstall, repair, restore and dismantle jobs at the same pace as
    // the vanilla air pump it was modelled on (the ItmAirPump02 family), on whichever game build is
    // running.
    //
    // How fast a job advances is set by the loot each installable names in strAllowLootCTsThem,
    // applied every work tick, not by its fDuration (0.001 everywhere). Ostranauts 1.1.0.0 made all
    // work faster by moving every vanilla installable onto faster loots (CONDInstallProgressx5 to
    // CONDInstallProgressx25, CONDUndamageProgress to CONDUndamageProgressx5, and so on) while keeping
    // the old loots defined. Naming the new loots in data would stall every job on a build without
    // them, because DataHandler.GetLoot hands back an empty Loot for an unknown name, which adds no
    // progress. Keeping the old names leaves the cabinet at a fifth of vanilla pace on 1.1.0.0.
    //
    // So the installables name five loots this mod owns, shipped with the pre-1.1 vanilla values, and
    // on every LoadComplete each one takes the aCOs of the loot its air pump counterpart names on the
    // running game. The Loot.aCOs setter re-parses aCOLootUnits, and an interaction holds the shared
    // dictLoot instance (Interaction.LootCTsThem = DataHandler.GetLoot(name)), so the new rate reaches
    // every job, one already in progress included. A missing reference leaves its loot at the shipped
    // value and logs a warning. ShipsWater carries the same class, following Fridge01.
    internal static class JobSpeed
    {
        private const string Reference = "AirPump02";

        // This mod's progress loot, and the vanilla installable whose pace it follows.
        private static readonly string[,] Loots =
        {
            { "CONDSafePumpTestudoInstallProgress", Reference + "Install" },
            { "CONDSafePumpTestudoUninstallProgress", Reference + "OffUninstall" },
            { "CONDSafePumpTestudoRepairProgress", Reference + "DmgRepair" },
            { "CONDSafePumpTestudoUndamageProgress", Reference + "OffUndamage" },
            { "CONDSafePumpTestudoDismantleProgress", Reference + "OffDismantle" },
        };

        // After ModData: LoadComplete runs its handlers in subscription order, and Apply reads
        // ModData.Loaded.
        internal static void Install()
        {
            DataHandler.LoadComplete = (Action)Delegate.Combine(DataHandler.LoadComplete, new Action(Apply));
            if (DataHandler.bLoaded)
            {
                Apply();
            }
        }

        private static void Apply()
        {
            if (!ModData.Loaded)
            {
                return;
            }
            List<string> matched = new List<string>();
            for (int i = 0; i < Loots.GetLength(0); i++)
            {
                string mine = Loots[i, 0];
                string job = Loots[i, 1];
                try
                {
                    string why = Follow(mine, job);
                    if (why == null)
                    {
                        matched.Add(string.Join(" ", DataHandler.dictLoot[mine].aCOs));
                    }
                    else
                    {
                        Plugin.Log.LogWarning("Job speed: " + mine + " left at its shipped rate, " + why + ".");
                    }
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError("Job speed: failed to match " + mine + " to " + job + ": " + e);
                }
            }
            Plugin.Log.LogInfo("Job speed: " + matched.Count + "/" + Loots.GetLength(0) + " cabinet jobs match vanilla "
                + Reference + " (" + string.Join("; ", matched) + ").");
        }

        // Copies the aCOs of the loot that vanilla job uses into this mod's loot. Returns null on
        // success, or the reason it could not.
        private static string Follow(string mine, string job)
        {
            if (DataHandler.dictLoot == null || !DataHandler.dictLoot.TryGetValue(mine, out Loot own) || own == null)
            {
                return "it is not loaded";
            }
            if (DataHandler.dictInstallables == null
                || !DataHandler.dictInstallables.TryGetValue(job, out JsonInstallable reference)
                || reference == null || string.IsNullOrEmpty(reference.strAllowLootCTsThem))
            {
                return "this game has no " + job + " job to follow";
            }
            string theirs = reference.strAllowLootCTsThem;
            if (theirs == mine)
            {
                return job + " already names it";
            }
            if (!DataHandler.dictLoot.TryGetValue(theirs, out Loot source) || source == null || source.aCOs == null)
            {
                return job + " names " + theirs + ", which is not loaded";
            }
            own.aCOs = (string[])source.aCOs.Clone();
            return null;
        }
    }
}
