using System;

namespace ShipsWater
{
    // DLL <-> data-pack handshake. The mod's two halves travel different pipelines (the DLL rides
    // the staged BepInEx bundle inside the Workshop package; mod_info + data re-sync on every
    // deploy), and the 0.8.2 incident proved they can drift: four Workshop uploads shipped current
    // data with a stale plugin, and no log line named the mismatch. The data pack now carries its
    // version in the IsShipsWaterDataVersion simple cond (the friendly-name field of the 7-tuple,
    // which ParseConditionsSimple copies into DataHandler.dictConds[...].strNameFriendly); at
    // LoadComplete this is compared against PluginVersion and any drift is shouted into the log,
    // so a mixed install self-diagnoses in the first user report instead of the fourth release.
    internal static class VersionCheck
    {
        private const string MarkerCond = "IsShipsWaterDataVersion";

        internal static void Install()
        {
            DataHandler.LoadComplete = (Action)Delegate.Combine(DataHandler.LoadComplete, new Action(Run));
            if (DataHandler.bLoaded)
            {
                Run();
            }
        }

        // Must stay the first LoadComplete subscriber (Plugin.Awake installs it first): the other
        // handlers read ModData.Loaded, and LoadComplete invokes its handlers in subscription order.
        private static void Run()
        {
            JsonCond marker;
            if (DataHandler.dictConds == null || !DataHandler.dictConds.TryGetValue(MarkerCond, out marker))
            {
                ModData.Loaded = false;
                Plugin.Log.LogError(
                    "VERSION MISMATCH: plugin DLL v" + Plugin.PluginVersion + " is loaded but the Ship's Water data "
                    + "pack is missing or predates v0.10.2 (no " + MarkerCond + " cond was loaded). Either the mod is "
                    + "not registered in loading_order.json, another loader skipped its data (Fight For Universe: Beyond "
                    + "Reach logs \"Ignoring mod 'Ship's Water'\" when mod_info's strGameVersion is newer than the "
                    + "running game), or the install mixes an old data pack with a newer DLL. "
                    + "Ship's Water has switched itself off for this session and will not touch your ship or save. "
                    + "Unsubscribe and resubscribe (or reinstall) so both halves match.");
                return;
            }
            ModData.Loaded = true;

            string dataVersion = marker.strNameFriendly;
            if (dataVersion == Plugin.PluginVersion)
            {
                Plugin.Log.LogInfo("Version check: plugin DLL and data pack both v" + Plugin.PluginVersion + ".");
            }
            else
            {
                Plugin.Log.LogError(
                    "VERSION MISMATCH: plugin DLL is v" + Plugin.PluginVersion + " but the Ship's Water data pack is v"
                    + dataVersion + ". This is a mixed install - the package delivering the DLL does not match the one "
                    + "delivering the data (stale Workshop bundle, leftover manual copy, or a half-updated install). "
                    + "Features and config will misbehave until they match: unsubscribe and resubscribe, and delete any "
                    + "manually-installed copy of the mod.");
            }
        }
    }
}
