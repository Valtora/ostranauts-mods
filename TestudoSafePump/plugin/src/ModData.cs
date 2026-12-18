using System;

namespace TestudoSafePump
{
    // Fail-closed access to the mod's own data, mirroring ShipsWater's ModData. The game's
    // DataHandler.GetCondTrigger never returns null for an unknown name: it logs "No such CT" and hands
    // back the Blank trigger, whose Triggered() is true for every object, and Ship.GetCOs treats a null
    // trigger the same way. So with the data pack missing (the mod left out of loading_order.json, a
    // mixed install, or a loader that skipped its data), the fill tick treated every object on the ship
    // as a cabinet - attaching a Power ticker and clearing IsSignalOff on each, into the save - while
    // KioskStock listed an item that does not exist and DerelictSpawn tried to spawn one.
    //
    // Loaded gates every entry point on the cabinet's own trigger and item def having loaded, checked on
    // each LoadComplete. Trigger() returns null for a name that is not loaded, instead of Blank, and every
    // caller treats null as "nothing matches".
    internal static class ModData
    {
        private const string CabinetCT = "TIsSafePumpTestudoInstalled";
        private const string CabinetDef = "ItmSafePumpTestudo";

        // False until the first LoadComplete, so nothing runs before the game has finished loading data.
        internal static bool Loaded { get; private set; }

        // Must be installed before KioskStock: LoadComplete invokes its handlers in subscription order,
        // and KioskStock.Inject reads Loaded.
        internal static void Install()
        {
            DataHandler.LoadComplete = (Action)Delegate.Combine(DataHandler.LoadComplete, new Action(Check));
            if (DataHandler.bLoaded)
            {
                Check();
            }
        }

        private static void Check()
        {
            Loaded = DataHandler.dictCTs != null && DataHandler.dictCTs.ContainsKey(CabinetCT)
                && DataHandler.dictCOs != null && DataHandler.dictCOs.ContainsKey(CabinetDef);
            if (!Loaded)
            {
                Plugin.Log.LogError(
                    "Testudo Safe Pump data pack is missing (no " + CabinetCT + " trigger or " + CabinetDef
                    + " item was loaded). Either the mod is not registered in loading_order.json, another loader "
                    + "skipped its data (Fight For Universe: Beyond Reach logs \"Ignoring mod\" when mod_info's "
                    + "strGameVersion is newer than the running game), or the install mixes an old data pack with "
                    + "a newer DLL. The plugin has switched itself off for this session and will not touch your "
                    + "ship or save. Unsubscribe and resubscribe (or reinstall) so both halves match.");
            }
        }

        internal static CondTrigger Trigger(string name)
        {
            if (string.IsNullOrEmpty(name) || DataHandler.dictCTs == null || !DataHandler.dictCTs.ContainsKey(name))
            {
                return null;
            }
            return DataHandler.GetCondTrigger(name);
        }
    }
}
