namespace ShipsWater
{
    // Fail-closed access to the mod's own data. Every system in this plugin finds its objects
    // through CondTriggers the data pack defines (TIsWaterVesselInstalled and friends), and the
    // game's DataHandler.GetCondTrigger never returns null for an unknown name: it logs "No such
    // CT" and hands back the Blank trigger, whose Triggered() is true for every object. A null
    // trigger is no better, since Ship.GetCOs wraps a null trigger as "visit everything". So with
    // the data pack missing (a mixed install, or the mod left out of loading_order.json), each
    // scan matched every object and room on the ship, and v0.16.6 and earlier stripped gas
    // containers and airtight flags, stamped IsHiddenInv and Power tickers, and wrote water stats
    // onto all of it - into the save.
    //
    // Two layers stop that. Loaded gates every entry point (the plumbing tick, the LoadComplete
    // handlers, the config triggers and every Harmony patch) on VersionCheck having found the data
    // pack. Trigger() returns null for a name that is not loaded, instead of Blank, and every
    // caller treats null as "nothing matches", which covers a data pack that loaded but predates a
    // trigger the DLL asks for.
    internal static class ModData
    {
        // Set by VersionCheck on every LoadComplete. False until then, so nothing runs before the
        // game has finished loading data.
        internal static bool Loaded { get; set; }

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
