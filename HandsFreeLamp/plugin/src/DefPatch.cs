using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace HandsFreeLamp
{
    /// <summary>
    /// Injects everything the clip-on lamp needs into the game's loaded definitions, instead of
    /// shipping JSON overrides of core objects.
    ///
    /// Two reasons this lives in code rather than in data/:
    ///   - a JSON override is a frozen copy of the core object, so it reverts whatever Ostranauts
    ///     later changes about the suits or the lamp, and it fights any other mod touching the same
    ///     object (last loaded wins outright). Mutating the loaded def merges into it instead;
    ///   - it gates the whole feature on the plugin. Without BepInEx there is now no lamp slot at
    ///     all, rather than a slot that accepts the lamp and then never lights it (the failure
    ///     users hit and reported as a bug, because the data half loads perfectly well on its own).
    ///
    /// The additive data stays in data/: the beltlamp slot, its two slot effects, the WorkLamp01Lit
    /// color, the on-state repair job, and the sprites all define new objects and are inert alone.
    ///
    /// Suits and lamps are found by condition, not by name. Vanilla's TIsSpaceSuit condtrig is
    /// "IsEVASuit or IsPSSuit", and it marks both work lamp states with IsWorkLamp01 and the off
    /// state with IsOff, which its own TIsWorkLamp01On / TIsWorkLamp01Off condtrigs key off. Matching
    /// on those is the engine's own idiom, and it picks up a suit or lamp added by the game or by
    /// another mod with no list of names to keep current. Up to 0.8.2 the suits were a list of five
    /// names, and Ostranauts 1.1.0.0 replaced that suit line (OutfitEVA01A, OutfitEVA11, OutfitPS03,
    /// OutfitPS05 and their cooverlays), leaving the list covering only suits from older saves.
    ///
    /// Hook: DataHandler.PostModLoadMainThread runs once every mod's JSON has been merged and before
    /// anything derived is built from it (its first act is BuildMarketDCOCollection, and it then
    /// walks dictInstallables calling Installables.Create), so a prefix here sees the final defs,
    /// lands early enough to be indistinguishable from shipped data, and can still add installables.
    /// </summary>
    [HarmonyPatch(typeof(DataHandler), "PostModLoadMainThread")]
    internal static class Patch_DataHandler_PostModLoad
    {
        private const string BeltSlot = "beltlamp";

        // What marks a condowner as a space suit: vanilla's TIsSpaceSuit requires either. Every form
        // of a suit carries it (on, off, damaged), and colored variants are cooverlays over a base
        // suit, so patching the base covers them. Helmets carry IsEVAHelmet / IsPSHelmet instead and
        // are not matched. The core human definition is deliberately untouched.
        private static readonly string[] SuitConds = { "IsEVASuit", "IsPSSuit" };

        // Where the slot's inventory window opens. bWholeBody slot art ignores this, so it does not
        // move the on-body sprite (that position is baked into the PNGs).
        private static readonly Vector3 SlotLayout = new Vector3(0f, 20f, 0f);

        // What marks a condowner as a clippable work lamp, and which state it is in.
        private const string LampCond = "IsWorkLamp01";
        private const string ClippableCond = "IsClippable";
        private const string OffCond = "IsOff";

        // The on-body sprite a lamp wears in the slot, per state. Every lamp shares these: the
        // brand recolors other mods ship are near-identical at paperdoll size, and keying art off
        // another mod's names would tie this mod to it for no visible gain.
        private const string SlotEffectOn = "ClipWorkLamp01On";
        private const string SlotEffectOff = "ClipWorkLamp01Off";

        private const string LampDescSuffix =
            " Clips onto any space suit to light your way with both hands free.";

        private const string LampLight = "WorkLamp01";
        private const string LampLitColor = "WorkLamp01Lit";

        // The repair job this mod ships for the lit vanilla lamp, reused as the template for the lit
        // state of any other lamp. Vanilla (and every mod that copies it) only ships an undamage
        // action for the off state, so without this a lamp worn until it wears down could not be
        // repaired without switching it off first.
        private const string RepairTemplate = "ToolWorkLamp01OnUndamage";
        private const string RepairJobType = "repair";

        // How fast that repair advances is the loot the template names, applied every work tick.
        // Ostranauts 1.1.0.0 made all work faster by moving vanilla's installables onto faster loots
        // (vanilla's own lamp repair went from CONDUndamageProgress to CONDUndamageProgressx5) while
        // keeping the old ones defined. Naming the new loot in data would stall the repair on a build
        // without it, since an unknown loot name resolves to an empty loot, so the template names
        // this mod's own loot, shipped at the pre-1.1 rate, and SyncRepairSpeed gives it whatever
        // vanilla's off-lamp repair uses on the running game.
        private const string RepairSpeedLoot = "CONDHandsFreeLampUndamageProgress";
        private const string VanillaLampRepair = "ToolWorkLamp01Undamage";
        private const string RepairNameSuffix = "Undamage";
        private const string CONamePrefix = "Itm";

        // A brighter beam pairs with a heavier battery cost. The multiplier is applied to whatever
        // each lamp's powerinfo ships rather than to a hardcoded figure, so a future rebalance
        // carries through. fRadius 18 matches a work lamp set on the floor; core ships no radius.
        private const float PowerDrawMultiplier = 10f;
        private const float DroppedLampRadius = 18f;

        // Base draw per powerinfo, captured before the first multiply so re-running (a data reload)
        // cannot compound it.
        private static readonly Dictionary<string, double> BasePowerDraw = new Dictionary<string, double>();

        /// <summary>A work lamp condowner found in the loaded defs, and which state it is.</summary>
        private struct Lamp
        {
            public string Name;
            public JsonCondOwner Def;
            public bool Lit;
        }

        private static void Prefix()
        {
            // The belt slot and its two slot effects are this mod's own data. If they did not load (the
            // mod left out of loading_order.json, a mixed install, or a loader such as Fight For Universe:
            // Beyond Reach skipping it), every patch below would point vanilla suits and lamps at
            // definitions that do not exist while still multiplying the lamp's battery draw, so patch
            // nothing and leave the suits and lamps vanilla.
            if (!DataPackLoaded())
            {
                HandsFreeLampPlugin.Log?.LogError(
                    $"Hands Free Lamp data pack is missing (no '{BeltSlot}' slot or '{SlotEffectOn}'/'{SlotEffectOff}' " +
                    "slot effects were loaded). Either the mod is not registered in loading_order.json, another " +
                    "loader skipped its data (Fight For Universe: Beyond Reach logs \"Ignoring mod\" when mod_info's " +
                    "strGameVersion is newer than the running game), or the install mixes an old data pack with a " +
                    "newer DLL. Suits and lamps were left unchanged. Unsubscribe and resubscribe (or reinstall) so " +
                    "both halves match.");
                return;
            }

            int suits = PatchSuits();
            List<Lamp> lamps = FindLamps();

            PatchLamps(lamps);
            int powerInfos = PatchPower(lamps);
            int repairs = PatchRepairs(lamps);
            SyncRepairSpeed();
            PatchLight();

            if (suits == 0)
                Warn("condowner", "any '" + string.Join("' or '", SuitConds) + "' space suit");
            if (lamps.Count == 0)
                Warn("condowner", "any '" + LampCond + "' work lamp");

            HandsFreeLampPlugin.Log?.LogInfo(
                $"Definitions patched: {suits} suit form(s) given the {BeltSlot} slot, " +
                $"{lamps.Count} lamp state(s) made clippable across {powerInfos} powerinfo(s), " +
                $"{repairs} lit-state repair job(s) added.");
        }

        private static bool DataPackLoaded()
        {
            return DataHandler.dictSlots != null && DataHandler.dictSlots.ContainsKey(BeltSlot)
                && DataHandler.dictSlotEffects != null
                && DataHandler.dictSlotEffects.ContainsKey(SlotEffectOn)
                && DataHandler.dictSlotEffects.ContainsKey(SlotEffectOff);
        }

        private static int PatchSuits()
        {
            if (DataHandler.dictCOs == null)
                return 0;

            int patched = 0;
            foreach (KeyValuePair<string, JsonCondOwner> pair in DataHandler.dictCOs)
            {
                JsonCondOwner suit = pair.Value;
                if (suit == null || !HasAnyStartingCond(suit, SuitConds))
                    continue;

                suit.aSlotsWeHave = AppendIfAbsent(suit.aSlotsWeHave, BeltSlot);
                if (suit.dictSlotsLayout == null)
                    suit.dictSlotsLayout = new Dictionary<string, Vector3>();
                suit.dictSlotsLayout[BeltSlot] = SlotLayout;
                patched++;
            }
            return patched;
        }

        // Every condowner that is a work lamp and says it can be clipped. Sorted so the log line and
        // the generated names are stable between runs.
        private static List<Lamp> FindLamps()
        {
            List<Lamp> lamps = new List<Lamp>();
            if (DataHandler.dictCOs == null)
                return lamps;

            foreach (KeyValuePair<string, JsonCondOwner> pair in DataHandler.dictCOs)
            {
                JsonCondOwner co = pair.Value;
                if (co == null || !HasStartingCond(co, LampCond) || !HasStartingCond(co, ClippableCond))
                    continue;

                lamps.Add(new Lamp
                {
                    Name = pair.Key,
                    Def = co,
                    Lit = !HasStartingCond(co, OffCond)
                });
            }

            lamps.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            return lamps;
        }

        private static void PatchLamps(List<Lamp> lamps)
        {
            foreach (Lamp lamp in lamps)
            {
                // mapSlotEffects is a flat array of alternating slot name and slot effect name.
                // Slot.CanFit only accepts an item that declares an effect for the slot name, so
                // this mapping is also what makes the slot lamp-only.
                if (!ContainsValue(lamp.Def.mapSlotEffects, BeltSlot))
                {
                    lamp.Def.mapSlotEffects = Append(lamp.Def.mapSlotEffects, BeltSlot,
                        lamp.Lit ? SlotEffectOn : SlotEffectOff);
                }

                if (lamp.Def.strDesc != null && !lamp.Def.strDesc.EndsWith(LampDescSuffix))
                    lamp.Def.strDesc += LampDescSuffix;
            }
        }

        // Scales every powerinfo the clippable lamps run on, not just the vanilla one, so a lamp
        // from another mod does not get the brighter beam at a tenth of the battery cost.
        private static int PatchPower(List<Lamp> lamps)
        {
            if (DataHandler.dictPowerInfo == null)
            {
                Warn("powerinfo", "(none loaded)");
                return 0;
            }

            HashSet<string> seen = new HashSet<string>();
            int patched = 0;
            foreach (Lamp lamp in lamps)
            {
                string name = lamp.Def.jsonPI;
                if (string.IsNullOrEmpty(name) || !seen.Add(name))
                    continue;

                if (!DataHandler.dictPowerInfo.TryGetValue(name, out JsonPowerInfo power) || power == null)
                {
                    Warn("powerinfo", name);
                    continue;
                }

                if (!BasePowerDraw.TryGetValue(name, out double baseDraw))
                {
                    baseDraw = power.fAmount;
                    BasePowerDraw[name] = baseDraw;
                }
                power.fAmount = baseDraw * PowerDrawMultiplier;
                patched++;
            }
            return patched;
        }

        // Gives every lit lamp the in-place repair this mod already ships for the vanilla one, by
        // cloning that entry. Runs before PostModLoadMainThread walks dictInstallables, so the
        // clones are built by Installables.Create exactly like shipped data. Lamps that already have
        // a repair job for their lit state are left alone.
        private static int PatchRepairs(List<Lamp> lamps)
        {
            if (DataHandler.dictInstallables == null ||
                !DataHandler.dictInstallables.TryGetValue(RepairTemplate, out JsonInstallable template) ||
                template == null)
            {
                Warn("installable", RepairTemplate);
                return 0;
            }

            HashSet<string> repairable = new HashSet<string>();
            foreach (KeyValuePair<string, JsonInstallable> pair in DataHandler.dictInstallables)
            {
                if (pair.Value != null && pair.Value.strJobType == RepairJobType && pair.Value.strActionCO != null)
                    repairable.Add(pair.Value.strActionCO);
            }

            List<JsonInstallable> added = new List<JsonInstallable>();
            foreach (Lamp lamp in lamps)
            {
                if (!lamp.Lit || repairable.Contains(lamp.Name))
                    continue;

                string name = StripCOPrefix(lamp.Name) + RepairNameSuffix;
                if (DataHandler.dictInstallables.ContainsKey(name))
                    continue;

                JsonInstallable repair = template.Clone();
                repair.strName = name;
                repair.strActionCO = lamp.Name;
                repair.aLootCOs = new[] { lamp.Name };
                repair.strInteractionName = null; // Installables.Create sets this
                added.Add(repair);
            }

            foreach (JsonInstallable repair in added)
                DataHandler.dictInstallables[repair.strName] = repair;

            return added.Count;
        }

        // Copies the progress loot vanilla's lamp repair uses into this mod's own, so the lit-state
        // repair (and every clone of it) runs at vanilla's pace on whichever build is running. The
        // Loot.aCOs setter re-parses the loot units, and interactions resolve the loot by name to this
        // shared instance, so assigning it here is all that is needed.
        private static void SyncRepairSpeed()
        {
            if (DataHandler.dictLoot == null ||
                !DataHandler.dictLoot.TryGetValue(RepairSpeedLoot, out Loot own) || own == null)
            {
                Warn("loot", RepairSpeedLoot);
                return;
            }

            if (DataHandler.dictInstallables == null ||
                !DataHandler.dictInstallables.TryGetValue(VanillaLampRepair, out JsonInstallable vanilla) ||
                vanilla == null || string.IsNullOrEmpty(vanilla.strAllowLootCTsThem))
            {
                Warn("installable", VanillaLampRepair);
                return;
            }

            string theirs = vanilla.strAllowLootCTsThem;
            if (theirs == RepairSpeedLoot ||
                !DataHandler.dictLoot.TryGetValue(theirs, out Loot source) || source?.aCOs == null)
            {
                Warn("loot", theirs);
                return;
            }

            own.aCOs = (string[])source.aCOs.Clone();
            HandsFreeLampPlugin.Log?.LogInfo(
                $"Lit-lamp repair speed matches vanilla {VanillaLampRepair} ({string.Join(" ", own.aCOs)}).");
        }

        // Only the vanilla WorkLamp01 light is touched. Other mods' lamps have pointed at it so far,
        // so they inherit the wider beam; one that ships its own light keeps whatever look it chose,
        // which is the right way round for a light this mod did not author.
        private static void PatchLight()
        {
            if (DataHandler.dictLights == null ||
                !DataHandler.dictLights.TryGetValue(LampLight, out JsonLight light) ||
                light == null)
            {
                Warn("light", LampLight);
                return;
            }

            // A dedicated color leaves the shared HeadLamp color (head, hand and arm lamps) alone.
            light.fRadius = DroppedLampRadius;
            light.strColor = LampLitColor;
        }

        // aStartingConds entries are "CondName=<mult>x<count>", e.g. "IsWorkLamp01=1.0x1.0".
        private static bool HasStartingCond(JsonCondOwner co, string cond)
        {
            if (co.aStartingConds == null)
                return false;

            foreach (string entry in co.aStartingConds)
            {
                if (entry == null)
                    continue;
                int split = entry.IndexOf('=');
                string name = split < 0 ? entry : entry.Substring(0, split);
                if (name == cond)
                    return true;
            }
            return false;
        }

        private static bool HasAnyStartingCond(JsonCondOwner co, string[] conds)
        {
            foreach (string cond in conds)
                if (HasStartingCond(co, cond))
                    return true;
            return false;
        }

        // Installable names in both vanilla and this mod drop the condowner's "Itm" prefix, so
        // ItmToolWorkLamp01On yields the ToolWorkLamp01OnUndamage this mod already ships. Keeping
        // the vanilla lamp on its existing name matters: it is what an in-progress repair in a save
        // refers to.
        private static string StripCOPrefix(string coName)
        {
            return coName.StartsWith(CONamePrefix) ? coName.Substring(CONamePrefix.Length) : coName;
        }

        // A missing definition means the game renamed or dropped it. Everything else still applies,
        // so say which part went quiet rather than tearing the whole mod down over it.
        private static void Warn(string kind, string name)
        {
            HandsFreeLampPlugin.Log?.LogWarning(
                $"No {kind} definition '{name}' in this build of Ostranauts. That part of the mod is " +
                "inactive; the mod may need updating for this game version.");
        }

        private static string[] AppendIfAbsent(string[] source, string value)
        {
            return ContainsValue(source, value) ? source : Append(source, value);
        }

        private static bool ContainsValue(string[] source, string value)
        {
            if (source == null)
                return false;
            foreach (string entry in source)
                if (entry == value)
                    return true;
            return false;
        }

        private static string[] Append(string[] source, params string[] values)
        {
            int start = source?.Length ?? 0;
            string[] result = new string[start + values.Length];
            for (int i = 0; i < start; i++)
                result[i] = source[i];
            for (int i = 0; i < values.Length; i++)
                result[start + i] = values[i];
            return result;
        }
    }
}
